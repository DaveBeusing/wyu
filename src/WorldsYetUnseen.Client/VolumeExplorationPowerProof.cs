using System.Collections.Immutable;
using System.Numerics;
using Groundwork.Core;
using Groundwork.Rendering;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;
using static WorldsYetUnseen.Client.LocalEditReusePreviewProof;

namespace WorldsYetUnseen.Client;

internal static partial class GameHost
{
    /// <summary>Builds, connects, fills and runs a supply in a real world, without a renderer.</summary>
    internal static void VerifyPowerSupply()
    {
        VerifyCables();
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        RunEditProofWorld(world => VolumeExploration.VerifyPowerSupplyAsync(world, cancel.Token), initialState: id => new CaveInventory(id,
            InventoryOperations.Acquire(InventoryOperations.Equip(InventoryState.Empty with { Carried = [new(0, InventoryItem.Tool, 1)] }, 0).State,
                [new(InventoryItem.Ore, 36), new(InventoryItem.Metal, 4)]).State));
        Console.WriteLine("PASS: devices and cables are built, filled, run and removed by key; refusals name their reason and change nothing.");
    }

    private static void VerifyCables()
    {
        Span<PropPlacement> pieces = stackalloc PropPlacement[ConstructionVisuals.CablePlacements];
        PlanetVector[] directions = [new(1, 0, 0), new(-1, 0, 0), new(0, 1, 0), new(0, 0, -1), Unit(new(-3, 2, 1)), Unit(new(-1, 0.001, 0))];
        foreach (var direction in directions)
            for (var length = 0.25; length <= BaseOperations.CableMeters; length += 0.07)
            {
                var count = ConstructionVisuals.PlaceCable(Scale(direction, length), 0, pieces);
                var way = new Vector3((float)direction.X, (float)direction.Y, (float)direction.Z);
                ReadOnlySpan<float> lengths = [4, 2, 1, 0.5f, 0.25f];
                var (total, at) = (0f, 0f);
                foreach (var piece in pieces[..count])
                    total += lengths[piece.ModelIndex];
                at = ((float)length - total) / 2;
                Check(total >= length - 0.001 && total < length + 0.251, $"A cable of {length} m shows {total} m.");
                foreach (var piece in pieces[..count])
                {
                    Check(Vector3.Distance(piece.Translation, way * (at + lengths[piece.ModelIndex] / 2)) < 0.001f &&
                        Vector3.Distance(Vector3.Transform(Vector3.UnitX, piece.Orientation), way) < 0.001f, "A cable has a gap or a wrong direction.");
                    at += lengths[piece.ModelIndex];
                }
            }
    }
}

internal sealed partial class VolumeExploration
{
    internal static async Task<bool> VerifyPowerSupplyAsync(WorldSafetyPorts world, CancellationToken token)
    {
        using var exploration = new VolumeExploration(world, null, null!, null, null, null, null, freeTestWorld: true)
        {
            UnsavedCave = new(new Guid("0d6fd1b4-7a55-4a5e-9f0c-3c1f3a0f5a11"), CavePlanet.Seed, true)
        };
        using var terrain = exploration.CreateTerrain(restore: false);
        var probe = CaveTerrain.Probes().First();
        await exploration.PublishScanTerrainAsync(terrain, probe, token).ConfigureAwait(false);
        exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
        PlanetWalkState? player;
        using (var lease = terrain.TryRead())
            player = CaveTerrain.TryConfirm(lease!, probe);
        await exploration.ProvePowerSupplyAsync(terrain, player ?? throw new InvalidOperationException("The fixture has no ground."), token).ConfigureAwait(false);
        terrain.Stop();
        return true;
    }

    private async Task ProvePowerSupplyAsync(VolumeStreamingCoordinator terrain, PlanetWalkState player, CancellationToken token)
    {
        ulong sequence = 0;
        // The first step puts the player into the committed world, where every command reads the pose.
        terrain.BeginTick(await BeginAsync(token).ConfigureAwait(false));
        var draft = PlanCaveMovement(terrain, player, 0, 0, out var status);
        var cut = await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false);
        Check(draft is not null && Finish(cut, terrain.TryPrepareMovement(draft, cut, [])).Status == BarrierStatus.Committed, $"The player has no place ({status}).");
        player = draft!.Result.State;
        Check(ConstructionAnchor.TryCreate(player.Position, out var anchor), "The fixture has no grid.");

