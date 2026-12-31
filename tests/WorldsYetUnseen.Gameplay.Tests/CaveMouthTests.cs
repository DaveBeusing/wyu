using Groundwork.Core;
using Groundwork.Voxels;
using WorldsYetUnseen.Client;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Gameplay.Tests;

/// <summary>A ridge of the connected relief can lie over the end of the ramp. The walks use published collision.</summary>
internal static class CaveMouthTests
{
    private static readonly Guid World = new("5d0f6d0a-0c7c-4a53-9a0e-5a1f6f7a4c11");
    private const double InsideDepth = 4;

    internal static void ClosedMouthsAreFoundAndOpenedByOneHole()
    {
        // The last seed of each list has the lowest closed and the highest open mouth of a survey of 1,000 seeds.
        foreach (var seed in new ulong[] { 3, 13, 20, 3090088489200680123 })
        {
            var planet = new CavePlanet(World, seed, coal: true);
            Check(!planet.HasOpenMouth, $"Seed {seed}: the closed mouth counts as open.");
            Check(WalkIn(planet, planet.Field).Depth < 1, $"Seed {seed}: the closed mouth can be entered.");
            var opened = new Hole(planet.Field, CavePlanet.MouthRoof);
            Check(CavePlanet.IsMouthOpen(vertex => opened.SampleDensity(vertex)) == true, $"Seed {seed}: the hole does not open the mouth.");
            var (depth, impact) = WalkIn(planet, opened);
            Check(depth > InsideDepth, $"Seed {seed}: the hole does not lead into the cave ({depth:F1} m).");
            Console.WriteLine(FormattableString.Invariant($"Cave mouth seed {seed}: {depth:F1} m deep through one hole, impact {impact:F1} m/s"));
            Check(SurvivalOperations.FallDamage(impact) <= SurvivalState.FullHealth / 10, $"Seed {seed}: the way through the hole hurts at {impact:F1} m/s.");
        }
        foreach (var seed in new ulong[] { 42, 12, 4838815211288948259 })
        {
            var planet = new CavePlanet(World, seed, coal: true);
            var (depth, impact) = WalkIn(planet, planet.Field);
            Console.WriteLine(FormattableString.Invariant($"Cave mouth seed {seed}: {depth:F1} m deep through the open mouth, impact {impact:F1} m/s"));
            Check(planet.HasOpenMouth && depth > InsideDepth, $"Seed {seed}: the open mouth is not found.");
        }
        Check(CavePlanet.IsMouthOpen(static _ => null) is null, "Missing terrain counts as a closed mouth.");

        // A saved game can continue far from a mouth that the player has opened.
        var saved = new CavePlanet(World, 3, coal: true);
        var far = new PlanetVector(CavePlanet.Radius, 175, 35);
        ConnectedPlanetTests.PublishAsync(new Hole(saved.Field, CavePlanet.MouthRoof), CaveTerrain.Select(saved.Descriptor, far, CavePlanet.Heading), terrain =>
        {
            using var lease = terrain.TryRead() ?? throw new InvalidOperationException("Missing cave collision");
            var text = CavePlanet.DescribeMouth(CaveTerrain.IsMouthOpen(lease, saved.Descriptor), far, "E", "W");
            Check(text == "Cave mouth 123.0 m", $"Far from the mouth the display says: {text}");
        }).GetAwaiter().GetResult();
        Check(CavePlanet.DescribeMouth(false, far, "E", "W").Contains("closed by thin rock\nE dig", StringComparison.Ordinal) &&
            CavePlanet.DescribeMouth(true, far, "E", "W").EndsWith("Follow the ramp ahead | W to walk", StringComparison.Ordinal),
            "The display does not tell an open mouth from a closed one.");
    }

