using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay;

/// <summary>A patch of low growth about three metres wide. The numbers are the order of the models.</summary>
public enum ReferenceCoverKind { Turf, TallGrass, Flowers, Bellflowers, Heath, ForestFloor, Pebbles, Reeds, None }

/// <summary>What covers the ground between the plants of <see cref="ReferencePlants"/>. It is a picture only: it has no
/// collision and no part in a save, so its rule may change.</summary>
public sealed class ReferenceCover(ulong seed, double radius)
{
    /// <summary>Places of a plant cell, in four columns and three rows.</summary>
    public const int Places = 12;
    /// <summary>Waves keep this much of the shore free of everything but pebbles, in metres above the sea.</summary>
    private const double BeachMeters = 1.1;
    private const double ReedDepth = -.35, ReedHeight = .7;

    // Chances in the order of the zones: ice, tundra, taiga, steppe, meadow, forest, desert, savanna, rain forest.
    private static ReadOnlySpan<double> Turf => [0, .40, .35, .50, .95, .75, 0, .35, .35];
    private static ReadOnlySpan<double> TallGrass => [0, 0, .03, .45, .12, .08, .03, .60, .06];
    private static ReadOnlySpan<double> Flowers => [0, .25, .04, .15, .60, .10, 0, .12, .10];
    private static ReadOnlySpan<double> Heath => [0, .50, .45, .06, .02, .06, .05, 0, 0];
    private static ReadOnlySpan<double> ForestFloor => [0, 0, .35, 0, .10, .80, 0, .06, 1];
    private static ReadOnlySpan<double> Pebbles => [.06, .30, .08, .18, .02, .03, .45, .12, 0];

    // Flowers stand in drifts about as wide as the groups of trees, and the two kinds do not share them.
    private readonly ReferenceGroves _trees = new(seed, radius);
    private readonly ReferenceGroves _yellow = new(seed ^ 0x79656c6cUL, radius), _blue = new(seed ^ 0x626c7565UL, radius);

    /// <param name="up">Direction from the planet center.</param>
    /// <param name="height">Metres above the sea or the lake at this place.</param>
    /// <param name="lake">Whether the water of this place is a lake.</param>
    /// <param name="level">1 on level ground, 0 on a wall.</param>
    public ReferenceCoverKind Choose(in ClimateSample climate, PlanetVector up, double height, bool lake, double level, ulong hash)
    {
        var chance = (hash >> 32 & 0xffff) / 65536d;
        var second = (hash >> 48) / 65536d;
        if (level < .78)
            return ReferenceCoverKind.None;
        if (height < BeachMeters)
        {
            if (lake && height is > ReedDepth and < ReedHeight && climate.Temperature > 3 && _yellow.Density(up, .6) > .3)
                return chance < .75 ? ReferenceCoverKind.Reeds : ReferenceCoverKind.None;
            return height > .15 && chance < .16 ? ReferenceCoverKind.Pebbles : ReferenceCoverKind.None;
        }
        var green = 1 - climate.Snow;
        var closed = _trees.Density(up, ReferencePlants.TreeShare(climate.Weights));
        // Little grass grows in the shade of a closed group, and its floor ends with the trees.
        Span<double> shares = stackalloc double[(int)ReferenceCoverKind.Reeds];
        shares.Clear();
        shares[(int)ReferenceCoverKind.Turf] = green * (1 - .6 * closed) * Share(climate.Weights, Turf);
        shares[(int)ReferenceCoverKind.TallGrass] = green * (1 - .8 * closed) * Share(climate.Weights, TallGrass);
        var flowers = green * (1 - .8 * closed) * Share(climate.Weights, Flowers);
        shares[(int)ReferenceCoverKind.Flowers] = flowers * _yellow.Density(up, .55);
        shares[(int)ReferenceCoverKind.Bellflowers] = flowers * _blue.Density(up, .55);
        // Low shrubs look out of thin snow.
        shares[(int)ReferenceCoverKind.Heath] = Math.Min(1, 1.6 * green) * Share(climate.Weights, Heath);
        shares[(int)ReferenceCoverKind.ForestFloor] = green * (.25 + .75 * closed) * Share(climate.Weights, ForestFloor);
        shares[(int)ReferenceCoverKind.Pebbles] = (1 - .7 * climate.Snow) * Share(climate.Weights, Pebbles);
        // The first metres behind a beach are thin.
        var sum = 0d;
        foreach (var share in shares)
            sum += share;
        if (chance >= Math.Min(1, sum) * Math.Clamp((height - BeachMeters) / 1.2, .35, 1))
            return ReferenceCoverKind.None;
        second *= sum;
        for (var kind = 0; kind < shares.Length; kind++)
            if ((second -= shares[kind]) < 0)
                return (ReferenceCoverKind)kind;
        return ReferenceCoverKind.None;
    }

    private static double Share(in ClimateWeights weights, ReadOnlySpan<double> chances)
    {
        var sum = 0d;
        for (var zone = 0; zone < chances.Length; zone++)
            sum += weights[zone] * chances[zone];
        return sum / 255;
    }
}