        // Three devices in a row, 1.5 m in front of the player and 1 m above the ground. The battery stands in the middle.
        var generator = await PlaceAsync(ConstructionBlockType.FuelGenerator, -6).ConfigureAwait(false);
        var battery = await PlaceAsync(ConstructionBlockType.Battery, -1).ConfigureAwait(false);
        var smelter = await PlaceAsync(ConstructionBlockType.Smelter, 3).ConfigureAwait(false);
        Check(World() is { Items.OreCount: 4, Power.Devices.Length: 3 } && World().Items.Count(InventoryItem.Metal) == 0, "The devices have another price.");
        var poor = World();
        Check(await CommitAsync(Target(ConstructionBlockType.Smelter, 8)).ConfigureAwait(false) == BuildResult(ConstructionStatus.InsufficientOre) &&
            ReferenceEquals(poor, World()), "A device was built without ore.");
        Check(DescribePowerDevice(World().Power, Device(smelter), KeyBindings.Standard).Contains("Not connected. Press B, then C", StringComparison.Ordinal), "A loose device names no next step.");

        Check(await CableAsync(generator, smelter).ConfigureAwait(false) == "Another block is in the way of the cable. Use a junction to lead it around." &&
            World().Items.OreCount == 4, "A cable runs through the battery.");
        Check(await CableAsync(generator, battery).ConfigureAwait(false) == "Cable connected." && await CableAsync(smelter, battery).ConfigureAwait(false) == "Cable connected." &&
            World() is { Items.OreCount: 2, Power.Cables.Length: 2 }, "The cables have another price.");
        Check(await CableAsync(battery, smelter).ConfigureAwait(false) == "Cable removed. Ore returned." && World() is { Items.OreCount: 3, Power.Cables.Length: 1 },
            "A cable cannot be removed.");
        Check(await CableAsync(battery, smelter).ConfigureAwait(false) == "Cable connected.", "A removed cable cannot come back.");
        AimAt(battery);
        PickCableAt(battery);
        PickCableAt(battery);
        Check(_cableFrom == 0 && CurrentNotice == "Cable canceled.", "The same device again does not cancel the cable.");
        ProveVisuals();

        // Nothing carried, then ore without coal: the shortage is reported once.
        await UseAsync(generator, "You carry no coal.").ConfigureAwait(false);
        await UseAsync(battery, "The battery holds no items.").ConfigureAwait(false);
        await GiveAsync(InventoryItem.Coal, 2).ConfigureAwait(false);
        await UseAsync(smelter, "Added 2 ore.").ConfigureAwait(false);
        await RunAsync(PowerCommitSteps).ConfigureAwait(false);
        Check(CurrentNotice == "Power shortage. Refuel a generator or build another one." &&
            DescribePowerDevice(World().Power, Device(smelter), KeyBindings.Standard).Contains("POWER SHORTAGE: 1.0 kW missing", StringComparison.Ordinal), "A shortage is not reported.");
        await UseAsync(generator, "Added 2 coal.").ConfigureAwait(false);
        await UseAsync(generator, "Took 2 coal.", take: true).ConfigureAwait(false);
        await UseAsync(generator, "Added 2 coal.").ConfigureAwait(false);