    internal static void DrawnSeedsHaveAWayIn()
    {
        ulong[] offered = [3, 13, 20, 29, 42];
        var next = 0;
        Check(CavePlanet.DrawSeed(() => offered[next++]) == 29, "A seed with a closed mouth was drawn.");
        next = 0;
        Check(CavePlanet.DrawSeed(() => { next++; return 3; }) == 3 && next == 64, "The search for a seed has no end.");
        var random = new Random(430);
        for (var world = 0; world < 6; world++)
        {
            var planet = new CavePlanet(World, CavePlanet.DrawSeed(() => (ulong)random.NextInt64()), coal: true);
            var depth = WalkIn(planet, planet.Field).Depth;
            Check(depth > InsideDepth, $"Seed {planet.Descriptor.Seed}: no way into the cave ({depth:F1} m).");
        }
    }

    /// <summary>Walks from the start toward the ramp like a player who looks for the way, until the first landing inside.</summary>
    private static (double Depth, double Impact) WalkIn(CavePlanet planet, IPlanetBrickSource field)
    {
        var (deepest, hardest) = (double.NegativeInfinity, 0d);
        foreach (var probe in CaveTerrain.Probes())
        {
            ConnectedPlanetTests.PublishAsync(field, CaveTerrain.Select(planet.Descriptor, probe, CavePlanet.Heading), terrain =>
            {
                PlanetWalkState? found;
                using (var lease = terrain.TryRead() ?? throw new InvalidOperationException("Missing cave collision"))
                {
                    found = CaveTerrain.TryConfirm(lease, probe);
                    // The display reads the same answer from the terrain around the player.
                    Check(CaveTerrain.IsMouthOpen(lease, planet.Descriptor) == CavePlanet.IsMouthOpen(vertex => field.SampleDensity(vertex)),
                        $"Seed {planet.Descriptor.Seed}: the published mouth differs from its terrain.");
                }
                if (found is not { } start)
                    return;
                foreach (var side in new[] { 0, -2, 2, -4, 4 })
                    if (!(deepest > InsideDepth))
                        Walk(terrain, start, side);
            }).GetAwaiter().GetResult();
            if (double.IsFinite(deepest))
                return (deepest, hardest);
        }
        throw new InvalidOperationException($"Seed {planet.Descriptor.Seed}: no start at the mouth.");

        void Walk(VolumeStreamingCoordinator terrain, PlanetWalkState state, double side)
        {
            PlanetVector[] route = [new(4148, 56, 32 + side), new(4144, 50, 32 + side / 2), new(4136, 40, 32)];
            var target = 0;
            for (var tick = 0; tick < 900 && target < route.Length; tick++)
            {
                var way = Subtract(route[target], state.Position) with { X = 0 };
                if (Length(way) < 0.7)
                {
                    target++;
                    continue;
                }
                var up = Unit(state.Position);
                var heading = Unit(Subtract(way, Scale(up, Dot(way, up))));
                if (CaveTerrain.TryPlanMovement(terrain, state with { Heading = heading }, 1, 0, out _) is not { } draft)
                    return;
                var before = -Dot(state.Velocity, up);
                state = draft.Result.State;
                deepest = Math.Max(deepest, planet.Depth(state.Position));
                hardest = Math.Max(hardest, before + Dot(state.Velocity, Unit(state.Position)));
                if (deepest > InsideDepth && hardest > 1)
                    return;
            }
        }
    }

    /// <summary>Small holes of the multitool, one below the other, down through the roof.</summary>
    private sealed class Hole(PlanetGeologyField natural, PlanetVector place) : IPlanetBrickSource
    {
        public PlanetDescriptor Descriptor => natural.Descriptor;
        public ushort SampleMaterial(LatticeCoordinate cell) => natural.SampleMaterial(cell);

        public long SampleDensity(LatticeCoordinate vertex)
        {
            var density = natural.SampleDensity(vertex);
            return Math.Abs(vertex.Y - place.Y) <= TerrainDigging.HalfWidth && Math.Abs(vertex.Z - place.Z) <= TerrainDigging.HalfWidth &&
                vertex.X > place.X - 1 ? Math.Max(density, PlanetDensityField.UnitsPerCell) : density;
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
