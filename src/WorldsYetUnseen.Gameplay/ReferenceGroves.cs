using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay;

/// <summary>Groups of trees with clearings between them, from the seed and the place alone. Groups fill places that hold
/// grass elsewhere, so a world must keep this rule from its start. Otherwise a tree could appear inside something that a
/// player has built.</summary>
public readonly struct ReferenceGroves(ulong seed, double radius)
{
    // Distance between the values of the noise in metres. A group is about as wide.
    private const double Spacing = 40, DetailSpacing = 15;
    // The same for the kind of the trees. It changes inside a group as well.
    private const double KindSpacing = 55;
    // Part of that choice that the place decides. The rest is chance.
    private const double KindWidth = .6;
    // Width of the edge of a group in values of the noise.
    private const double Border = .16;
    // Part of the tree places that keep a tree in a clearing.
    private const double ClearingShare = .08;
    // The same inside a group. The rest leaves room for fallen trunks.
    private const double GroupShare = .9;
    // Part of the tree places without a tree that hold a fallen trunk instead, inside a group.
    private const double DeadWoodShare = .5;
    // Part of the grass places that hold a tree inside a group of the densest forest.
    private const double FilledShare = .5;

    /// <summary>The size of the tree at a place, or 0 if none stands there. A grown tree has at least size 1.</summary>
    /// <param name="up">Direction from the planet center.</param>
    /// <param name="trees">Share of trees that the climate allows, from 0 to 1. Forests have few clearings, meadows few groups.</param>
    /// <param name="hash">Random bits of the place. They are mixed again, so the size does not depend on place, turn or tint.</param>
    /// <param name="treePlace">A place for trees everywhere. Any other place holds one only inside a group.</param>
    public float TreeSize(PlanetVector up, double trees, ulong hash, bool treePlace)
    {
        if (trees <= 0)
            return 0;
        var own = Mix(hash ^ 0x67726f7665UL);
        var chance = (own & 0xffff) / 65536d;
        // Most places end here without the noise.
        if (chance >= (treePlace ? 1 : FilledShare * trees))
            return 0;
        var density = Density(up, trees);
        if (chance >= TreeChance(trees, density, treePlace))
            return 0;
        // Young trees stand mostly at the edge of a group, the largest ones inside.
        var age = (own >> 16 & 0xffff) / 65536d;
        var young = YoungShare(density);
        return (float)(age < young ? .35 + .4 * age / young : 1 + .5 * density * (age - young) / (1 - young));
    }

    /// <summary>How likely a place holds a tree, from 0 to 1.</summary>
    /// <param name="density">See <see cref="Density"/>.</param>
    public static double TreeChance(double trees, double density, bool treePlace) => treePlace
        ? Math.Min(1, 3 * trees) * (ClearingShare + (GroupShare - ClearingShare) * density) : FilledShare * trees * density;

    private static double YoungShare(double density) => .55 - .3 * density;

    /// <summary>Mean of the second or third power of <see cref="TreeSize"/> over the trees of a place. Crowns cover ground by the second.</summary>
    public static double MeanSize(double density, int power)
    {
        // The sizes of young trees spread evenly from .35 to .75, those of grown trees from 1 to this.
        var (young, largest) = (YoungShare(density), 1 + .5 * density);
        return young * Mean(.35, .75) + (1 - young) * Mean(1, largest);

        double Mean(double low, double high) => power == 2
            ? (low * low + low * high + high * high) / 3 : (low + high) * (low * low + high * high) / 4;
    }

    /// <summary>Whether the tree at a place is broadleaf. Trees of one kind stand together, with some of the other between them.</summary>
    /// <param name="share">Share of broadleaf trees that the climate allows, from 0 to 1.</param>
    /// <param name="hash">Random bits of the place. They are mixed again.</param>
    public bool IsBroadleaf(PlanetVector up, double share, ulong hash)
    {
        if (share is <= 0 or >= 1)
            return share > 0;
        var chance = (Mix(hash ^ 0x6c656166UL) & 0xffff) / 65536d;
        return KindWidth * Noise(up, radius / KindSpacing, seed ^ 0x6b696e64UL) + (1 - KindWidth) * chance < share;
    }

    /// <summary>Part of the trees around a place that are broadleaf.</summary>
    /// <param name="place">Any place on the line from the planet center.</param>
    /// <param name="share">Share of broadleaf trees that the climate allows, from 0 to 1.</param>
    internal double BroadleafShare(PlanetVector place, double share) => share is <= 0 or >= 1 ? Math.Clamp(share, 0, 1)
        : Math.Clamp((share - KindWidth * Noise(place, radius / (KindSpacing * Math.Sqrt(place.X * place.X + place.Y * place.Y + place.Z * place.Z)),
            seed ^ 0x6b696e64UL)) / (1 - KindWidth), 0, 1);

    /// <summary>What grows or lies between the trees at a place without a tree: ferns inside a group, bushes mostly at its
    /// edge, and few fallen trunks on tree places. None leaves the place to grass or stones.</summary>
    /// <param name="share">Share of undergrowth that the climate allows, from 0 to 1.</param>
    public ReferencePlant Undergrowth(PlanetVector up, double share, ulong hash, bool treePlace)
    {
        if (share <= 0)
            return ReferencePlant.None;
        var own = Mix(hash ^ 0x6665726eUL);
        var chance = (own & 0xffff) / 65536d;
        var density = Density(up, share);
        if (treePlace)
            return chance < DeadWoodShare * share * density ? ReferencePlant.DeadWood : ReferencePlant.None;
        if (chance < .7 * share * density)
            return ReferencePlant.Fern;
        // The edge of a group gets the most light.
        return chance > 1 - share * (.12 + density * (1 - density)) ? ReferencePlant.Bush : ReferencePlant.None;
    }

    /// <summary>Whether any climate puts a tree on this grass place.</summary>
    public bool MayFill(PlanetVector up, ulong hash) => TreeSize(up, 1, hash, treePlace: false) > 0;

    /// <summary>How closed a group is, from 0 in a clearing to 1 inside.</summary>
    /// <param name="place">Any place on the line from the planet center. Its height does not matter.</param>
    /// <param name="trees">Share of trees that the climate allows.</param>
    public double Density(PlanetVector place, double trees)
    {
        var border = .62 - .3 * trees;
        var scale = radius / Math.Sqrt(place.X * place.X + place.Y * place.Y + place.Z * place.Z);
        var value = .75 * Noise(place, scale / Spacing, seed);
        // The ground asks this for every vertex. Most places are decided before the fine part.
        if (value + .25 <= border)
            return 0;
        if (value >= border + Border)
            return 1;
        value += .25 * Noise(place, scale / DetailSpacing, Mix(seed));
        return Smooth(Math.Clamp((value - border) / Border, 0, 1));
    }

    private static double Noise(PlanetVector place, double scale, ulong seed)
    {
        var (x, y, z) = (place.X * scale, place.Y * scale, place.Z * scale);
        var (x0, y0, z0) = ((long)Math.Floor(x), (long)Math.Floor(y), (long)Math.Floor(z));
        var (u, v, w) = (Smooth(x - x0), Smooth(y - y0), Smooth(z - z0));
        return Join(Plane(Mix(seed ^ (ulong)x0)), Plane(Mix(seed ^ (ulong)(x0 + 1))), u);

        double Plane(ulong hash) => Join(Line(Mix(hash ^ (ulong)y0)), Line(Mix(hash ^ (ulong)(y0 + 1))), v);
        double Line(ulong hash) => Join(Value(hash ^ (ulong)z0), Value(hash ^ (ulong)(z0 + 1)), w);
        static double Value(ulong hash) => (Mix(hash) >> 11) * (1.0 / (1UL << 53));
        static double Join(double a, double b, double t) => a + (b - a) * t;
    }

    private static double Smooth(double value) => value * value * (3 - 2 * value);

    internal static ulong Mix(ulong value)
    {
        value += 0x9e3779b97f4a7c15UL;
        value = (value ^ (value >> 30)) * 0xbf58476d1ce4e5b9UL;
        value = (value ^ (value >> 27)) * 0x94d049bb133111ebUL;
        return value ^ (value >> 31);
    }
}