        // One world change a second, and none before.
        var waiting = World();
        await RunAsync(PowerCommitSteps - 1).ConfigureAwait(false);
        Check(ReferenceEquals(waiting, World()), "The supply commits more often than once a second.");
        _buildPreview = new(new(_buildSession, 0, waiting, _published, null, 0, false), null, true, "");
        await RunAsync(1).ConfigureAwait(false);
        Check(!ReferenceEquals(waiting, World()) && ReferenceEquals(_buildPreview!.Command!.Value.Base, World()) && _powerSteps == 0,
            "A power step made the shown preview old.");
        _buildPreview = null;
        var text = DescribePowerDevice(World().Power, Device(generator), KeyBindings.Standard);
        Check(text.StartsWith("Coal generator\nSupplies 2.0 of 2.0 kW\nCoal 1/40 · 7.9 kWh left\n\nNetwork: 2.0 kW made · 1.0 kW used\nStored 0.0/8.0 kWh", StringComparison.Ordinal),
            $"The generator shows: {text}");
        await RunAsync(2 * PowerRules.StepsPerHour - PowerCommitSteps).ConfigureAwait(false);
        Check(Device(smelter) is { Input: 0, Output: 1 } && Device(battery).Energy == 2 * PowerRules.KilowattHour &&
            Device(generator) is { Input: 1, Energy: 0 }, "Two hours of work have another result.");
        await UseAsync(smelter, "Took 1 metal.", take: true).ConfigureAwait(false);
        await UseAsync(smelter, "The smelter is empty.", take: true).ConfigureAwait(false);

        // Dismantling returns the price, the cables and the content together.
        var before = World();
        AimAt(generator);
        Check(await CommitAsync(new(_buildSession, ++sequence, before, _published, null, generator, false)).ConfigureAwait(false) == "Block dismantled. Materials returned." &&
            World().Items.OreCount == before.Items.OreCount + 13 && World().Items.Count(InventoryItem.Coal) == before.Items.Count(InventoryItem.Coal) + 1 &&
            World().Power is { Devices.Length: 2, Cables.Length: 1 } && BaseOperations.Matches(World().Construction, World().Power), "Dismantling lost something.");
        await ProveWorkbenchAsync().ConfigureAwait(false);
        await ProveHeaterAsync().ConfigureAwait(false);
        await ProveLampsAsync().ConfigureAwait(false);
        _pitch = 1.5f;
        Check(await UsePressAsync(take: false).ConfigureAwait(false) == "Aim at a device or a bed within 4 m to use it.", "A device out of view was used.");

        async Task ProveHeaterAsync()
        {
            await GiveAsync(InventoryItem.Ore, 6).ConfigureAwait(false);
            await GiveAsync(InventoryItem.Metal, 4).ConfigureAwait(false);
            var (ore, metal) = (World().Items.OreCount, World().Items.Count(InventoryItem.Metal));
            var heater = await PlaceAsync(ConstructionBlockType.Heater, 7).ConfigureAwait(false);
            Check(World().Items.OreCount == ore - 6 && World().Items.Count(InventoryItem.Metal) == metal - 4, "The heater has another price.");
            await RunAsync(PowerCommitSteps).ConfigureAwait(false);
            Check(!_powerShort, "A heater without a cable reports a shortage.");
            await UseAsync(heater, "Heater off.").ConfigureAwait(false);
            Check(DescribePowerDevice(World().Power, Device(heater), KeyBindings.Standard).StartsWith("Heater\nOff\nHeat 0 %\nNot connected.", StringComparison.Ordinal),
                $"The heater shows: {DescribePowerDevice(World().Power, Device(heater), KeyBindings.Standard)}");
            await UseAsync(heater, "Heater on.", take: true).ConfigureAwait(false);
            Check(Device(heater) == new PowerDevice(heater, PowerDeviceKind.Heater), "Switching changed something else.");
        }

