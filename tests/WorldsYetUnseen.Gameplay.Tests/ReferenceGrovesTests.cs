using Groundwork.Voxels;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Gameplay.Tests;

/// <summary>Trees of different ages stand in groups with clearings between them.</summary>
internal static class ReferenceGrovesTests
{
    private const double Radius = 4096;

    internal static void TreesFormGroupsAndClearings()
    {
        foreach (var seed in new ulong[] { 0, 42, 20261110, ulong.MaxValue })
        foreach (var (climate, forest) in new[] { (0.95, true), (0.3, false) })
        {
            var groves = new ReferenceGroves(seed, Radius);
            var random = new Random(7);
            // Squares of 24 m on every side of the planet, each with the 72 places of nine cells.
            const int squares = 2000, places = 72, treePlaces = 18;
            int standing = 0, young = 0, bare = 0;
            var squared = 0d;
            for (var square = 0; square < squares; square++)
            {
                var middle = Unit(new(random.NextDouble() - 0.5, random.NextDouble() - 0.5, random.NextDouble() - 0.5));
                var trees = 0;
                for (var place = 0; place < places; place++)
                {
                    var up = Unit(Add(middle, Scale(new(random.NextDouble() - 0.5, random.NextDouble() - 0.5, random.NextDouble() - 0.5), 24 / Radius)));
                    var hash = (ulong)random.NextInt64();
                    var size = groves.TreeSize(up, climate, hash, place < treePlaces);
                    Check(size is 0 or >= 0.35f and < 0.76f or >= 1 and <= 1.5f, $"A tree has the size {size}.");
                    Check(size == new ReferenceGroves(seed, Radius).TreeSize(up, climate, hash, place < treePlaces), "The same place gave another tree.");
                    Check(place < treePlaces || size == 0 || groves.MayFill(up, hash), "A tree stands where none may.");
                    if (size > 0) trees++;
                    if (size is > 0 and < 1) young++;
                }
                standing += trees;
                squared += trees * trees;
                if (trees <= 2) bare++;
            }
            var mean = standing / (double)squares;
            // Independent trees would have a variance below their mean.
            var clumping = (squared / squares - mean * mean) / mean;
            var state = $"Seed {seed}, climate {climate}: {mean:F1} trees in a square, clumping {clumping:F1}, {young} young of {standing}, {bare} bare squares of {squares}.";
            Console.WriteLine(state);
            Check(forest ? mean is > 25 and < 50 : mean is > 3 and < 12, state);
            Check(clumping > 2, state);
            Check(young > standing / 5 && young < standing / 2, state);
            // Forests have some clearings, open land has mostly those.
            Check(forest ? bare > squares / 200 && bare < squares / 10 : bare > squares / 3, state);
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
