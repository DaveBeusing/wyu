using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Gameplay.Tests;

/// <summary>Every seed needs a start, and a world must keep the start that its seed always had.</summary>
internal static class SpawnSearchTests
{
    private static readonly Guid World = new("5d0f6d0a-0c7c-4a53-9a0e-5a1f6f7a4c11");
    private static readonly (int X, int Z)[] FirstPlaces =
        [(16, 16), (48, 16), (16, 48), (-16, 16), (16, -16), (-48, 16), (16, -48), (-16, -16)];
    // Every one of the first eight places is too steep or refused for these seeds.
    private static readonly ulong[] SeedsWithoutFirstStart = [15842, 378108, 15639129];

    internal static void FirstPlacesKeepTheirOrder()
    {
        for (var seed = 0UL; seed < 2000; seed++)
        {
            var planet = new ReferencePlanet(World, seed);
            var expected = FirstPlaces.Select(place => planet.FindStart(place.X, place.Z)).OfType<PlanetVector>().ToArray();
            var candidates = planet.FindSpawnCandidates().ToArray();
            Check(candidates.Take(expected.Length).SequenceEqual(expected), $"Seed {seed} searches its start in another order.");
            Check(candidates.Distinct().Count() == candidates.Length, $"Seed {seed} tries a place twice.");
        }
    }

    internal static void SteepSeedsFindAStart()
    {
        foreach (var seed in SeedsWithoutFirstStart)
        {
            var planet = new ReferencePlanet(World, seed);
            var loads = 0;
            PlanetVector? start = null;
            foreach (var candidate in planet.FindSpawnCandidates())
            {
                loads++;
                ConnectedPlanetTests.PublishAsync(planet.Field, VolumeStreamingSelection.Select(planet.Descriptor, candidate, new(1, 0, 0)),
                    terrain => start = planet.TryConfirmSpawn(terrain, candidate, out var spawn) ? spawn.Foot : null).GetAwaiter().GetResult();
                if (start is not null)
                    break;
            }
            Check(start is not null, $"Seed {seed} has no start.");
            Check(loads > FirstPlaces.Length, $"Seed {seed} starts at place {loads} and no longer covers the wider search.");
            Console.WriteLine(FormattableString.Invariant($"Seed {seed}: start at {start!.Value.X},{start.Value.Z} after {loads} places"));
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