        async Task ProveLampsAsync()
        {
            await GiveAsync(InventoryItem.Ore, 6).ConfigureAwait(false);
            await GiveAsync(InventoryItem.Metal, 3).ConfigureAwait(false);
            var (ore, metal) = (World().Items.OreCount, World().Items.Count(InventoryItem.Metal));
            var wall = await PlaceAsync(ConstructionBlockType.WallLamp, 10).ConfigureAwait(false);
            Check(World().Items.OreCount == ore - 1 && World().Items.Count(InventoryItem.Metal) == metal - 1, "The wall lamp has another price.");
            var floor = await PlaceAsync(ConstructionBlockType.FloorLamp, 12).ConfigureAwait(false);
            Check(World().Items.OreCount == ore - 3 && World().Items.Count(InventoryItem.Metal) == metal - 3, "The floor lamp has another price.");
            var lamps = new BaseLamps();
            var origin = Add(World().Construction.Anchors[0].Position, new(8, -3, 5));
            Check(lamps.Update(World().Construction, World().Power).IsEmpty && VisibleLamps(origin).IsEmpty, "A lamp without a cable gives light.");

            Check(await CommitStateAsync(terrain, World(), World() with { Power = World().Power with { Devices = World().Power.Devices.Replace(Device(battery),
                Device(battery) with { Energy = 3 * LampRules.Wall.Watts * PowerCommitSteps }) } }, token).ConfigureAwait(false), "The fixture cannot charge the battery.");
            // The devices stand in a row, so the cables go from one to the next. None of the others uses power.
            var heater = World().Power.Devices.First(static device => device.Kind == PowerDeviceKind.Heater).Id;
            await UseAsync(heater, "Heater off.").ConfigureAwait(false);
            foreach (var (from, to) in new[] { (floor, wall), (wall, heater), (heater, smelter) })
            {
                var laid = await CableAsync(from, to).ConfigureAwait(false);
                Check(laid == "Cable connected.", $"A lamp takes no cable: {laid}");
            }
            var lit = lamps.Update(World().Construction, World().Power).ToArray();
            Check(lit is [{ Level: 1 }, { Level: 1 }] && lit[0].Id == wall && lit[1].Id == floor, "Both lamps are not lit.");
            CheckLight(lit);
            Check(DescribePowerDevice(World().Power, Device(floor), KeyBindings.Standard).StartsWith("Floor lamp\nUses 0.2 of 0.2 kW\nLight 100 %\n", StringComparison.Ordinal),
                $"The floor lamp shows: {DescribePowerDevice(World().Power, Device(floor), KeyBindings.Standard)}");
            await UseAsync(floor, "Floor lamp off.").ConfigureAwait(false);
            Check(lamps.Update(World().Construction, World().Power) is [{ Level: 1 } left] && left.Id == wall, "The switch does not reach the light.");
            await UseAsync(floor, "Floor lamp on.").ConfigureAwait(false);
            await RunAsync(PowerCommitSteps).ConfigureAwait(false);
            Check(Device(battery).Energy == 0 && lamps.Update(World().Construction, World().Power).IsEmpty && VisibleLamps(origin).IsEmpty, "The lamps shine without power.");
            Check(CurrentNotice == "Power shortage. Refuel a generator or build another one.", $"Dark lamps report: {CurrentNotice}");

            void CheckLight(LampLight[] lit)
            {
                var light = VisibleLamps(origin);
                Check(light is [{ ConeDegrees: 130, InnerConeDegrees: 90 }, { ConeDegrees: 0, InnerConeDegrees: 0 }], "The cones have other angles.");
                for (var index = 0; index < lit.Length; index++)
                {
                    var (rule, drawn) = (lit[index].Rule, light[index]);
                    var away = FlightVector.Subtract(FlightVector.Subtract(lit[index].Position, origin), new(drawn.Position.X, drawn.Position.Y, drawn.Position.Z));
                    Check(drawn.Id == lit[index].Id && drawn.CastsShadow && drawn.Color == rule.Color && drawn.RangeMeters == rule.RangeMeters &&
                        FlightVector.Length(away) < 0.001, "The engine gets another lamp.");
                }
                var before = GC.GetAllocatedBytesForCurrentThread();
                for (var frame = 0; frame < 100; frame++)
                    Check(VisibleLamps(origin) == light, "A frame without a change makes new lamps.");
                Check(GC.GetAllocatedBytesForCurrentThread() == before, "A frame without a change allocates.");
                var moved = VisibleLamps(Add(origin, new(8, 0, 0)));
                Check(moved.Length == light.Length && moved.Zip(light).All(static pair => Math.Abs(pair.Second.Position.X - pair.First.Position.X - 8) < 0.001f),
                    "The lamps do not follow the origin of the view.");
            }
        }

