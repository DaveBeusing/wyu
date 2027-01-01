using Groundwork.Persistence;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;
using static WorldsYetUnseen.Client.LocalEditReusePreviewProof;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    // Heated rooms: a dug pit below ground or below a roof of blocks, with a power failure, moved devices, saves and a death.
    private sealed partial class FeatureSoak
    {
        // What closes the room around the bundle.
        private LatticeCoordinate? _lid;
        private readonly List<uint> _roof = [];
        // Heater, generator, cable and fuel.
        private static readonly (InventoryItem Item, int Quantity)[] RoomNeeds = [(InventoryItem.Ore, 19), (InventoryItem.Metal, 4), (InventoryItem.Coal, 3)];
        // Cells at the rock where a block of the roof does not fit.
        private readonly List<(int X, int Z)> _edge = [];
        private const short RoofLayer = 11;
        private const int RoofStone = 125;

        private async Task PlayRoomAsync()
        {
            var home = _player.Position;
            var ready = true;
            await UnloadAsync().ConfigureAwait(false);
            foreach (var (item, needed) in RoomNeeds)
                ready &= await TakeFromChestsAsync(item, needed).ConfigureAwait(false);
            if (!ready)
            {
                ledger.RoomsLeftOut++;
                return;
            }
            var blocks = ledger.Rooms % 2 == 1;
            List<LatticeCoordinate> pit = [], quarry = [];
            await DigRoomAsync(home, pit, blocks ? 2 : 3).ConfigureAwait(false);
            // The roof takes more stone than the pit gives.
            if (blocks)
                await QuarryAsync(RoofStone, quarry).ConfigureAwait(false);
            pit.InsertRange(0, quarry);
            var top = quarry.Count;
            if (pit.Count - top < 2 || (blocks ? World.Items.Count(InventoryItem.Stone) < RoofStone : !IsClear(pit[0])))
            {
                ledger.RoomsLeftOut++;
                await LeaveRoomAsync(home, pit).ConfigureAwait(false);
                return;
            }

            var generator = await InstallAsync(ConstructionBlockType.FuelGenerator).ConfigureAwait(false);
            var heater = await InstallAsync(ConstructionBlockType.Heater).ConfigureAwait(false);
            if (generator == 0 || heater == 0 || !blocks && game.BuriedHold(pit[0]) is not null)
            {
                // A narrow pit, or a device that reaches into the lid.
                ledger.RoomsLeftOut++;
                foreach (var id in new[] { heater, generator }.Where(static id => id != 0))
                    await DismantleAsync(id).ConfigureAwait(false);
                await LeaveRoomAsync(home, pit).ConfigureAwait(false);
                return;
            }
            await CableAsync(generator, heater).ConfigureAwait(false);
            await CloseAsync().ConfigureAwait(false);
            for (var step = 0; step < 240; step++)
                await StandAsync().ConfigureAwait(false);
            if (game._room!.Current.Status == RoomStatus.Open)
            {
                // Beside the lid a shaft can stay that is a little wider than a cell, and at the rock a gap that no block fills.
                ledger.RoomsLeftOut++;
                ledger.StayedOpen++;
                if (!blocks)
                    await EditAsync(pit[0], VolumeBrushOperation.Remove).ConfigureAwait(false);
                foreach (var block in _roof.ToArray())
                    await DismantleAsync(block).ConfigureAwait(false);
                await DismantleAsync(heater).ConfigureAwait(false);
                await DismantleAsync(generator).ConfigureAwait(false);
                await LeaveRoomAsync(home, pit).ConfigureAwait(false);
                return;
            }
            await UseAsync(generator, PowerDeviceKind.FuelGenerator).ConfigureAwait(false);
            var closed = await LookAroundAsync(RoomStatus.Closed).ConfigureAwait(false);
            await ReopenAsync().ConfigureAwait(false);

            // An hour of power warms it.
            await WaitAsync(PowerRules.StepsPerHour).ConfigureAwait(false);
            Check(RoomHeat.Level(Device(PowerDeviceKind.Heater)) == 1, $"The heater reached {RoomHeat.Level(Device(PowerDeviceKind.Heater)):P0}.");
            await LookAroundAsync(RoomStatus.Closed).ConfigureAwait(false);
            await ReopenAsync().ConfigureAwait(false);

            // A power failure: half of the heat after two hours, none after more than four.
            await CableAsync(generator, heater).ConfigureAwait(false);
            Check(!World.Power.Cables.Any(cable => cable.First == heater || cable.Second == heater), "The cable stays.");
            await WaitAsync(2 * PowerRules.StepsPerHour).ConfigureAwait(false);
            Check(RoomHeat.Level(Device(PowerDeviceKind.Heater)) is > .4 and <= .5, $"Two hours without power leave {RoomHeat.Level(Device(PowerDeviceKind.Heater)):P0}.");
            await LookAroundAsync(RoomStatus.Closed).ConfigureAwait(false);
            await ReopenAsync().ConfigureAwait(false);
            await WaitAsync(3 * PowerRules.StepsPerHour).ConfigureAwait(false);
            Check(Device(PowerDeviceKind.Heater).Energy == 0, "The heat does not end.");
            await LookAroundAsync(RoomStatus.Closed).ConfigureAwait(false);
            ledger.Verify(World);

            // Warm again, switched off and on, opened and closed.
            await CableAsync(generator, heater).ConfigureAwait(false);
            await UseAsync(PowerDeviceKind.Heater).ConfigureAwait(false);
            await WaitAsync(300).ConfigureAwait(false);
            Check(Device(PowerDeviceKind.Heater) is { Energy: 0, Input: 1 }, "A heater that is off gets warm.");
            await ReopenAsync().ConfigureAwait(false);
            await UseAsync(PowerDeviceKind.Heater).ConfigureAwait(false);
            await WaitAsync(PowerRules.StepsPerHour).ConfigureAwait(false);
            await OpenAsync().ConfigureAwait(false);
            await LookAroundAsync(RoomStatus.Open).ConfigureAwait(false);
            await ReopenAsync().ConfigureAwait(false);
            await CloseAsync().ConfigureAwait(false);
            var again = await LookAroundAsync(RoomStatus.Closed).ConfigureAwait(false);
            Check(Math.Abs(again.CubicMeters - closed.CubicMeters) < 0.5, $"The closed room has {again.CubicMeters} instead of {closed.CubicMeters} m³.");

            // The heater moves to another place in the room, cold.
            await DismantleAsync(heater).ConfigureAwait(false);
            await LookAroundAsync(null).ConfigureAwait(false);
            heater = await InstallAsync(ConstructionBlockType.Heater, last: true).ConfigureAwait(false);
            Check(heater != 0, "The heater does not fit into its room again.");
            await CableAsync(heater, generator).ConfigureAwait(false);
            await WaitAsync(PowerRules.StepsPerHour).ConfigureAwait(false);
            await LookAroundAsync(RoomStatus.Closed).ConfigureAwait(false);
            await ReopenAsync().ConfigureAwait(false);
            ledger.Verify(World);

            // Death in the closed room. The way back leads through the roof.
            _lid = blocks ? null : pit[0];
            var foot = _player.Position;
            await DieAsync().ConfigureAwait(false);
            ledger.ExtraDeaths++;
            Check(World.Life.FindBundle(World.Items) is { } bundle && Length(Subtract(bundle.Position, foot)) < 4, $"No bundle lies in the room at {foot}.");
            await ReturnAsync(direct: true).ConfigureAwait(false);
            _lid = null;

            foreach (var block in _roof.ToArray())
                await DismantleAsync(block).ConfigureAwait(false);
            await DismantleAsync(heater).ConfigureAwait(false);
            await DismantleAsync(generator).ConfigureAwait(false);
            ledger.Verify(World);
            await LeaveRoomAsync(home, pit).ConfigureAwait(false);
            ledger.Rooms++;
            ledger.BlockRooms += blocks ? 1 : 0;

            async Task CloseAsync()
            {
                if (blocks)
                {
                    await BuildRoofAsync().ConfigureAwait(false);
                    for (var step = 0; step < 240; step++)
                        await StandAsync().ConfigureAwait(false);
                    // At the rock a gap can stay where no block fits. Blocks below it close the room.
                    if (game._room!.Current.Status == RoomStatus.Open)
                        await PatchRoofAsync().ConfigureAwait(false);
                }
                else
                    Check(await EditAsync(pit[0], VolumeBrushOperation.Add).ConfigureAwait(false), $"The room at {pit[0]} stays open: {game.BuriedHold(pit[0]) ?? game.FillHold(terrain, pit[0])}");
            }

            async Task OpenAsync()
            {
                if (!blocks)
                {
                    Check(await EditAsync(pit[0], VolumeBrushOperation.Remove).ConfigureAwait(false), "The room stays closed.");
                    return;
                }
                // Four blocks, because a gap of one can lie at the wall.
                foreach (var id in _roof.OrderBy(Aside).Take(4).ToArray())
                    await DismantleAsync(id).ConfigureAwait(false);
            }
        }

        private async Task DigRoomAsync(PlanetVector home, List<LatticeCoordinate> pit, int depth)
        {
            var up = Unit(home);
            var ahead = LevelHeading(planet is null ? Scale(CavePlanet.Heading, -1) : planet.StartHeading(home), up);
            // A room that did not close is tried again at another place.
            var number = ledger.Rooms + ledger.RoomsLeftOut;
            var (sine, cosine) = Math.SinCos(planet is null ? number % 5 * 0.4 - 0.8 : number * 2.4 + 1.2);
            var spot = Add(home, Scale(Add(Scale(ahead, cosine), Scale(CraftPose.Cross(up, ahead), sine)), 22));
            await RelocateAsync(planet is null ? spot : OnGround(spot)).ConfigureAwait(false);
            _mouth = _player.Position;
            while (pit.Count < 5 && (pit.Count < depth || depth > 2 && !IsClear(pit[0])))
            {
                if (planet is { HasSea: true } && game.WaterDepth(_player.Position) > -2.5)
                    break;
                var center = game.Descriptor.SampleAt(Add(_player.Position, Scale(Unit(_player.Position), -1))).Vertex;
                if (!await EditAsync(center, VolumeBrushOperation.Remove).ConfigureAwait(false))
                    break;
                pit.Add(center);
                for (var step = 0; step < 60; step++)
                    await StandAsync().ConfigureAwait(false);
            }
        }

        /// <summary>Digs holes around the mouth of the pit until the player has enough stone.</summary>
        private async Task QuarryAsync(int wanted, List<LatticeCoordinate> quarry)
        {
            for (var hole = 0; hole < 14 && World.Items.Count(InventoryItem.Stone) < wanted; hole++)
            {
                var up = Unit(_mouth!.Value);
                var ahead = LevelHeading(_player.Heading, up);
                var (sine, cosine) = Math.SinCos(hole * Math.Tau / 14);
                var center = game.Descriptor.SampleAt(Add(_mouth.Value, Subtract(Scale(Add(Scale(ahead, cosine), Scale(CraftPose.Cross(up, ahead), sine)), 10), Scale(up, 2.5)))).Vertex;
                if (await EditAsync(center, VolumeBrushOperation.Remove).ConfigureAwait(false))
                    quarry.Add(center);
            }
        }

        private async Task LeaveRoomAsync(PlanetVector home, List<LatticeCoordinate> pit)
        {
            await RelocateAsync(home).ConfigureAwait(false);
            for (var index = pit.Count - 1; index >= 0; index--)
                await FillAsync(pit[index]).ConfigureAwait(false);
        }

        /// <summary>Fills a hole. On a slope that takes more stone than the hole gave, and an open pit would trap the player later.</summary>
        private async Task FillAsync(LatticeCoordinate center)
        {
            for (var place = 0; planet is not null && place < 8 && game.BuriedHold(center) is null && game.FillHold(terrain, center) is not null; place++)
            {
                // Closed holes far below the ground give the rest.
                var up = Unit(_player.Position);
                var ahead = planet.StartHeading(_player.Position);
                var (sine, cosine) = Math.SinCos(ledger.Quarries++ * 2.4);
                var stone = Subtract(OnGround(Add(_player.Position, Scale(Add(Scale(ahead, cosine), Scale(CraftPose.Cross(up, ahead), sine)), 5 + ledger.Quarries % 7))), Scale(up, 7));
                await EditAsync(game.Descriptor.SampleAt(stone).Vertex, VolumeBrushOperation.Remove).ConfigureAwait(false);
            }
            // Ore in the hole and a bed leave less stone. The chests of the base have it.
            if (planet is null && game.BuriedHold(center) is null && game.FillHold(terrain, center) is not null)
                await TakeFromChestsAsync(InventoryItem.Stone, 91).ConfigureAwait(false);
            await EditAsync(center, VolumeBrushOperation.Add).ConfigureAwait(false);
        }

        private async Task WaitAsync(int steps)
        {
            for (var step = 0; step < steps; step++)
                await StepAsync(null).ConfigureAwait(false);
        }

        /// <summary>Waits for the search and compares the room with rays through the real collision, and the air with the rules.</summary>
        private async Task<Room> LookAroundAsync(RoomStatus? wanted)
        {
            // The air follows once in a second, so a heater that just starts is a little ahead of it.
            for (var step = 0; step < 600; step++)
                await StandAsync().ConfigureAwait(false);
            var outside = game.ReadAirTemperature(terrain, _player.Position);
            var air = game._airTemperature!.Value;
            if (wanted is null)
            {
                Check(Math.Abs(air - outside) < 0.2, $"Without a heater the room has {air:F1} °C, outside {outside:F1} °C.");
                return Room.Unknown;
            }
            var room = game._room!.Current;
            var heater = Device(PowerDeviceKind.Heater);
            var (away, seen) = Rays();
            Check(room.Status == wanted && (wanted == RoomStatus.Open || room.Heaters is [var id] && id == heater.Id),
                $"The room at {_player.Position} is {room}, but should be {wanted}. {away} of 400 rays leave it, and they see {seen:F0} m³.");
            var level = heater.Energy / 1_200_000d;
            if (wanted == RoomStatus.Closed)
            {
                Check(away <= 8 && room.CubicMeters > 0.6 * seen && room.CubicMeters < 100, $"The closed room has {room.CubicMeters:F1} m³, but {away} of 400 rays leave it and see {seen:F1} m³.");
                var expected = outside + (20 - outside) * Math.Min(1, level * 100 / room.CubicMeters);
                // Close to a heater with little heat the air is a little warmer than in the rest of the room.
                Check(air > expected - 0.3 && (air < expected + 0.3 || air <= outside + 10 * level + 0.3) && air <= 20.01,
                    $"A room of {room.CubicMeters:F1} m³ at {level:P0} heat has {air:F1} instead of {expected:F1} °C, outside {outside:F1} °C.");
            }
            else
                Check(away > 0 && air >= outside - 0.2 && air <= outside + 10 * level + 0.2, $"The open room has {air:F1} °C, outside {outside:F1} °C. {away} rays leave it.");
            return room;

            (int Away, double Seen) Rays()
            {
                using var lease = terrain.TryRead() ?? throw new InvalidOperationException("The terrain cannot be read.");
                var blocks = game.Collision(World.Construction);
                var eye = Add(_player.Position, Scale(Unit(_player.Position), 0.9));
                Span<VolumeRayHit> hits = stackalloc VolumeRayHit[4];
                var (leave, volume) = (0, 0d);
                for (var ray = 0; ray < 400; ray++)
                {
                    var x = 1 - (2 * ray + 1) / 400d;
                    var (sine, cosine) = Math.SinCos(ray * 2.399963229728653);
                    var side = Math.Sqrt(1 - x * x);
                    PlanetVector way = new(x, side * cosine, side * sine);
                    var ground = lease.Raycast(eye, Add(eye, Scale(way, 15)), hits);
                    var far = ground.Count > 0 ? Length(Subtract(hits[0].Position, eye)) : 15;
                    if (blocks.Raycast(eye, way, far) is { } block)
                        far = block.Distance;
                    else if (ground.Count == 0)
                    {
                        leave++;
                        continue;
                    }
                    volume += far * far * far;
                }
                return (leave, volume / 400 * 4 / 3 * Math.PI);
            }
        }

        /// <summary>Saves and opens the save in a second game, which must find the same room, heat and material.</summary>
        private async Task ReopenAsync()
        {
            await StandAsync().ConfigureAwait(false);
            var saved = await SaveAsync().ConfigureAwait(false);
            // A world with files is opened again between the sessions.
            if (slot is not null)
                return;
            var look = new FeatureSoakLedger { Start = ledger.Start, Expected = (game._room!.Current, game._airTemperature!.Value), Camp = ledger.Camp };
            var (count, devices) = (FeatureSoakLedger.Count(World), World.Power.Devices);
            GameHost.ReopenSoak(planet is null ? VolumeWorldSlot.WorldProfile.Seamed : planet.HasSea ? VolumeWorldSlot.WorldProfile.SummitSea : VolumeWorldSlot.WorldProfile.Reference,
                saved, look, token);
            Check(look.Found == (count, string.Join('|', devices)), $"A save holds {look.Found}, but the world has {(count, string.Join('|', devices))}.");
            ledger.Reopened++;
        }

        /// <summary>The second game: the first look after the save was opened.</summary>
        internal async Task<VolumeCheckpoint> LookAsync(VolumeCheckpoint saved)
        {
            game.ApplyAudioSettings(game.AudioSettings with { Keys = _keys });
            await OpenAsync(saved).ConfigureAwait(false);
            ledger.Found = (FeatureSoakLedger.Count(World), string.Join('|', World.Power.Devices));
            for (var step = 0; step < 59; step++)
                await StandAsync().ConfigureAwait(false);
            for (var step = 0; step < 240 && game._room is not { IsFinished: true }; step++)
                await StandAsync().ConfigureAwait(false);
            for (var step = 0; step < 61; step++)
                await StandAsync().ConfigureAwait(false);
            var (room, air) = ledger.Expected!.Value;
            var now = game._room!.Current;
            Check(now.Status == room.Status && now.CubicMeters == room.CubicMeters && now.Heaters.SequenceEqual(room.Heaters), $"After loading the room is {now} instead of {room}.");
            Check(Math.Abs(game._airTemperature!.Value - air) < 0.6, $"After loading the room has {game._airTemperature:F1} instead of {air:F1} °C.");
            return await SaveAsync().ConfigureAwait(false);
        }

        // ---- Blocks

        private double Aside(uint id)
        {
            Check(BaseOperations.TryGetCenter(World.Construction, id, out var center), "A block is gone.");
            var up = Unit(_player.Position);
            var way = Subtract(center, _player.Position);
            return Length(Subtract(way, Scale(up, Dot(way, up))));
        }

        /// <summary>Places a device at the first place beside the player that the game accepts, or returns 0.</summary>
        private async Task<uint> InstallAsync(ConstructionBlockType type, bool last = false)
        {
            var anchor = RoomAnchor();
            var places = (from y in Enumerable.Range(0, 5) from x in Enumerable.Range(-6, 11) from z in Enumerable.Range(-6, 11) select ((short)x, (short)y, (short)z)).ToArray();
            foreach (var orientation in new byte[] { 0, ConstructionOrientation.RotateAroundY(0) })
            foreach (var (x, y, z) in last ? places.OrderBy(static place => place.Item2).ThenByDescending(static place => place.Item1).ThenByDescending(static place => place.Item3) : places.AsEnumerable())
                if (await TryPlaceAsync(new(anchor, x, y, z, type, orientation)).ConfigureAwait(false))
                    return World.Construction.Blocks[^1].Id;
            return 0;
        }

        /// <summary>The grid of the room starts at the feet of the player.</summary>
        private ConstructionAnchor RoomAnchor()
        {
            foreach (var anchor in World.Construction.Anchors)
                if (Length(Subtract(anchor.Position, _player.Position)) < 3)
                    return anchor;
            Check(ConstructionAnchor.TryCreate(_player.Position, out var made), "The room has no grid.");
            return made;
        }

        private async Task<bool> TryPlaceAsync(ConstructionTarget target)
        {
            BuildCommand command = new(game._buildSession, _input + 1, World, game._published, target, 0, false);
            using (var lease = terrain.TryRead() ?? throw new InvalidOperationException("The terrain cannot be read."))
                if (PlanConstruction(lease, World, _player, command, out _) is not { Status: ConstructionStatus.Applied })
                    return false;
            _input++;
            await CommitAsync(command).ConfigureAwait(false);
            return true;
        }

        /// <summary>One layer of stone cubes above the head, as far as the air goes.</summary>
        private async Task BuildRoofAsync()
        {
            var anchor = RoomAnchor();
            for (var step = 0; step < 60; step++)
                await WalkToAsync(anchor.Position).ConfigureAwait(false);
            _edge.Clear();
            Queue<(int X, int Z)> open = new([(0, 0)]);
            HashSet<(int X, int Z)> seen = [(0, 0)];
            while (open.TryDequeue(out var cell))
            {
                Check(seen.Count < 600, "The pit is too wide for a roof.");
                // Another block or the ground can be there already.
                if (await TryPlaceAsync(new(anchor, (short)cell.X, RoofLayer, (short)cell.Z, ConstructionBlockType.StoneCube, 0)).ConfigureAwait(false))
                    _roof.Add(World.Construction.Blocks[^1].Id);
                else if (!World.Construction.Blocks.Any(block => block.AnchorId == anchor.Id && block.X == cell.X && block.Y == RoofLayer && block.Z == cell.Z))
                {
                    Check(World.Items.Count(InventoryItem.Stone) > 0, "The roof needs more stone.");
                    _edge.Add(cell);
                    continue;
                }
                foreach (var next in new[] { (cell.X + 1, cell.Z), (cell.X - 1, cell.Z), (cell.X, cell.Z + 1), (cell.X, cell.Z - 1) })
                    if (seen.Add(next))
                        open.Enqueue(next);
            }
        }

        /// <summary>Closes gaps at the rock with blocks of a slightly moved grid, one layer lower.</summary>
        private async Task PatchRoofAsync()
        {
            var anchor = RoomAnchor();
            ledger.Gaps++;
            List<(int X, int Z)> gaps = [];
            using (var lease = terrain.TryRead() ?? throw new InvalidOperationException("The terrain cannot be read."))
            {
                var probe = new RoomProbe(lease, game.Descriptor, game.WaterDepth);
                foreach (var (x, z) in _edge)
                    if (probe.Probe(anchor.Frame.ToWorld(new((x + .5) * ConstructionGridBounds.CellMeters, (RoofLayer + .5) * ConstructionGridBounds.CellMeters, (z + .5) * ConstructionGridBounds.CellMeters))) == RoomGround.Air)
                        gaps.Add((x, z));
            }
            Check(gaps.Count > 0, $"The room at {_player.Position} is open, but the roof has no gap.");
            foreach (var (x, z) in gaps)
            {
                var placed = false;
                for (var move = 0; move < 49 && !placed; move++)
                {
                    var (aside, ahead) = ((move % 7 - 3) * .04, (move / 7 - 3) * .04);
                    if (!ConstructionAnchor.TryCreate(Add(anchor.Position, Add(Scale(anchor.Frame.XAxis, aside), Scale(anchor.Frame.ZAxis, ahead))), out var moved))
                        continue;
                    placed = await TryPlaceAsync(new(moved, (short)x, RoofLayer - 1, (short)z, ConstructionBlockType.StoneCube, 0)).ConfigureAwait(false);
                }
                if (placed)
                    _roof.Add(World.Construction.Blocks[^1].Id);
            }
        }

        private async Task DismantleAsync(uint id)
        {
            for (var way = 0; !TryLook(id); way++)
            {
                Check(way < 16, $"The player at {_player.Position} cannot see block {id}.");
                // Another place in the room, and at last from above.
                if (way == 8 && _mouth is { } mouth)
                    await RelocateAsync(mouth).ConfigureAwait(false);
                for (var step = 0; step < 60; step++)
                    await WalkAsync(Math.Cos(way * Math.PI / 4), Math.Sin(way * Math.PI / 4)).ConfigureAwait(false);
            }
            var held = World.Power.TryGetDevice(id, out var device) ? device.Energy : 0;
            await CommitAsync(new(game._buildSession, ++_input, World, game._published, null, id, true)).ConfigureAwait(false);
            Check(!World.Construction.TryGetBlock(id, out _) && !World.Power.TryGetDevice(id, out _), "A dismantled block stays.");
            ledger.EnergyDismantled += held;
            _roof.Remove(id);
        }

        /// <summary>Turns the view to a block that nothing hides.</summary>
        private bool TryLook(uint id)
        {
            Check(World.Construction.TryGetBlock(id, out var block) && World.Construction.TryGetAnchor(block.AnchorId, out _), "A block is gone.");
            var box = block.Box(World.Construction.Anchors.First(anchor => anchor.Id == block.AnchorId));
            using var lease = terrain.TryRead() ?? throw new InvalidOperationException("The terrain cannot be read.");
            for (var part = 0; part < 125; part++)
            {
                // The middle first, then the rest of the block.
                var (x, y, z) = part == 0 ? (0d, 0d, 0d) : ((part % 5 - 2) * 0.45, (part / 5 % 5 - 2) * 0.45, (part / 25 - 2) * 0.45);
                var point = Add(box.Center, Add(Scale(box.XAxis, x * box.HalfExtent.X), Add(Scale(box.YAxis, y * box.HalfExtent.Y), Scale(box.ZAxis, z * box.HalfExtent.Z))));
                var up = Unit(_player.Position);
                var ahead = LevelHeading(_player.Heading, up);
                var way = Unit(Subtract(point, WalkingEye(_player.Position)));
                game._pitch = (float)Math.Asin(Math.Clamp(Dot(way, up), -1, 1));
                game._yaw = (float)Math.Atan2(Dot(way, CraftPose.Cross(ahead, up)), Dot(way, ahead));
                if (game.CurrentDismantleTarget(terrain, lease, World.Construction, _player) == id)
                    return true;
            }
            return false;
        }

        /// <summary>From above back into a room that is closed: through the ground or through the blocks of the roof.</summary>
        private async Task OpenRoofAsync()
        {
            if (_lid is null && _roof.Count == 0)
                return;
            if (_lid is { } lid)
                Check(await EditAsync(lid, VolumeBrushOperation.Remove).ConfigureAwait(false), "The lid stays.");
            for (var step = 0; step < 240; step++)
                await StandAsync().ConfigureAwait(false);
            foreach (var id in _roof.OrderBy(Aside).Take(36).ToArray())
                await DismantleAsync(id).ConfigureAwait(false);
            // The stone of the roof comes on top of what the player had.
            ledger.Belongings.All = FeatureSoakLedger.List(World.Life.FindBundle(World.Items)!.Stacks.Concat(World.Items.Carried));
        }

        private bool Reaches(InventoryContainer chest)
        {
            using var lease = terrain.TryRead() ?? throw new InvalidOperationException("The terrain cannot be read.");
            return CanAccessInventory(lease, _player.Position, chest, game.Collision(World.Construction));
        }

        /// <summary>Puts stone and made chests away, because an overloaded player does not dig. The holes beside the pit give new stone.</summary>
        private async Task UnloadAsync()
        {
            foreach (var chest in World.Items.Containers.Where(Reaches).ToArray())
                foreach (var stack in World.Items.Carried.Where(static stack => stack.Item is InventoryItem.Stone or InventoryItem.Chest).ToArray())
                    for (var quantity = stack.Quantity; quantity > 0; quantity /= 2)
                        if (InventoryOperations.Transfer(World.Items, 0, chest.Id, stack.Slot, quantity).Status == InventoryChangeStatus.Applied)
                        {
                            await RequestAsync(InventoryAction.Transfer, 0, chest.Id, stack.Slot, quantity).ConfigureAwait(false);
                            break;
                        }
        }

        /// <summary>Takes from the chests in reach until the player carries enough.</summary>
        private async Task<bool> TakeFromChestsAsync(InventoryItem item, int wanted)
        {
            foreach (var chest in World.Items.Containers)
            {
                var missing = wanted - World.Items.Count(item);
                if (missing <= 0)
                    break;
                if (!Reaches(chest))
                    continue;
                if (chest.Stacks.FirstOrDefault(stack => stack.Item == item) is not { Quantity: > 0 } stack)
                    continue;
                var taken = (ushort)Math.Min(missing, stack.Quantity);
                if (InventoryOperations.Transfer(World.Items, chest.Id, 0, stack.Slot, taken).Status == InventoryChangeStatus.Applied)
                    await RequestAsync(InventoryAction.Transfer, chest.Id, slot: stack.Slot, quantity: taken).ConfigureAwait(false);
            }
            return World.Items.Count(item) >= wanted;
        }

        /// <summary>What the heaters gave off: the power that they got and the heat that is missing since.</summary>
        private void CountHeat(PowerState before, int steps)
        {
            var after = World.Power;
            if (ReferenceEquals(before, after))
                return;
            foreach (var device in before.Devices)
            {
                if (device.Kind != PowerDeviceKind.Heater)
                    continue;
                Check(after.TryGetDevice(device.Id, out var now), "A heater is gone.");
                var powered = device.Input == 0 && before.Cables.Any(cable => (cable.First == device.Id || cable.Second == device.Id) &&
                    before.TryGetDevice(cable.First == device.Id ? cable.Second : cable.First, out var source) && source is { Kind: PowerDeviceKind.FuelGenerator, Input: > 0 });
                ledger.HeatLost += (powered ? (long)steps * PowerRules.HeaterWatts : 0) + device.Energy - now.Energy;
            }
        }
    }
}
