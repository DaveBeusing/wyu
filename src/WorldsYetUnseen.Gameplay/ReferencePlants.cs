namespace WorldsYetUnseen.Gameplay;

/// <summary>What stands on one of the eight places of a plant cell. The first four numbers are those of the models.</summary>
public enum ReferencePlant { Grass, Boulder, Tree, Scree, None }

/// <summary>Plants and stones of a world with a climate. The share of each zone in a place decides, so forests thin out
/// at their edges instead of ending at a line.</summary>
public static class ReferencePlants
{
    /// <summary>Waves and salt keep this much of the shore bare, in metres above the sea.</summary>
    public const double ShoreMeters = 2.5;
    private const uint GrassPlaces = 5, BoulderPlace = 5;

    // Chances in the order of the zones: ice, tundra, taiga, steppe, meadow, forest, desert, savanna, rain forest.
    private static ReadOnlySpan<double> Grass => [0, .35, .5, .9, 1, .8, .04, .9, .8];
    private static ReadOnlySpan<double> Trees => [0, 0, .85, .06, .3, .95, 0, .18, 1];
    private static ReadOnlySpan<double> Stones => [.25, .8, .5, .5, .4, .4, .7, .4, .3];

    /// <param name="height">Metres above the sea.</param>
    /// <param name="ordinal">Number of the place in its cell, from 0 to 7.</param>
    /// <param name="hash">Random bits of the place. The upper ones decide here, the lower ones place and turn the model.</param>
    public static ReferencePlant Choose(in ClimateSample climate, double height, uint ordinal, ulong hash)
    {
        var chance = (hash >> 32 & 0xffff) / 65536d;
        if (ordinal < GrassPlaces)
            return height >= ShoreMeters && chance < Share(climate, Grass) * (1 - climate.Snow) ? ReferencePlant.Grass : ReferencePlant.None;
        if (ordinal == BoulderPlace)
            return chance < Share(climate, Stones) ? ReferencePlant.Boulder : ReferencePlant.None;
        if (height >= ShoreMeters)
        {
            var trees = Share(climate, Trees);
            if (chance < trees)
                return ReferencePlant.Tree;
            chance = (chance - trees) / (1 - trees);
        }
        return chance < .5 * Share(climate, Stones) ? ReferencePlant.Scree : ReferencePlant.None;
    }

    private static double Share(in ClimateSample climate, ReadOnlySpan<double> chances)
    {
        var sum = 0d;
        for (var zone = 0; zone < chances.Length; zone++)
            sum += climate.Weights[zone] * chances[zone];
        return sum / 255;
    }
}
