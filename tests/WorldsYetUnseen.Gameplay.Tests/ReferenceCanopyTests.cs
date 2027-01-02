using System.Numerics;
using Groundwork.Voxels;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Gameplay.Tests;

/// <summary>Forests without single trees. The client compares them with the tree models in --forest-canopy-proof.</summary>
internal static class ReferenceCanopyTests
{
    private const double Radius = 8192;

    internal static void CanopiesHaveTheMeanOfTheirTrees()
    {
        var groves = new ReferenceGroves(42, Radius);
        var random = new Random(5);
        foreach (var zone in new[] { ClimateZone.Taiga, ClimateZone.Meadow, ClimateZone.TemperateForest, ClimateZone.Savanna, ClimateZone.TropicalForest })
        {
            var weights = new ClimateWeights();
            weights[(int)zone] = 255;
            var trees = ReferencePlants.TreeShare(weights);
            const int places = 40_000;
            double cover = 0, rise = 0, mean = 0, lifted = 0, free = 0, size = 0, expected = 0;
            for (var index = 0; index < places; index++)
            {
                var up = Unit(new(random.NextDouble() - .5, random.NextDouble() - .5, random.NextDouble() - .5));
                var place = Scale(up, Radius + 20);
                var at = ReferenceCanopy.At(weights, trees, groves, place, 20, 1);
                var region = ReferenceCanopy.Mean(weights, trees, place, 20, 1);
                Check(at.Cover is >= 0 and < 1 && at.Rise is >= 0 and < 6, $"{zone} has a canopy of {at}.");
                (cover, rise, mean, lifted) = (cover + at.Cover / places, rise + at.Rise / places, mean + region.Cover / places, lifted + region.Rise / places);
                free += at.Cover < .15 ? 1d / places : 0;
                // The sizes of the trees decide how much they hide.
                var density = groves.Density(place, trees);
                size += Math.Pow(groves.TreeSize(up, trees, (ulong)random.NextInt64(), treePlace: true), 2);
                expected += ReferenceGroves.TreeChance(trees, density, treePlace: true) * ReferenceGroves.MeanSize(density, 2);
            }
            var state = FormattableString.Invariant($"{zone}: cover {cover:F3} and {mean:F3}, rise {rise:F2} and {lifted:F2} m, {free:P0} free, size {size / places:F3} and {expected / places:F3}");
            Console.WriteLine("  " + state);
            Check(Math.Abs(mean - cover) < .04 * cover && Math.Abs(lifted - rise) < .04 * rise, $"Wide ground has another forest than its places. {state}");
            Check(Math.Abs(size - expected) < .04 * expected, $"Trees have other sizes than the canopy expects. {state}");
            Check(free > .02, $"A forest has no clearing. {state}");
        }
    }

    internal static void CanopiesLeaveWaterWallsAndTreelessLandFree()
    {
        var planet = new ReferencePlanet(Guid.NewGuid(), 42, ReferenceWorld.SummitSea);
        var (climate, biomes) = (planet.Climate!, new ReferenceBiomes(planet));
        var groves = new ReferenceGroves(42, planet.Descriptor.RadiusMeters);
        var random = new Random(9);
        var worst = 0f;
        var (risen, rise) = (0d, 0d);
        int wooded = 0, walls = 0, bare = 0;
        for (var index = 0; index < 20_000; index++)
        {
            var up = Unit(new(random.NextDouble() - .5, random.NextDouble() - .5, random.NextDouble() - .5));
            var radius = planet.Descriptor.RadiusMeters;
            var place = Scale(up, radius + 20);
            var normal = new Vector3((float)up.X, (float)up.Y, (float)up.Z);
            var weights = climate.Evaluate(place).Weights;
            var trees = ReferencePlants.TreeShare(weights);
            foreach (var (height, level) in new[] { (-3d, 1d), (1, 1), (20, .7), (20, 0) })
                Check(ReferenceCanopy.At(weights, trees, groves, place, height, level) == default &&
                    ReferenceCanopy.Mean(weights, trees, place, height, level) == default, $"A forest stands at {height} m on a slope of {level}.");
            var canopy = ReferenceCanopy.At(weights, trees, groves, place, 20 - climate.WaterLevel(place), 1);
            Check(canopy == ReferenceCanopy.At(weights, trees, new(42, radius), place, 20 - climate.WaterLevel(place), 1), "The same place has another forest.");
            var (ground, shown) = (biomes.Color(place, normal, 1), biomes.WoodedColor(place, normal, 1));
            if (canopy.Cover == 0)
            {
                bare++;
                // The share of trees is smooth, so its last traces reach a little over the edge.
                Check(Math.Abs((int)(ground & 255) - (int)(shown & 255)) <= 1 && Math.Abs((int)(ground >> 8 & 255) - (int)(shown >> 8 & 255)) <= 1,
                    "Land without trees changes its color.");
            }
            else if (canopy.Cover > .3)
            {
                wooded++;
                // Crowns hide their share of the ground, also of snow and of the brown floor of a forest. The color reads
                // the share of trees between the steps of the climate, so a few steps are left.
                var mixed = Vector3.Lerp(Bytes(ground), 255 * canopy.Color, (float)canopy.Cover);
                worst = Math.Max(worst, Vector3.Distance(Bytes(shown), mixed));
            }
            // Around the player single trees stand, far behind them only the canopy.
            var (close, low) = biomes.DistantSurface(place, normal, 1, ReferenceCanopy.FullTreesMeters, 8);
            var (far, high) = biomes.DistantSurface(place, normal, 1, 5000, 8);
            Check(close == biomes.Surface(place, normal, 1) && low == 0, "Ground under single trees shows their crowns.");
            Check((far | 0xff000000) == shown, "Distant ground differs from the canopy.");
            risen += high;
            rise += canopy.Rise;
            Check(biomes.DistantSurface(place, normal, 1, ReferenceCanopy.TreeRangeMeters, 8).Rise == 0, "The ground buries its last trees.");
            // A wall shows its rock.
            var wall = Vector3.Normalize(Vector3.Cross(normal, MathF.Abs(normal.X) < .7f ? Vector3.UnitX : Vector3.UnitY) + .5f * normal);
            walls += biomes.Color(place, wall, 1) == biomes.WoodedColor(place, wall, 1) ? 1 : 0;
        }
        Console.WriteLine($"  {wooded} wooded places, {bare} without trees, {worst:F2} steps from the mean of crowns and ground");
        Check(wooded > 500 && worst < 4 && bare > 1000 && walls == 20_000, $"{wooded} wooded, {worst:F2} steps, {bare} bare, {walls} walls.");
        Check(rise > 1000 && Math.Abs(risen / rise - 1) < .02, $"Distant ground rises by {risen / rise:F3} of its crowns.");
        var flat = new ReferencePlanet(Guid.NewGuid(), 42);
        var plain = new ReferenceBiomes(flat);
        for (var index = 0; index < 1000; index++)
        {
            var place = Scale(Unit(new(random.NextDouble() - .5, random.NextDouble() - .5, random.NextDouble() - .5)), flat.Descriptor.RadiusMeters + 5);
            Check(plain.WoodedColor(place, Vector3.UnitY, 1) == plain.Color(place, Vector3.UnitY, 1), "A world without a climate changes its color.");
        }
    }

    private static Vector3 Bytes(uint color) => new(color & 255, color >> 8 & 255, color >> 16 & 255);

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
