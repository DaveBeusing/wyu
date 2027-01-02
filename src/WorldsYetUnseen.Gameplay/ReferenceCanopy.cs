using System.Numerics;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay;

/// <summary>A forest seen from far away, without single trees.</summary>
/// <param name="Cover">Part of the ground that crowns hide, from 0 to 1, as seen along <see cref="ReferenceCanopy.Sight"/>.</param>
/// <param name="Color">Mean color of these crowns in linear light.</param>
/// <param name="Rise">Mean height of crowns and gaps together over the ground in metres, by which a distant surface would rise.</param>
public readonly record struct ForestCanopy(double Cover, Vector3 Color, double Rise);

/// <summary>The mean of the trees that <see cref="ReferencePlants"/> places, from the same shares and groups. It reads the climate and
/// places nothing, so it can change without moving a tree.</summary>
public static class ReferenceCanopy
{
    /// <summary>Metres along the ground for each metre of height on the way of the sight: 34 degrees below the horizon, which is the
    /// middle of the picture in flight. Trees hide much more ground from there than from above.</summary>
    public const float Sight = 1.5f;

    /// <summary>Single trees all stand up to this distance from the middle of the terrain window. Farther out their share falls with the
    /// square of the distance.</summary>
    public const double FullTreesMeters = 112;

    /// <summary>Trees on grass places only close the groups of a forest. Farther out only those on tree places stand.</summary>
    public const double FilledTreesMeters = 200;

    /// <summary>No single tree stands farther out.</summary>
    public const double TreeRangeMeters = 400;

    /// <summary>A tree of size 1.</summary>
    /// <param name="Area">Ground in square metres that it hides along <see cref="Sight"/>.</param>
    /// <param name="Color">Mean color of what shows from there.</param>
    /// <param name="Top">The same area from above.</param>
    /// <param name="Height">Mean height of its upper side in metres.</param>
    public readonly record struct Crown(double Area, Vector3 Color, double Top, double Height);

    // Measured on the near meshes. --forest-canopy-proof compares them again and fails when a tree model changes.
    private static readonly Crown Spruce = new(7.56, new(.0644f, .0924f, .0349f), 3.63, 2.01);
    private static readonly Crown Broadleaf = new(8.79, new(.0689f, .0916f, .0230f), 5.12, 3.08);
    private static readonly Crown Acacia = new(20.14, new(.0763f, .0844f, .0264f), 19.99, 4.20);
    private static readonly Crown Palm = new(10.62, new(.0471f, .0611f, .0154f), 6.89, 5.44);

    private const double CellArea = 64;
    private const double Order = .15;
    private const int TreePlaces = 2, GrassPlaces = 5;
    // Steps of the means over whole regions, and the places that each of them averages.
    private const int Steps = 64, Samples = 4096;
    private static readonly Lazy<Region> Means = new(CreateMeans);

    /// <summary>The crown of a tree of size 1.</summary>
    public static Crown Describe(ReferencePlant tree) => tree switch
    {
        ReferencePlant.Tree => Spruce,
        ReferencePlant.Broadleaf => Broadleaf,
        ReferencePlant.Acacia => Acacia,
        ReferencePlant.Palm => Palm,
        _ => throw new ArgumentOutOfRangeException(nameof(tree)),
    };

    /// <summary>The canopy around one place, a few metres wide. Clearings stay free.</summary>
    /// <param name="weights">Shares of the zones at this place.</param>
    /// <param name="trees">Share of trees that the climate allows, from 0 to 1.</param>
    /// <param name="height">Metres above the sea or the lake at this place.</param>
    /// <param name="level">1 on level ground, 0 on a wall.</param>
    /// <param name="distance">Metres to the middle of the terrain window in a view that draws the trees around it. The canopy holds only the
    /// trees that are missing there. Without it every tree is missing.</param>
    public static ForestCanopy At(in ClimateWeights weights, double trees, in ReferenceGroves groves, PlanetVector place, double height, double level,
        double distance = double.PositiveInfinity)
    {
        var ground = Ground(height, level);
        if (trees <= 0 || ground <= 0)
            return default;
        var density = groves.Density(place, trees);
        ground *= Spread(place) * Missing(trees, density, distance);
        var crown = Mean(weights, height, groves.BroadleafShare(place, ReferencePlants.BroadleafShare(weights)));
        var area = ground * Load(trees, density, 2);
        return new(Closed(area * crown.Area), crown.Color, Closed(area * crown.Top) * crown.Height * Load(trees, density, 3) / Load(trees, density, 2));
    }

    /// <summary>The mean canopy of a wide piece of ground, with its clearings.</summary>
    /// <inheritdoc cref="At"/>
    public static ForestCanopy Mean(in ClimateWeights weights, double trees, PlanetVector place, double height, double level)
    {
        var ground = Ground(height, level);
        if (trees <= 0 || ground <= 0)
            return default;
        var means = Means.Value;
        var crown = Mean(weights, height, Read(means.Broadleaf, ReferencePlants.BroadleafShare(weights)));
        var spread = Spread(place);
        // Crowns overlap in the groups and leave the clearings free, so the cover of a mean would be too high.
        return new(ground * ReadCover(means, trees, spread * crown.Area), crown.Color,
            ground * ReadCover(means, trees, spread * crown.Top) * crown.Height * Read(means.Size, trees));
    }

    /// <summary>Mean of <see cref="ReferenceGroves.Density"/> over a wide piece of ground.</summary>
    internal static double MeanDensity(double trees) => Read(Means.Value.Density, trees);

