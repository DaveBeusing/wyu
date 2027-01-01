using Groundwork.Core;
using Groundwork.Persistence;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static System.Buffers.Binary.BinaryPrimitives;
using static WorldsYetUnseen.Client.FlightVector;
using static WorldsYetUnseen.Client.LocalEditReusePreviewProof;

namespace WorldsYetUnseen.Client;

internal static partial class GameHost
{
    /// <summary>Building, choosing and saving a bed, and the way back to it, without a renderer.</summary>
    internal static void VerifyBed()
    {
        VerifyBedSaves();
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        Console.WriteLine(RunEditProofWorld(world => VolumeExploration.VerifyBedAsync(world, cancel.Token), initialState: static id => new CaveInventory(id,
            InventoryOperations.Acquire(InventoryOperations.Equip(InventoryState.Empty with { Carried = [new(0, InventoryItem.Tool, 1)] }, 0).State,
                [new(InventoryItem.Stone, 40)], allowOverload: true).State)));
        _ = RunEditProofWorld(static world => VolumeExploration.VerifyFloodedBedAsync(world), initialState: static id => new CaveInventory(id, InventoryState.Starter));
    }

    private static void VerifyBedSaves()
    {
        var planet = new ReferencePlanet(new Guid("00112233-4455-6677-8899-aabbccddeeff"), 42).Descriptor;
        var player = new PlanetWalkState(new(0, planet.RadiusMeters, 0), new(1, 0, 0), default);
        var building = new ConstructionState(1, 4, [new(1, 8_000_000, 0, 0, 1)],
            [new(2, 1, 0, 0, 0, ConstructionBlockType.StoneCube, 0), new(3, 1, 4, 0, 0, ConstructionBlockType.Bed, 0)]);
        var dropped = InventoryOperations.Relieve(InventoryState.Starter, new(0, planet.RadiusMeters, 1)).State;
        for (byte orientation = 0; orientation < ConstructionOrientation.Count; orientation++)
            Check((building with { Blocks = [building.Blocks[1] with { Orientation = orientation }] }).IsValid() ==
                ConstructionOrientation.IsLevel(orientation), "A saved bed stands on its end.");
        foreach (var life in new PlayerLife[] { new(SurvivalState.Healthy, 0, 3), new(new(5_432, -5_100, 7, 59), 0, 3), new(default(SurvivalState) with { RestSeconds = 10 }, dropped.Containers[0].Id, 3) })
        {
            var (bytes, plain) = (Encode(life), Encode(life with { Bed = 0 }));
            Check(Decode(bytes, out var read) == SaveGameValidation.Valid && read == life, "The chosen bed did not survive a save.");
            Check(bytes.Length == plain.Length + (life.State.IsHealthy ? 32 : 4), "A bed takes another size.");
            // A bed that is gone or that never was one leaves no trace.
            foreach (var bed in new uint[] { 2, 9 })
                Check(Encode(life with { Bed = bed }).AsSpan().SequenceEqual(plain), "A missing bed changes the save.");
            foreach (var bed in new uint[] { 0, 2, 9 })
            {
                var damaged = bytes.ToArray();
                var state = InventoryCheckpoint.HeaderBytes + ReadUInt16LittleEndian(damaged.AsSpan(8)) + ReadUInt16LittleEndian(damaged.AsSpan(10)) + 12;
                WriteUInt32LittleEndian(damaged.AsSpan(state + LifeCheckpoint.Bytes), bed);
                Check(Decode(damaged, out _) == SaveGameValidation.Malformed, $"A save with block {bed} as bed loaded.");
            }
            for (var length = 0; length < bytes.Length; length++)
                Check(Decode(bytes[..length], out _) != SaveGameValidation.Valid, $"A save of {length} bytes loaded.");
        }
        Console.WriteLine("PASS: a chosen bed adds 4 bytes to the saved health, or 32 bytes to a save without it; without a bed the save stays the same.");

        byte[] Encode(PlayerLife life)
        {
            var result = new byte[VolumeCheckpoint.MaximumGameBytes];
            var length = InventoryCheckpoint.Write(dropped, building, null, player, 5, 123, null, [], WaypointState.Empty, PowerState.Empty, life, result);
            Check(length > 0, "The save exceeds its budget.");
            return result[..length];
        }

        SaveGameValidation Decode(byte[] game, out PlayerLife life) => InventoryCheckpoint.Read(
            new VolumeCheckpoint(new(Guid.NewGuid(), 0, Guid.NewGuid()), Guid.NewGuid(), planet, 7, 5, new byte[8], game, player: player),
            out _, out _, out _, out _, out _, out _, out _, out _, out life);
    }
}

