using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay;

/// <summary>What stands on one of the eight places of a plant cell. The numbers are those of the models.</summary>
public enum ReferencePlant { Grass, Boulder, Tree, Scree, Fern, Bush, DeadWood, Broadleaf, Acacia, Palm, None }

/// <summary>Plants and stones of a world with a climate. The share of each zone in a place decides, so forests thin out
/// at their edges instead of ending at a line. Inside a zone the trees stand in groups.</summary>
public static class ReferencePlants
{
    /// <summary>Waves and salt keep this much of the shore bare, in metres above the sea or a lake.</summary>
    public const double ShoreMeters = 1.6;
    /// <summary>A height above the water at which no shore is near.</summary>
    public const double InlandMeters = 100;
    /// <summary>Cosine of the steepest slope that holds plants and stones.</summary>
    public const double SteepestLevel = .75;
    private const uint GrassPlaces = 5, BoulderPlace = 5;

    // Chances in the order of the zones: ice, tundra, taiga, steppe, meadow, forest, desert, savanna, rain forest.
    private static ReadOnlySpan<double> Grass => [0, .35, .5, .9, 1, .8, .04, .9, .8];
    private static ReadOnlySpan<double> Trees => [0, 0, .85, .06, .3, .95, 0, .18, 1];
    // Part of the trees that are broadleaf. Warm land has no spruces, cold land nothing else.
    private static ReadOnlySpan<double> Broadleaves => [0, 0, .04, .7, .65, .55, 1, 1, 1];
    private static ReadOnlySpan<double> Undergrowth => [0, 0, .55, 0, .25, .95, 0, .1, 1];
    private static ReadOnlySpan<double> Stones => [.25, .8, .5, .5, .4, .4, .7, .4, .3];

    /// <param name="height">Metres above the sea or the lake at this place.</param>
    /// <param name="up">Direction from the planet center.</param>
    /// <param name="ordinal">Number of the place in its cell, from 0 to 7.</param>
    /// <param name="hash">Random bits of the place. The upper ones decide here, the lower ones place and turn the model.</param>
    /// <param name="size">Size of a tree. Other plants and stones keep their own size, and this is 0.</param>
    public static ReferencePlant Choose(in ClimateSample climate, in ReferenceGroves groves, PlanetVector up, double height,
        uint ordinal, ulong hash, out float size)
    {
        size = height >= ShoreMeters && ordinal != BoulderPlace
            ? groves.TreeSize(up, TreeShare(climate.Weights), hash, ordinal > BoulderPlace) : 0;
        if (size > 0)
            return groves.IsBroadleaf(up, Share(climate, Broadleaves), hash) ? Crown(climate, height, hash) : ReferencePlant.Tree;
        if (height >= ShoreMeters && ordinal != BoulderPlace && climate.Snow < .5)
        {
            var below = groves.Undergrowth(up, Share(climate, Undergrowth), hash, ordinal > BoulderPlace);
            if (below != ReferencePlant.None)
                return below;
        }
        var chance = (hash >> 32 & 0xffff) / 65536d;
        if (ordinal < GrassPlaces)
            return height >= ShoreMeters && chance < Share(climate, Grass) * (1 - climate.Snow) ? ReferencePlant.Grass : ReferencePlant.None;
        if (ordinal == BoulderPlace)
            return chance < Share(climate, Stones) ? ReferencePlant.Boulder : ReferencePlant.None;
        // Scree lies where the climate allows few trees. A clearing in a forest stays green.
        return chance < .5 * Share(climate, Stones) * (1 - TreeShare(climate.Weights)) ? ReferencePlant.Scree : ReferencePlant.None;
    }

    /// <summary>The plant that is drawn for a tree or a clump of grass of Far Horizon. This world placed its trees and rocks before
    /// it had more kinds, and saved worlds have bases between them. So a tree only changes its crown and keeps place, size and
    /// trunk, and only grass, which stops nobody, becomes undergrowth. It is a picture only and may change.</summary>
    /// <param name="climate">See <see cref="ReferenceBiomes.Climate"/>.</param>
    public static ReferencePlant Dress(ReferencePlant plant, in ClimateSample climate, in ReferenceGroves groves, PlanetVector up, ulong hash)
    {
        if (plant == ReferencePlant.Tree)
            return groves.IsBroadleaf(up, Share(climate, Broadleaves), hash) ? Crown(climate, InlandMeters, hash) : ReferencePlant.Tree;
        if (plant != ReferencePlant.Grass)
            return plant;
        var below = groves.Undergrowth(up, Share(climate, Undergrowth), hash, treePlace: false);
        return below == ReferencePlant.None ? ReferencePlant.Grass : below;
    }

    /// <summary>All kinds of trees. They share places, sizes and trunks.</summary>
    public static bool IsTree(ReferencePlant plant) => plant is ReferencePlant.Tree or ReferencePlant.Broadleaf or ReferencePlant.Acacia or ReferencePlant.Palm;

    /// <summary>The crown of a broadleaf tree. Flat ones stand in savannas, palms in rain forests and behind warm beaches.
    /// It changes neither place nor trunk, so it may change in a later version.</summary>
    private static ReferencePlant Crown(in ClimateSample climate, double height, ulong hash)
    {
        var (acacias, palms) = WarmCrowns(climate.Weights, height);
        if (acacias + palms == 0)
            return ReferencePlant.Broadleaf;
        var chance = (ReferenceGroves.Mix(hash ^ 0x63726f776eUL) & 0xffff) / 65536d;
        if (chance < palms)
            return ReferencePlant.Palm;
        return chance < palms + acacias ? ReferencePlant.Acacia : ReferencePlant.Broadleaf;
    }

    /// <summary>Parts of the broadleaf trees with a flat crown and with that of a palm.</summary>
    internal static (double Acacias, double Palms) WarmCrowns(in ClimateWeights weights, double height)
    {
        var (dry, wet) = (weights[(int)ClimateZone.Savanna] / 255d, weights[(int)ClimateZone.TropicalForest] / 255d);
        var coast = Math.Clamp((9 - height) / 4, 0, 1);
        return (.85 * dry * (1 - .45 * coast), wet * (.22 + .58 * coast) + dry * .45 * coast);
    }

    /// <summary>Share of broadleaf trees that a climate allows, from 0 to 1.</summary>
    internal static double BroadleafShare(in ClimateWeights weights) => Share(weights, Broadleaves);

    /// <summary>Share of trees that a climate allows, from 0 to 1.</summary>
    public static double TreeShare(in ClimateWeights weights) => Share(weights, Trees);

    private static double Share(in ClimateSample climate, ReadOnlySpan<double> chances) => Share(climate.Weights, chances);

    internal static double Share(in ClimateWeights weights, ReadOnlySpan<double> chances)
    {
        var sum = 0d;
        for (var zone = 0; zone < chances.Length; zone++)
            sum += weights[zone] * chances[zone];
        return sum / 255;
    }
}
