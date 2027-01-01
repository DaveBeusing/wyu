using System.Diagnostics;
using Groundwork.Core;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;
using static WorldsYetUnseen.Client.LocalEditReusePreviewProof;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    private const uint ProofGenerator = 2, ProofHeater = 3;

    /// <summary>A house without a floor in a cold sea, with its heater above and then below the water.</summary>
    internal static async Task<string> VerifyHeatedWaterAsync(WorldSafetyPorts world, CancellationToken token)
    {
        var planet = new ReferencePlanet(new Guid("87ac32eb-b206-4aa9-8a58-c066e950e678"), 42, ReferenceWorld.SummitSea);
        using var exploration = new VolumeExploration(world, planet, null!, null, null, null, null);
        using var terrain = exploration.CreateTerrain(restore: false);
        var up = FindColdSea(planet);
        var sea = Scale(up, planet.Descriptor.RadiusMeters);
        _ = await exploration.PublishScanTerrainAsync(terrain, sea, token).ConfigureAwait(false);
        exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
        exploration._environmentTick = FindNight(sea);
        var player = new PlanetWalkState(Add(sea, Scale(up, -1)), LevelHeading(East, up), default);
        Check(ConstructionAnchor.TryCreate(sea, out var anchor), "The fixture has no grid.");

        var closed = House(heaterY: 4);
        Check(closed.IsValid() && House(heaterY: -5).IsValid(), "The house in the sea is invalid.");
        await ChangeAsync(closed).ConfigureAwait(false);
        await StepAsync(180).ConfigureAwait(false);
        var outside = exploration.ReadAirTemperature(terrain, player.Position);
        Check(exploration.WaterDepth(player.Position) > 1 && outside < 15, $"The swimmer is {exploration.WaterDepth(player.Position):F1} m deep in air of {outside:F1} °C.");
        Check(exploration._room!.Current is { Status: RoomStatus.Closed, Heaters: [ProofHeater] } room && room.CubicMeters is > 14 and < 24,
            $"The water does not close the house: {exploration._room.Current}.");
        Check(Math.Abs(exploration._airTemperature!.Value - RoomHeat.Comfort) < .1, $"The air above the water has {exploration._airTemperature:F1} °C.");

        // The warm air does not help a swimmer in cold water.
        var before = World().Life.State.Warmth;
        await StepAsync(60).ConfigureAwait(false);
        Check(World().Life.State.Warmth < before, "The room warms a swimmer in cold water.");

        // An opening below the water keeps the air, one above it does not.
        await ChangeAsync(Without(closed, -6)).ConfigureAwait(false);
        await StepAsync(120).ConfigureAwait(false);
        Check(exploration._room.Current.Status == RoomStatus.Closed, "An opening below the water opens the room.");
        await ChangeAsync(Without(closed, 6)).ConfigureAwait(false);
        await StepAsync(120).ConfigureAwait(false);
        Check(exploration._room.Current.Status == RoomStatus.Open, "An opening above the water does not open the room.");

        await ChangeAsync(House(heaterY: -5)).ConfigureAwait(false);
        await StepAsync(120).ConfigureAwait(false);
        Check(exploration._airTemperature == exploration.ReadAirTemperature(terrain, player.Position), "A heater under water warms the air.");
        Check(exploration.DescribeRoom(ProofHeater) == "The heater stands in water and warms nothing.", $"A heater under water shows: {exploration.DescribeRoom(ProofHeater)}");
        terrain.Stop();
        return FormattableString.Invariant($"PASS: Summit Sea: the water closes a heated house from {outside:F1} to 20 °C, also above an opening below the surface; the swimmer still cools, and a heater under water warms nothing.");

        CaveInventory World() => exploration.ReadInventory()!;

        async Task StepAsync(int steps)
        {
            for (var step = 0; step < steps; step++)
                player = await exploration.StepForProofAsync(terrain, player, null, token).ConfigureAwait(false);
        }

        // Without a cable and without a supply step the heat stays full.
        async Task ChangeAsync(ConstructionState construction) => Check(await exploration.CommitStateAsync(terrain, World(), World() with
        {
            Construction = construction,
            Power = new(1, [new(ProofHeater, PowerDeviceKind.Heater, PowerRules.HeaterCapacity)], [])
        }, token).ConfigureAwait(false), "The house was not changed.");

        static ConstructionState Without(ConstructionState house, int height) => house with
        {
            Revision = 2,
            Blocks = house.Blocks.Remove(house.Blocks.First(block => block is { X: -7, Z: 0 } && block.Y == height))
        };

        ConstructionState House(int heaterY)
        {
            var cubes = new List<ConstructionBlock> { new(ProofHeater, 1, 4, (short)heaterY, 4, ConstructionBlockType.Heater, 0) };
            foreach (var (x, z, y) in from x in Enumerable.Range(-7, 14) from z in Enumerable.Range(-7, 14) from y in Enumerable.Range(-8, 19)
                where x is -7 or 6 || z is -7 or 6 || y is 10 select (x, z, y))
                cubes.Add(new((uint)cubes.Count + 3, 1, (short)x, (short)y, (short)z, ConstructionBlockType.StoneCube, 0));
            return new(1, (uint)cubes.Count + 3, [anchor with { Id = 1 }], [.. cubes]);
        }
    }

    /// <summary>Two dug chambers with a narrow passage between them. A search in the first one must reach the second, wherever
    /// the grid of the blocks lies.</summary>
    /// <param name="pole">Whether the grid stands like the terrain.</param>
    /// <param name="wanted">Of 16 places of the grid.</param>
    internal static async Task<string> VerifyPassageAsync(WorldSafetyPorts world, bool pole, (int X, int Y, int Z) offset, int wanted, CancellationToken token)
    {
        var planet = new ReferencePlanet(new Guid("87ac32eb-b206-4aa9-8a58-c066e950e678"), 42);
        using var exploration = new VolumeExploration(world, planet, null!, null, null, null, null);
        using var terrain = exploration.CreateTerrain(restore: false);
        var up = pole ? new PlanetVector(0, 1, 0) : Unit(FindHighland(planet));
        var level = Scale(up, planet.Descriptor.RadiusMeters);
        var surface = Scale(up, planet.Descriptor.RadiusMeters + ReferenceTemperature.Depth(planet, level));
        var vertex = planet.Descriptor.SampleAt(Subtract(surface, Scale(up, 8))).Vertex;
        var cell = planet.Descriptor.CellSizeMeters;
        var first = new PlanetVector(vertex.X * cell, vertex.Y * cell, vertex.Z * cell);
        var way = new PlanetVector(offset.X * cell, offset.Y * cell, offset.Z * cell);
        var begin = await exploration.PublishScanTerrainAsync(terrain, surface, token).ConfigureAwait(false);
        await DigAsync(vertex).ConfigureAwait(false);
        var alone = Search(default, out _);
        await DigAsync(new(vertex.X + offset.X, vertex.Y + offset.Y, vertex.Z + offset.Z)).ConfigureAwait(false);

        // The widest ball that gets through.
        var (narrow, wide) = (0d, 1.5);
        using (var lease = terrain.TryRead()!)
            for (var step = 0; step < 10; step++)
            {
                var middle = (narrow + wide) / 2;
                if (lease.Sweep(new VolumeCapsule(first, first, middle), way).Status == VolumeQueryStatus.Clear)
                    narrow = middle;
                else
                    wide = middle;
            }
        var (found, slowest) = (0, 0d);
        for (var place = 0; place < 16; place++)
        {
            found += Search(new(place % 4 * .0625, place % 3 * .08, place / 4 * .0625), out var time) > 1.4 * alone ? 1 : 0;
            slowest = place == 0 ? 0 : Math.Max(slowest, time);
        }
        Check(alone is > 6 and < 10 && found >= wanted, $"A passage of {2 * narrow:F1} m is found from {found} of 16 places, pole {pole}.");
        terrain.Stop();
        return FormattableString.Invariant($"PASS: a passage of {2 * narrow:F1} m between two dug chambers is found from {found} of 16 places of the grid, at most {slowest:F2} ms for a step.");

        async Task DigAsync(LatticeCoordinate center)
        {
            (var changed, begin) = await exploration.EditWithoutRendererAsync(terrain, begin, surface, center, VolumeBrushOperation.Remove, token, halfWidth: 1).ConfigureAwait(false);
            Check(changed, "A chamber was refused.");
        }

        // The size of the closed room around the first chamber. The heater stands far above, only for its grid.
        double Search(PlanetVector move, out double slowest)
        {
            Check(ConstructionAnchor.TryCreate(Add(first, move), out var anchor), "The chamber has no grid.");
            var construction = new ConstructionState(1, ProofHeater + 1, [anchor with { Id = 1 }], [new(ProofHeater, 1, 0, 60, 0, ConstructionBlockType.Heater, 0)]);
            Check(construction.IsValid(), "The heater is invalid.");
            using var lease = terrain.TryRead()!;
            var probe = new RoomProbe(lease, exploration.Descriptor, exploration.WaterDepth);
            var search = new RoomSearch();
            slowest = 0;
            for (var call = 0; call < 100 && !search.IsFinished; call++)
            {
                var start = Stopwatch.GetTimestamp();
                search.Update(Subtract(first, Scale(up, .9)), construction, 1, RoomCellsPerTick, ref probe);
                slowest = Math.Max(slowest, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            }
            Check(search.Current.Status == RoomStatus.Closed, $"The chambers are {search.Current}.");
            return search.Current.CubicMeters;
        }
    }

    /// <summary>Heats a house on real ground through its supply, opens the wall, closes it and digs below it.</summary>
    internal static async Task<string> VerifyHeatedRoomAsync(WorldSafetyPorts world, CancellationToken token)
    {
        var planet = new ReferencePlanet(new Guid("87ac32eb-b206-4aa9-8a58-c066e950e678"), 42);
        var foot = FindHighland(planet);
        using var exploration = new VolumeExploration(world, planet, null!, null, null, null, null);
        using var terrain = exploration.CreateTerrain(restore: false);
        var player = new PlanetWalkState(Scale(Unit(foot), Length(foot) + 1), LevelHeading(East, Unit(foot)), default);
        exploration._environmentTick = FindNight(foot);
        await exploration.PublishScanTerrainAsync(terrain, player.Position, token).ConfigureAwait(false);
        exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
        await StepAsync(90).ConfigureAwait(false);
        Check(exploration._room is null, "A world without a heater looks for rooms.");
        Check(ConstructionAnchor.TryCreate(player.Position, out var anchor), "The fixture has no grid.");

        // Walls of 3 x 2.5 x 3 m without a floor, whose lowest blocks stand in the ground.
        var closed = House();
        Check(closed.IsValid(), "The house is invalid.");
        var supply = new PowerState(1, [new(ProofGenerator, PowerDeviceKind.FuelGenerator, 0, 40), new(ProofHeater, PowerDeviceKind.Heater)], [new(ProofGenerator, ProofHeater)]);
        await ChangeAsync(closed, supply).ConfigureAwait(false);
        await StepAsync(60).ConfigureAwait(false);
        var outside = exploration.ReadAirTemperature(terrain, player.Position);
        Check(outside < 0 && Math.Abs(exploration._airTemperature!.Value - outside) < .5, $"A cold heater changes the air from {outside:F1} to {exploration._airTemperature:F1} °C.");
        Check(exploration._room!.Current is { Status: RoomStatus.Closed, Heaters: [ProofHeater] }, $"The house is {exploration._room.Current}.");
        var volume = exploration._room.Current.CubicMeters;
        Check(volume is > 14 and < 23, $"The house holds {volume:F1} m³.");

        // An hour of the supply, then four hours without coal.
        await RunAsync(PowerRules.StepsPerHour).ConfigureAwait(false);
        await StepAsync(60).ConfigureAwait(false);
        Check(Math.Abs(exploration._airTemperature!.Value - RoomHeat.Comfort) < .1, $"The warm house has {exploration._airTemperature:F1} °C.");
        var text = DescribePowerDevice(World().Power, World().Power.Devices[1], KeyBindings.Standard, exploration.DescribeRoom(ProofHeater));
        Check(text.StartsWith(FormattableString.Invariant($"Heater\nUses 1.0 of 1.0 kW\nHeat 100 %\nAir here 20 °C\nClosed room, {volume:0} m³\n"), StringComparison.Ordinal) &&
            text.EndsWith("U switch off", StringComparison.Ordinal), $"The heater shows: {text}");

        // One block out of the wall behind the player: only the heater itself warms.
        var hole = closed.Blocks.First(static block => block is { X: -7, Y: 6, Z: 0 });
        await ChangeAsync(closed with { Revision = 2, Blocks = closed.Blocks.Remove(hole) }).ConfigureAwait(false);
        await StepAsync(120).ConfigureAwait(false);
        var beside = exploration._airTemperature!.Value;
        Check(exploration._room.Current.Status == RoomStatus.Open && beside < RoomHeat.Comfort - .5 && beside > outside,
            $"The open house has {beside:F1} °C, outside {outside:F1} °C.");
        Check(exploration.DescribeRoom(ProofHeater).Contains("The room is open, larger than 100 m³", StringComparison.Ordinal), "An open room gives no reason.");
        await ChangeAsync(closed).ConfigureAwait(false);
        await StepAsync(120).ConfigureAwait(false);
        Check(Math.Abs(exploration._airTemperature!.Value - RoomHeat.Comfort) < .1, "The closed house is not warm again.");

        // A pit in the room belongs to it. Terrain that is dug away below the wall opens it.
        await exploration.DigForProofAsync(terrain, player.Position, token).ConfigureAwait(false);
        await StepAsync(120).ConfigureAwait(false);
        Check(exploration._room.Current is { Status: RoomStatus.Closed } pit && pit.CubicMeters > volume + 3, $"The house with a pit is {exploration._room.Current}.");
        var deeper = exploration._room.Current.CubicMeters;
        // A player cannot close a gap at dug rock where no block fits, so it does not count as air.
        var (refused, gaps) = (0, 0);
        using (var lease = terrain.TryRead()!)
        {
            var rock = new RoomProbe(lease, exploration.Descriptor, exploration.WaterDepth);
            foreach (var (x, y, z) in from x in Enumerable.Range(-7, 14) from y in Enumerable.Range(-10, 9) from z in Enumerable.Range(-7, 14) select ((short)x, (short)y, (short)z))
            {
                var box = new ConstructionTarget(anchor, x, y, z, ConstructionBlockType.StoneCube, 0).Box;
                if (ConstructionCollision.ProbeTerrain(lease, box) == VolumeQueryStatus.Clear)
                    continue;
                refused++;
                gaps += rock.Probe(box.Center) == RoomGround.Air ? 1 : 0;
            }
        }
        Check(refused > 1_000 && gaps * 100 < refused, $"{gaps} of {refused} cells where no block fits count as air.");
        for (var side = 0; side < 3 && exploration._room.Current.Status == RoomStatus.Closed; side++)
        {
            await exploration.DigForProofAsync(terrain, Add(player.Position, Add(Scale(anchor.Frame.XAxis, -1.5 - side), Scale(anchor.Frame.YAxis, .5 + side))), token).ConfigureAwait(false);
            await StepAsync(120).ConfigureAwait(false);
        }
        Check(exploration._room.Current.Status == RoomStatus.Open, $"A tunnel below the wall leaves the room {exploration._room.Current}.");

        // The cost of the whole search and of a step that has nothing to search.
        var terrainLease = terrain.TryRead()!;
        var probe = new RoomProbe(terrainLease, exploration.Descriptor, exploration.WaterDepth);
        var search = new RoomSearch();
        var (slowest, calls) = (0d, 0);
        for (var round = 0; round < 40; round++)
            do
            {
                var start = Stopwatch.GetTimestamp();
                search.Update(player.Position, closed, (ulong)round, RoomCellsPerTick, ref probe);
                if (round > 20)
                    slowest = Math.Max(slowest, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
                calls++;
            }
            while (!search.IsFinished);
        terrainLease.Dispose();
        terrain.Stop();
        return FormattableString.Invariant($"PASS: a heater brings a closed house of {volume:F0} m³ from {outside:F1} to 20 °C; with a hole it is {beside:F1} °C beside the heater; ") +
            FormattableString.Invariant($"a pit makes the room {deeper:F0} m³ and a tunnel opens it; a search takes {calls / 40} steps, at most {slowest:F2} ms each.");

        CaveInventory World() => exploration.ReadInventory()!;

        async Task StepAsync(int steps)
        {
            for (var step = 0; step < steps; step++)
                player = await exploration.StepForProofAsync(terrain, player, null, token).ConfigureAwait(false);
        }

        async Task RunAsync(int steps)
        {
            exploration._powerSteps += steps;
            await exploration.AdvancePowerAsync(terrain, token).ConfigureAwait(false);
        }

        async Task ChangeAsync(ConstructionState construction, PowerState? power = null) =>
            Check(await exploration.CommitStateAsync(terrain, World(), World() with { Construction = construction, Power = power ?? World().Power }, token).ConfigureAwait(false),
                "The house was not changed.");

        ConstructionState House()
        {
            var cubes = new List<ConstructionBlock> { new(ProofGenerator, 1, 12, 4, 0, ConstructionBlockType.FuelGenerator, 0),
                new(ProofHeater, 1, 4, 1, 4, ConstructionBlockType.Heater, 0) };
            foreach (var (x, z, y) in from x in Enumerable.Range(-7, 14) from z in Enumerable.Range(-7, 14) from y in Enumerable.Range(-3, 14)
                where x is -7 or 6 || z is -7 or 6 || y is 10 select (x, z, y))
                cubes.Add(new((uint)cubes.Count + 2, 1, (short)x, (short)y, (short)z, ConstructionBlockType.StoneCube, 0));
            return new(1, (uint)cubes.Count + 2, [anchor with { Id = 1 }], [.. cubes]);
        }
    }
}
