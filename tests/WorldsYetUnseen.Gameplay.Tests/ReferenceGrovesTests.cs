using Groundwork.Voxels;
using WorldsYetUnseen.Client;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Gameplay.Tests;

/// <summary>Trees of different ages stand in groups with clearings between them.</summary>
internal static class ReferenceGrovesTests
{
    private const double Radius = 4096;

    internal static void TreesFormGroupsAndClearings()
    {
        foreach (var seed in new ulong[] { 0, 42, 20261110, ulong.MaxValue })
        {
            var groves = new ReferenceGroves(seed, Radius);
            var random = new Random(7);
            // Squares of 24 m on every side of the planet, each with the 72 places of nine cells.
            const int squares = 4000, places = 72, treePlaces = 18;
            int standing = 0, young = 0, bare = 0, full = 0;
            for (var square = 0; square < squares; square++)
            {
                var middle = Unit(new(random.NextDouble() - 0.5, random.NextDouble() - 0.5, random.NextDouble() - 0.5));
                var trees = 0;
                for (var place = 0; place < places; place++)
                {
                    var up = Unit(Add(middle, Scale(new(random.NextDouble() - 0.5, random.NextDouble() - 0.5, random.NextDouble() - 0.5), 24 / Radius)));
                    var hash = (ulong)random.NextInt64();
                    var size = groves.TreeSize(up, hash, place < treePlaces);
                    Check(size is 0 or >= 0.35f and < 0.76f or >= 1 and <= 1.5f, $"A tree has the size {size}.");
                    Check(size == new ReferenceGroves(seed, Radius).TreeSize(up, hash, place < treePlaces), "The same place gave another tree.");
                    if (size > 0) trees++;
                    if (size is > 0 and < 1) young++;
                }
                standing += trees;
                if (trees <= 4) bare++;
                if (trees >= 30) full++;
            }
            var mean = standing / (double)squares;
            Check(mean is > 15 and < 32, $"Seed {seed} has {mean:F1} trees in a square.");
            Check(young > standing / 5 && young < standing / 2, $"Seed {seed} has {young} young trees of {standing}.");
            // Without groups almost no square would be bare or full.
            Check(bare > squares / 10 && full > squares / 10, $"Seed {seed} has {bare} clearings and {full} dense squares of {squares}.");
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