    // The cells of the plants lie on the sides of a cube, so those near its edges cover more ground.
    private static double Spread(PlanetVector place) => Math.Max(Math.Abs(place.X), Math.Max(Math.Abs(place.Y), Math.Abs(place.Z))) /
        Math.Sqrt(place.X * place.X + place.Y * place.Y + place.Z * place.Z);

    // No tree stands on a wall or where waves reach. The steps are soft, because one vertex stands for many places.
    private static double Ground(double height, double level) =>
        Smooth((level - ReferencePlants.SteepestLevel + .03) / .06) * Smooth((height - ReferencePlants.ShoreMeters + .4) / .8);

    /// <summary>Sum over the trees on a square metre of their size to a power. It follows <see cref="ReferenceGroves.TreeSize"/>.</summary>
    private static double Load(double trees, double density, int power) =>
        (TreePlaces * ReferenceGroves.TreeChance(trees, density, treePlace: true) + GrassPlaces * ReferenceGroves.TreeChance(trees, density, treePlace: false)) *
        ReferenceGroves.MeanSize(density, power) / CellArea;

    /// <summary>Part of the trees that do not stand as single trees at this distance from the middle of the terrain window.</summary>
    /// <param name="density">See <see cref="ReferenceGroves.Density"/>.</param>
    public static double Missing(double trees, double density, double distance)
    {
        // Half of the width over which the ground takes over at once. Its cells are up to 20 m wide.
        const double soft = 12;
        if (distance <= FullTreesMeters)
            return 0;
        var thinned = FullTreesMeters / distance * (FullTreesMeters / distance);
        var (tree, grass) = (TreePlaces * ReferenceGroves.TreeChance(trees, density, treePlace: true), GrassPlaces * ReferenceGroves.TreeChance(trees, density, treePlace: false));
        return 1 - thinned * (tree * Before(TreeRangeMeters) + grass * Before(FilledTreesMeters)) / (tree + grass);

        double Before(double range) => 1 - Smooth((distance - range + soft) / (2 * soft));
    }

    /// <summary>The mean tree of a place. Large crowns count more, because they show more.</summary>
    private static Crown Mean(in ClimateWeights weights, double height, double broadleaves)
    {
        var (acacias, palms) = ReferencePlants.WarmCrowns(weights, height);
        var (area, color, top, high) = (0d, Vector3.Zero, 0d, 0d);
        Add(Spruce, 1 - broadleaves);
        Add(Broadleaf, broadleaves * (1 - acacias - palms));
        Add(Acacia, broadleaves * acacias);
        Add(Palm, broadleaves * palms);
        return new(area, color / (float)area, top, high / top);

        void Add(in Crown crown, double share)
        {
            area += share * crown.Area;
            color += (float)(share * crown.Area) * crown.Color;
            top += share * crown.Top;
            high += share * crown.Top * crown.Height;
        }
    }

    // Crowns that stand without regard to each other hide this part of the ground. Each tree has its own place, so they overlap less.
    private static double Closed(double area) => 1 - Math.Exp(-area * (1 + Order * area));

    private const int CrownSteps = 16;
    private const double WidestCrown = 21;

    private sealed record Region(double[] Size, double[] Broadleaf, double[] Cover, double[] Density);

    // The noise of the groups has the same spread on every planet, so one table serves all seeds.
    private static Region CreateMeans()
    {
        var groves = new ReferenceGroves(1, 1 << 20);
        var (size, closed, broadleaf, cover) = (new double[Steps + 1], new double[Steps + 1], new double[Steps + 1], new double[(Steps + 1) * (CrownSteps + 1)]);
        for (var step = 0; step <= Steps; step++)
        {
            // A world without trees has no mean size.
            var share = Math.Max(step, .5) / Steps;
            var (area, volume) = (0d, 0d);
            for (var sample = 0; sample < Samples; sample++)
            {
                // Places without a common measure, far enough apart to share nothing.
                var place = new PlanetVector(97.3 * (sample % 64) + .37 * sample, 113.9 * (sample / 64) + .71 * sample, 1 << 20);
                var density = groves.Density(place, share);
                closed[step] += density / Samples;
                var load = Load(share, density, 2);
                area += load;
                volume += Load(share, density, 3);
                broadleaf[step] += groves.BroadleafShare(place, step / (double)Steps) / Samples;
                for (var crown = 0; step > 0 && crown <= CrownSteps; crown++)
                    cover[step * (CrownSteps + 1) + crown] += Closed(load * crown * (WidestCrown / CrownSteps)) / Samples;
            }
            size[step] = volume / area;
        }
        return new(size, broadleaf, cover, closed);
    }

    private static double Read(double[] table, double share)
    {
        var place = Math.Clamp(share, 0, 1) * Steps;
        var index = Math.Min((int)place, Steps - 1);
        return table[index] + (table[index + 1] - table[index]) * (place - index);
    }

    private static double ReadCover(Region means, double trees, double crown)
    {
        var place = Math.Clamp(trees, 0, 1) * Steps;
        var index = Math.Min((int)place, Steps - 1);
        var size = Math.Clamp(crown, 0, WidestCrown) * (CrownSteps / WidestCrown);
        var next = Math.Min((int)size, CrownSteps - 1);
        var (low, high) = (Row(index), Row(index + 1));
        return low + (high - low) * (place - index);

        double Row(int row)
        {
            var first = row * (CrownSteps + 1) + next;
            return means.Cover[first] + (means.Cover[first + 1] - means.Cover[first]) * (size - next);
        }
    }

    private static double Smooth(double value)
    {
        value = Math.Clamp(value, 0, 1);
        return value * value * (3 - 2 * value);
    }
}
