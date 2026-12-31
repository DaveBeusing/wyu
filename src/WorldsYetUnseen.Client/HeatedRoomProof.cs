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
        for (var side = 0; side < 3 && exploration._room.Current.Status == RoomStatus.Closed; side++)
        {
            await exploration.DigForProofAsync(terrain, Add(player.Position, Add(Scale(anchor.Frame.XAxis, -1.5 - side), Scale(anchor.Frame.YAxis, .5 + side))), token).ConfigureAwait(false);
            await StepAsync(120).ConfigureAwait(false);
        }
        Check(exploration._room.Current.Status == RoomStatus.Open, $"A tunnel below the wall leaves the room {exploration._room.Current}.");

        // The cost of the whole search and of a step that has nothing to search.
        var terrainLease = terrain.TryRead()!;
        var probe = new RoomProbe(terrainLease, exploration.Descriptor);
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