internal sealed partial class VolumeExploration
{
    /// <summary>Below the sea a bed is no place to return to, also in a dug room.</summary>
    internal static Task<bool> VerifyFloodedBedAsync(WorldSafetyPorts world)
    {
        var planet = new ReferencePlanet(new Guid("87ac32eb-b206-4aa9-8a58-c066e950e678"), 42, ReferenceWorld.SummitSea);
        using var exploration = new VolumeExploration(world, planet, null!, null, null, null, null);
        // Just above the sea only the bed itself is dry, because the ground beside it can be lower.
        foreach (var (height, count) in new[] { (-3, 0), (0, 1), (60, 17) })
        {
            Check(ConstructionAnchor.TryCreate(new(0, planet.Descriptor.RadiusMeters + height, 0), out var anchor), "The fixture has no grid.");
            var current = exploration.ReadInventory()! with
            {
                Construction = new(1, 3, [anchor with { Id = 1 }], [new(2, 1, 0, 0, 0, ConstructionBlockType.Bed, 0)]),
                Life = new(SurvivalState.Healthy, 0, 2)
            };
            Check(exploration.FindBedPlaces(current).Length == count, $"A bed {height} m above the sea gives {exploration.FindBedPlaces(current).Length} places.");
        }
        return Task.FromResult(true);
    }

    internal static async Task<string> VerifyBedAsync(WorldSafetyPorts world, CancellationToken token)
    {
        var planet = new ReferencePlanet(new Guid("87ac32eb-b206-4aa9-8a58-c066e950e678"), 42);
        using var exploration = new VolumeExploration(world, planet, null!, null, null, null, null) { UnsavedPlanet = true };
        using var terrain = exploration.CreateTerrain(restore: false);
        var result = await exploration.ProveBedAsync(terrain, token).ConfigureAwait(false);
        terrain.Stop();
        return result;
    }