        async Task ProveWorkbenchAsync()
        {
            await GiveAsync(InventoryItem.Stone, 28).ConfigureAwait(false);
            await GiveAsync(InventoryItem.Metal, 7).ConfigureAwait(false);
            var (ore, metal) = (World().Items.OreCount, World().Items.Count(InventoryItem.Metal));
            var bench = await PlaceAsync(ConstructionBlockType.Workbench, -6).ConfigureAwait(false);
            Check(World().Items.OreCount == ore - 8 && World().Items.Count(InventoryItem.Stone) == 8, "The workbench has another price.");
            await UseAsync(bench, "Nothing is finished yet.", take: true).ConfigureAwait(false);
            await UseAsync(bench, null).ConfigureAwait(false);
            Check(PanelOpen && _workbench.Device == bench, "U does not open the recipes.");
            Check(Menu().Contains("No order\nNot connected", StringComparison.Ordinal) &&
                Menu().Contains(FormattableString.Invariant($"> Chest · 10 s\n    4 metal · you carry {metal}\n    5 stone · you carry 8\n"), StringComparison.Ordinal), $"The recipes show: {Menu()}");
            Check(await PressAsync(InputControl.X).ConfigureAwait(false) == "There is no order to cancel.", "An empty bench has an order.");
            Check(await PressAsync(InputControl.Enter).ConfigureAwait(false) == "Chest ordered." && World().Items.Count(InventoryItem.Metal) == metal - 4 &&
                World().Items.Count(InventoryItem.Stone) == 3 && Menu().Contains("5 stone · you carry 3, 2 missing", StringComparison.Ordinal), $"An order costs something else: {Menu()}");
            var held = World();
            Check(await PressAsync(InputControl.Enter).ConfigureAwait(false) == "You do not carry enough material." && ReferenceEquals(held, World()), "An order without stone changed something.");
            Check(await PressAsync(InputControl.X).ConfigureAwait(false) == "Order canceled. Material returned." && Device(bench) == new PowerDevice(bench, PowerDeviceKind.Workbench) &&
                World().Items.Count(InventoryItem.Metal) == metal && World().Items.Count(InventoryItem.Stone) == 8, "A canceled order lost material.");
            Check(await PressAsync(InputControl.Enter).ConfigureAwait(false) == "Chest ordered.", "A second order is refused.");
            await PressAsync(InputControl.U).ConfigureAwait(false);
            Check(!PanelOpen, "U does not close the recipes.");

            // Without a backpack a full order does not fit at once. What fits comes back, and the rest follows after making room.
            var crowded = World() with
            {
                Items = InventoryState.Empty with { Equipped = [new(1, InventoryItem.Coat, 1), new(2, InventoryItem.Tool, 1)] },
                Power = PowerState.Empty with { Devices = [new(1, PowerDeviceKind.Workbench, 9, 8, 0, WorkbenchRecipe.Chest)] }
            };
            var (some, told) = DeviceWork.CancelOrder(crowded.Power, crowded.Items, crowded.Power.Devices[0]);
            Check(some is { Power.Devices: [{ Input: 2, Energy: 9 }] } && some.Value.Inventory.Count(InventoryItem.Metal) == 24 &&
                told == "6 canceled, material returned. 2 stay, your load is full.", $"A full order cannot be canceled in parts: {told}");

            // The battery still holds two hours of work.
            Check(await CableAsync(bench, battery).ConfigureAwait(false) == "Cable connected.", "The workbench takes no cable.");
            await RunAsync(300).ConfigureAwait(false);
            Check(DescribePowerDevice(World().Power, Device(bench), KeyBindings.Standard).StartsWith(
                "Workbench\nUses 1.0 of 1.0 kW\nChest: 0 finished · 1 to do · next 50 %\n", StringComparison.Ordinal), "The workbench shows another state.");
            await RunAsync(300).ConfigureAwait(false);
            var chests = World().Items.Count(InventoryItem.Chest);
            await UseAsync(bench, "Took 1 chest.", take: true).ConfigureAwait(false);
            Check(World().Items.Count(InventoryItem.Chest) == chests + 1 && Device(bench).Recipe == WorkbenchRecipe.None, "The finished chest is gone.");
            await UseAsync(bench, null).ConfigureAwait(false);
            Check(await PressAsync(InputControl.E).ConfigureAwait(false) == "Select a module in the list first." && !Menu().Contains("scanner reaches", StringComparison.Ordinal),
                "A chest is offered as a module.");
            await PressAsync(InputControl.Down).ConfigureAwait(false);
            Check(await PressAsync(InputControl.E).ConfigureAwait(false) == "You carry no scanner module." && Menu().Contains("    The scanner reaches 5 m\n", StringComparison.Ordinal),
                "A missing module is not named.");
            await GiveAsync(InventoryItem.ScannerModule, 1).ConfigureAwait(false);
            Check(Menu().Contains("E Fit module\n", StringComparison.Ordinal), $"A carried module is not offered: {Menu()}");
            var power = World().Power;
            Check(await PressAsync(InputControl.E).ConfigureAwait(false) == "Scanner module fitted. The scanner reaches 10 m." && World().Items.HasScannerModule &&
                ScanTerrain(terrain, player).EndsWith("within 10 m", StringComparison.Ordinal), $"A fitted module does not scan 10 m: {ScanTerrain(terrain, player)}");
            Check(await PressAsync(InputControl.E).ConfigureAwait(false) == "Scanner module removed. The scanner reaches 5 m." && !World().Items.HasScannerModule &&
                World().Items.Count(InventoryItem.ScannerModule) == 1 && ReferenceEquals(power, World().Power) &&
                ScanTerrain(terrain, player).EndsWith("within 5 m", StringComparison.Ordinal), "A removed module still scans or is gone.");
            Check(Menu().Contains("\n    6 metal", StringComparison.Ordinal) &&
                await PressAsync(InputControl.Enter).ConfigureAwait(false) == "You do not carry enough material.", $"The second recipe cannot be chosen: {Menu()}");
            await PressAsync(InputControl.Down).ConfigureAwait(false);
            await GiveAsync(InventoryItem.DigModule, 1).ConfigureAwait(false);
            Check(Menu().Contains("\n    8 metal", StringComparison.Ordinal) &&
                Menu().Contains("    The tool digs small holes\n\nE Fit module\n", StringComparison.Ordinal), $"The dig module is not offered: {Menu()}");
            Check(await PressAsync(InputControl.E).ConfigureAwait(false) == "Dig module fitted. The tool digs small and large holes." && World().Items.HasDigModule &&
                !World().Items.HasScannerModule && await PressAsync(InputControl.E).ConfigureAwait(false) == "Dig module removed. The tool digs small holes." &&
                World().Items.Count(InventoryItem.DigModule) == 1, "The dig module cannot be fitted and removed.");
            await PressAsync(InputControl.Escape).ConfigureAwait(false);
            Check(!PanelOpen, "Escape does not close the recipes.");

            string Menu()
            {
                ShowWorkbench();
                return _workbenchShown.Text;
            }

            async Task<string?> PressAsync(InputControl control)
            {
                _workbench.Tell("");
                await HandleWorkbenchAsync(terrain, new InputSnapshot(++sequence, [new(InputEventKind.Pressed, InputDevice.Keyboard, control, sequence, 0, default, 0)],
                    [control], null, false), token).ConfigureAwait(false);
                return _workbench.Notice is { Length: > 0 } notice ? notice : null;
            }
        }

