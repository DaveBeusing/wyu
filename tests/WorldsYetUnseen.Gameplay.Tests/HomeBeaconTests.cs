using System.Diagnostics;
using Groundwork.Voxels;
using WorldsYetUnseen.Client;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Gameplay.Tests;

/// <summary>The home beacon is never saved, so the place from the seed must match the place where the game starts.</summary>
internal static class HomeBeaconTests
{
    private static readonly Guid World = new("5d0f6d0a-0c7c-4a53-9a0e-5a1f6f7a4c11");
    // The first candidate of seed 20261111 is too steep, so the game starts at a later one.
    private static readonly ulong[] Seeds = [1, 42, 478, 95028, 20261111, ulong.MaxValue];
    private const double ToleranceMeters = 8;

    internal static void BeaconShowsTheWayHome()
    {
        var home = new PlanetVector(4000, 0, 0);
        PlanetVector North() => new(0, 0, 1);
        PlanetVector At(double meters) => new(4000, meters, 0);
        Check(HomeBeacon.Describe(home, home, North) is null && HomeBeacon.Describe(At(63.9), home, North) is null,
            "The beacon shows at home.");
        var left = HomeBeacon.Describe(At(312), home, North);
        var right = HomeBeacon.Describe(At(-312), home, North);
        Check(left is "Home beacon 312 m\nBearing -90° left" or "Home beacon 312 m\nBearing +90° right" && right is not null && left != right &&
            right.StartsWith("Home beacon 312 m\nBearing ", StringComparison.Ordinal), $"The beacon text is wrong: {left} / {right}");
        Check(HomeBeacon.Describe(At(500), home, () => new(0, -1, 0)) == "Home beacon 500 m\nBearing 0° ahead", "Home ahead is wrong.");
        Check(HomeBeacon.Describe(home with { X = 3900 }, home, North) == "Home beacon 100 m\nDirectly above.", "Home above a cave is wrong.");
        Check(HomeBeacon.Describe(At(1000), home, North)!.StartsWith("Home beacon 1000 m", StringComparison.Ordinal) &&
            HomeBeacon.Describe(At(1000.1), home, North) == "Home beacon out of range", "The beacon range is wrong.");
    }

    internal static void BeaconMarksTheRealStart()
    {
        var largest = 0d;
        foreach (var seed in Seeds)
        {
            var reference = new ReferencePlanet(World, seed);
            var started = Stopwatch.GetTimestamp();
            var home = HomeBeacon.Find(reference) ?? throw new InvalidOperationException($"No home for seed {seed}.");
            var elapsed = Stopwatch.GetElapsedTime(started);
            PlanetVector? start = null;
            foreach (var candidate in reference.FindSpawnCandidates())
            {
                Publish(reference.Field, VolumeStreamingSelection.Select(reference.Descriptor, candidate, new(1, 0, 0)), terrain =>
                    start = reference.TryConfirmSpawn(terrain, candidate, out var spawn) ? spawn.Foot : null);
                if (start is not null)
                    break;
            }
            Compare("Far Horizon", seed, home, start);
            Console.WriteLine(FormattableString.Invariant($"Far Horizon seed {seed}: home found in {elapsed.TotalMilliseconds:F2} ms"));

            foreach (var connected in new[] { false, true })
            {
                if (!connected && seed != CavePlanet.Seed)
                    continue;
                var cave = new CavePlanet(World, seed, connected);
                PlanetVector? foot = null;
                foreach (var probe in CaveTerrain.Probes())
                {
                    Publish(cave.Field, CaveTerrain.Select(cave.Descriptor, probe, CavePlanet.Heading), terrain =>
                    {
                        using var lease = terrain.TryRead() ?? throw new InvalidOperationException("Missing cave collision");
                        foot = CaveTerrain.TryConfirm(lease, probe)?.Position;
                    });
                    if (foot is not null)
                        break;
                }
                Compare(connected ? CavePlanet.ConnectedName : CavePlanet.Name, seed, HomeBeacon.FindCave(), foot);
            }
        }
        Console.WriteLine(FormattableString.Invariant($"Home beacon: at most {largest:F2} m from the real start."));

        void Compare(string world, ulong seed, PlanetVector home, PlanetVector? start)
        {
            Check(start is not null, $"{world} seed {seed} has no start.");
            var distance = Length(Subtract(start!.Value, home));
            largest = Math.Max(largest, distance);
            Check(distance <= ToleranceMeters, FormattableString.Invariant($"{world} seed {seed}: home is {distance:F1} m from the start."));
        }
    }

    private static void Publish(IPlanetBrickSource field, VolumeStreamingSelection selection, Action<VolumeStreamingCoordinator> read) =>
        ConnectedPlanetTests.PublishAsync(field, selection, read).GetAwaiter().GetResult();

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