    private async Task<string> ProveBedAsync(VolumeStreamingCoordinator terrain, CancellationToken token)
    {
        ulong sequence = 0;
        var home = FindHome()!.Value;
        // Away from the start, so both places differ.
        var away = Unit(Add(home, Scale(LevelHeading(default, Unit(home)), 600)));
        var ground = Descriptor.RadiusMeters + 100;
        while (Field.SampleDensity(Descriptor.SampleAt(Scale(away, ground)).Vertex) >= 0)
            ground--;
        var player = new PlanetWalkState(Scale(away, ground + 2), LevelHeading(East, away), default);
        await PublishScanTerrainAsync(terrain, player.Position, token).ConfigureAwait(false);
        Finish(await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
        for (var step = 0; step < 120; step++)
            player = await StepForProofAsync(terrain, player, null, token).ConfigureAwait(false);
        Check(NextReturn() is { ToBed: false, Places: not null }, "A world without a bed leads elsewhere than to the start.");

        // Two beds in the air in front of the player. The last one placed counts, until U chooses the other one.
        Check(ConstructionAnchor.TryCreate(Add(player.Position, Scale(away, 1)), out var anchor), "The fixture has no grid.");
        var first = await PlaceAsync(3).ConfigureAwait(false);
        Check(World().Life.Bed == first && World().Items.Count(InventoryItem.Stone) == 20, "The first bed is not chosen or has another price.");
        var second = await PlaceAsync(-7).ConfigureAwait(false);
        Check(World().Life.Bed == second && World().Items.Count(InventoryItem.Stone) == 0, "The second bed is not chosen.");
        AimAt(first);
        Check(DescribeBed(terrain, player) == "Bed\n\nU return here after a death", $"The other bed shows: {DescribeBed(terrain, player)}");
        Check(await UseAsync().ConfigureAwait(false) == "You return to this bed when you die." && World().Life.Bed == first &&
            DescribeBed(terrain, player) == "Bed\nYou return here when you die.", "U does not choose the bed.");
        var chosen = World();
        Check(await UseAsync().ConfigureAwait(false) == "You already return to this bed." && ReferenceEquals(chosen, World()), "Choosing it again changes the world.");
        AimAt(second);
        Check(await DismantleAsync(second).ConfigureAwait(false) == "Block dismantled. Materials returned." && World().Life.Bed == first, "The other bed changed the choice.");
        AimAt(first);
        Check(await DismantleAsync(first).ConfigureAwait(false) == "Your bed is dismantled. You return to the start of this world." &&
            World().Items.Count(InventoryItem.Stone) == 40 && NextReturn() is { ToBed: false }, "A dismantled bed still counts.");

        // A bed under the ground says so, also when the head of the player would stick out. Terrain that is not loaded is no reason.
        const string filled = "Bed\nYou return here when you die.\nGround, water or blocks leave no place here. You would return to the start.";
        using (var lease = terrain.TryRead()!)
            foreach (var (height, free) in new[] { (1.0, true), (-0.5, true), (-1.5, false), (-4, false) })
            {
                Check(ConstructionAnchor.TryCreate(Add(player.Position, Scale(away, height)), out var spot), "The bed has no grid.");
                var buried = World() with { Construction = new(1, 3, [spot with { Id = 1 }], [new(2, 1, 0, 0, 0, ConstructionBlockType.Bed, 0)]), Life = World().Life with { Bed = 2 } };
                Check(FindBedPlaces(buried).Length > 0 && DescribeBed(lease, buried, 2) == (free ? "Bed\nYou return here when you die." : filled) &&
                    DescribeBed(null, buried, 2) == "Bed\nYou return here when you die.",
                    $"A bed at {height} m shows: {DescribeBed(lease, buried, 2)}");
            }

        // A closed house around a bed: floor, walls and roof, 2.75 m high inside. Nobody may wake outside or in a wall.
        Check(ConstructionAnchor.TryCreate(Add(player.Position, Scale(away, 3)), out var site), "The house has no grid.");
        var walls = (from x in Enumerable.Range(-8, 16) from z in Enumerable.Range(-5, 10) from y in Enumerable.Range(-1, 13)
            where x is -8 or 7 || z is -5 or 4 || y is -1 or 11 select (x, y, z)).ToArray();
        var house = Build(-5, -4);
        Check(house.Construction.IsValid() && await CommitStateAsync(terrain, World(), house, token).ConfigureAwait(false), "The house was not built.");
        var (toHouse, toBed) = NextReturn();
        var places = toHouse!.ToArray();
        Check(toBed && places.Length > 1 && places.All(Inside), "A place lies outside the house.");

        while (!World().Life.State.IsDead)
            player = await StepForProofAsync(terrain, player, 60, token).ConfigureAwait(false);
        Check(World().Life.Bed != 0 && World().Life.Bundle != 0, "The death lost the bed or the bundle.");
        player = await ReturnForProofAsync(terrain, player, token, places).ConfigureAwait(false);
        Check(Inside(player.Position) && !Collision(house.Construction).Intersects(CaveTerrain.Body(player.Position)), "The player does not wake in the house.");
        await OpenMovementAsync(terrain, token).ConfigureAwait(false);
        Check(await ReviveAsync(terrain, token).ConfigureAwait(false) && World().Life is { State.IsHealthy: true, Bed: not 0 }, "The player did not recover with the bed.");
        for (var step = 0; step < 120; step++)
            player = await StepForProofAsync(terrain, player, null, token).ConfigureAwait(false);
        Check(Inside(player.Position), "The player fell out of the house.");

        // A roof right above the bed leaves the floor beside it. Blocks on all sides leave nothing, and the start takes over.
        var bed = World().Life.FindBed(World().Construction)!.Value;
        var low = World() with { Construction = Cover(World().Construction, static y => y == 6) };
        Check(FindBedPlaces(low) is { Length: > 0 } beside && beside.All(Inside) && beside.Length < places.Length,
            $"A low roof leaves the wrong places: {FindBedPlaces(low).Length} of {places.Length}.");
        var stacked = World() with { Construction = World().Construction with { Blocks = World().Construction.Blocks.Add(bed with { Id = World().Construction.NextId, Y = 2 }),
            NextId = World().Construction.NextId + 1 } };
        Check(stacked.Construction.IsValid() && FindBedPlaces(stacked) is { Length: > 0 } below && below.All(Inside), "A block on the bed hides the floor beside it.");
        var flat = World() with { Construction = Cover(World().Construction, static y => y == 8) };
        Check(FindBedPlaces(flat).Length > 0, "A room 2 m high has no place beside the bed.");
        var full = World() with { Construction = Cover(World().Construction, static y => y == 2) };
        Check(FindBedPlaces(full).Length == 0, "A covered bed still has a place.");

        // A bed that is refused for good gives way at once, one that waits for terrain after three attempts.
        Check(NextReturn().ToBed && RetryReturn(true, VolumeRelocationStatus.Obstructed) && !NextReturn().ToBed && RetryReturn(false, VolumeRelocationStatus.Obstructed) &&
            RetryReturn(false, VolumeRelocationStatus.Obstructed) && !RetryReturn(false, VolumeRelocationStatus.Obstructed), "A blocked bed keeps the player from the start.");
        _bedAttempts = _returnAttempts = 0;
        Check(RetryReturn(true, VolumeRelocationStatus.Unavailable) && NextReturn().ToBed && RetryReturn(true, VolumeRelocationStatus.Unavailable) && NextReturn().ToBed &&
            RetryReturn(true, VolumeRelocationStatus.Unavailable) && !NextReturn().ToBed && _returnAttempts == 0, "A bed without terrain is not tried three times.");
        return "PASS: the last bed placed or used counts; the player wakes inside the closed house and not beyond its walls; a dismantled, covered or flooded bed leads to the start.";

        CaveInventory World() => ReadInventory()!;

        bool Inside(PlanetVector place)
        {
            var local = site.Frame.ToLocal(place);
            return local.X is > -1.75 and < 1.75 && local.Z is > -1 and < 1 && local.Y is > -.01 and < 1;
        }

        CaveInventory Build(short x, short z)
        {
            var blocks = walls.Select((at, index) => new ConstructionBlock((uint)index + 1_000, 999, (short)at.x, (short)at.y, (short)at.z, ConstructionBlockType.StoneCube, 0)).ToList();
            blocks.Add(new((uint)blocks.Count + 1_000, 999, x, 0, z, ConstructionBlockType.Bed, 0));
            return World() with
            {
                Construction = new(World().Construction.Revision + 1, blocks[^1].Id + 1, [site with { Id = 999 }], [.. blocks]),
                Life = World().Life with { Bed = blocks[^1].Id }
            };
        }

        // Fills one level of the room over the bed, or the whole level directly on the bed and 2 m above the floor.
        ConstructionState Cover(ConstructionState construction, Func<int, bool> level)
        {
            Check(bed.TryGetGridBounds(out var bounds), "The bed has no size.");
            var next = construction.NextId;
            var cells = from y in Enumerable.Range(2, 7) where level(y) from cx in Enumerable.Range(-7, 14) from cz in Enumerable.Range(-4, 8)
                where y is 2 or 8 || cx >= bounds.MinX && cx < bounds.MaxX && cz >= bounds.MinZ && cz < bounds.MaxZ select (cx, y, cz);
            return construction with { Blocks = construction.Blocks.AddRange(cells.Select(at =>
                new ConstructionBlock(next++, 999, (short)at.cx, (short)at.y, (short)at.cz, ConstructionBlockType.StoneCube, 0))), NextId = next };
        }

        async Task<uint> PlaceAsync(short z)
        {
            _notices.Clear();
            await CommitConstructionAsync(terrain, new(_buildSession, ++sequence, World(), _published,
                new(World().Construction.Anchors is [var known, ..] ? known : anchor, 4, 0, z, ConstructionBlockType.Bed, 0), 0, false), token).ConfigureAwait(false);
            Check(CurrentNotice == "Bed placed. You return here when you die.", $"The bed was not built: {CurrentNotice}");
            return World().Construction.Blocks[^1].Id;
        }

        async Task<string?> DismantleAsync(uint id)
        {
            _notices.Clear();
            await CommitConstructionAsync(terrain, new(_buildSession, ++sequence, World(), _published, null, id, true), token).ConfigureAwait(false);
            return CurrentNotice;
        }

        async Task<string?> UseAsync()
        {
            _notices.Clear();
            Check(await HandlePowerAsync(terrain, player, new InputSnapshot(++sequence, [new(InputEventKind.Pressed, InputDevice.Keyboard, InputControl.U, sequence, 0, default, 0)],
                [InputControl.U], null, false), token).ConfigureAwait(false), "U was not taken.");
            return CurrentNotice;
        }

        void AimAt(uint id)
        {
            for (_pitch = -0.8f; _pitch < 0.8f; _pitch += 0.05f)
                for (_yaw = -MathF.PI; _yaw < MathF.PI; _yaw += 0.05f)
                    if (AimBed(terrain, player, World()) == id)
                        return;
            throw new InvalidOperationException("The player cannot see the bed.");
        }
    }
}