        CaveInventory World() => ReadInventory()!;
        PowerDevice Device(uint id) => World().Power.TryGetDevice(id, out var device) ? device : throw new InvalidOperationException("The device is gone.");

        BuildCommand Target(ConstructionBlockType type, short z) => new(_buildSession, ++sequence, World(), _published,
            new(World().Construction.Anchors is [var first, ..] ? first : anchor, 6, 4, z, type, 0), 0, false);

        async Task<uint> PlaceAsync(ConstructionBlockType type, short z)
        {
            var result = await CommitAsync(Target(type, z)).ConfigureAwait(false);
            Check(result == "Block committed.", $"{type} was not built: {result}");
            return World().Construction.Blocks[^1].Id;
        }

        async Task<string?> CommitAsync(BuildCommand command)
        {
            _notices.Clear();
            await CommitConstructionAsync(terrain, command, token).ConfigureAwait(false);
            return CurrentNotice;
        }

        BuildCommand? PickCableAt(uint id)
        {
            using var lease = terrain.TryRead() ?? throw new InvalidOperationException("The fixture lost its terrain.");
            var camera = Camera(terrain.View, player.Position, player.Heading);
            var hit = AimConstruction(lease, Collision(World().Construction), camera.Position, new(camera.Forward.X, camera.Forward.Y, camera.Forward.Z), out _);
            Check(hit?.BlockId == id, "The view misses the device.");
            return PickCable(World(), lease.Info, hit, null, ++sequence);
        }

        async Task<string?> CableAsync(uint from, uint to)
        {
            _cableFrom = 0;
            AimAt(from);
            Check(PickCableAt(from) is null && _cableFrom == from, "The first device is not marked.");
            AimAt(to);
            return await CommitAsync(PickCableAt(to) ?? throw new InvalidOperationException("The second device gives no cable.")).ConfigureAwait(false);
        }

        async Task RunAsync(int steps)
        {
            _notices.Clear();
            _powerSteps += steps;
            await AdvancePowerAsync(terrain, token).ConfigureAwait(false);
        }

        async Task GiveAsync(InventoryItem item, int quantity) =>
            Check(await PublishInventoryAsync(World(), InventoryOperations.Acquire(World().Items, [new(item, quantity)]).State, token).ConfigureAwait(false), "The fixture cannot give items.");

        async Task UseAsync(uint id, string? expected, bool take = false)
        {
            AimAt(id);
            var result = await UsePressAsync(take).ConfigureAwait(false);
            Check(result == expected, $"'{result}' instead of '{expected}'.");
        }

        async Task<string?> UsePressAsync(bool take)
        {
            _notices.Clear();
            Check(await HandlePowerAsync(terrain, player, new InputSnapshot(++sequence, [new(InputEventKind.Pressed, InputDevice.Keyboard, InputControl.U, sequence, 0, default, 0)],
                take ? [InputControl.LeftShift, InputControl.U] : [InputControl.U], null, false), token).ConfigureAwait(false), "U was not taken.");
            return CurrentNotice;
        }

        void AimAt(uint id)
        {
            for (_pitch = -0.8f; _pitch < 0.8f; _pitch += 0.05f)
                for (_yaw = -MathF.PI; _yaw < MathF.PI; _yaw += 0.05f)
                    if (AimPowerDevice(terrain, player, World())?.Id == id)
                        return;
            throw new InvalidOperationException("The player cannot see the device.");
        }

        void ProveVisuals()
        {
            ConstructionModelProof.EveryShapeFillsItsBox();
            ConstructionModelProof.StoneBlocksAreGrayAndDiffer();
            ConstructionModelProof.WallsAreTight();
            ConstructionModelProof.BlocksMatchTheRockOfCaves();
            var visuals = new ConstructionVisuals { CraftEnabled = true, LooseBodiesEnabled = true };
            // Blocks, cables and every kind of ground prop share one bounded stream.
            var identity = new Guid("87ac32eb-b206-4aa9-8a58-c066e950e678");
            foreach (var planet in new[] { new ReferencePlanet(identity, 42), new ReferencePlanet(identity, 42, ReferenceWorld.SummitSea) })
            foreach (var distant in new[] { false, true })
                foreach (var stones in new[] { false, true })
                    visuals.CreateStream(new ReferenceProps(planet, texturedStones: stones, distant: distant) { Fade = ReferenceProps.GameFade });
            visuals.CreateStream();
            var world = World();
            Check(visuals.Update(terrain.WorldIdentity, _published, world.Construction, power: world.Power), "The devices cannot be drawn.");
            Check(visuals.Update(terrain.WorldIdentity, _published, world.Construction, power: world.Power with { Revision = 99, Cables = [world.Power.Cables[0]] }) &&
                visuals.Update(terrain.WorldIdentity, _published, world.Construction, Target(ConstructionBlockType.Battery, 8).Target!.Value.Box, power: world.Power) &&
                visuals.Update(terrain.WorldIdentity, _published, world.Construction, Target(ConstructionBlockType.FloorLamp, 8).Target!.Value.Box, power: world.Power) &&
                visuals.Update(terrain.WorldIdentity, _published, ConstructionState.Empty), "A changed supply cannot be drawn.");
        }
    }
}
