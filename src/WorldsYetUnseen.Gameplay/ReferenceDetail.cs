using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay;

/// <summary>Small things on the ground near the player. The numbers are the order of the models.</summary>
public enum ReferenceDetailKind { Branches, Stones, YoungSpruce, YoungBroadleaf, Mushrooms, TallHerbs, DryShrub, Agave, Moss, LargeLeaves, Seaweed, None }

/// <summary>What lies and grows between the patches of <see cref="ReferenceCover"/>. Like the cover it is a picture only: it has no
/// collision and no part in a save, so its rule may change.</summary>
public sealed class ReferenceDetail(ulong seed, double radius)
{
    /// <summary>Places of a plant cell, in three columns and two rows.</summary>
    public const int Places = 6;
    // The sea throws its seaweed between these heights in metres. Driftwood lies up to the higher one.
    private const double TideMeters = .25, StormMeters = 1.5;

    // Chances in the order of the zones: ice, tundra, taiga, steppe, meadow, forest, desert, savanna, rain forest.
    private static ReadOnlySpan<double> Branches => [0, 0, .30, .03, .10, .42, .05, .12, .36];
    private static ReadOnlySpan<double> Stones => [.10, .34, .14, .16, .07, .08, .26, .14, .06];
    private static ReadOnlySpan<double> YoungSpruces => [0, 0, .40, .03, .05, .10, 0, 0, 0];
    private static ReadOnlySpan<double> YoungBroadleaves => [0, 0, .04, .04, .10, .36, 0, .06, .34];
    private static ReadOnlySpan<double> Mushrooms => [0, 0, .14, 0, .03, .16, 0, 0, .06];
    private static ReadOnlySpan<double> TallHerbs => [0, 0, .04, .18, .34, .12, 0, .04, 0];
    private static ReadOnlySpan<double> DryShrubs => [0, 0, 0, .30, 0, 0, .24, .30, 0];
    private static ReadOnlySpan<double> Agaves => [0, 0, 0, 0, 0, 0, .12, .07, 0];
    private static ReadOnlySpan<double> Moss => [0, .42, .24, 0, 0, .12, 0, 0, .08];
    private static ReadOnlySpan<double> LargeLeaves => [0, 0, 0, 0, 0, 0, 0, 0, .60];

    private readonly ReferenceGroves _trees = new(seed, radius);

    /// <param name="up">Direction from the planet center.</param>
    /// <param name="height">Metres above the sea or the lake at this place.</param>
    /// <param name="lake">Whether the water of this place is a lake.</param>
    /// <param name="level">1 on level ground, 0 on a wall.</param>
    public ReferenceDetailKind Choose(in ClimateSample climate, PlanetVector up, double height, bool lake, double level, ulong hash)
    {
        // The ground cover uses the same bits of its own places.
        var own = ReferenceGroves.Mix(hash ^ 0x64657461696cUL);
        var (chance, second) = ((own & 0xffff) / 65536d, (own >> 16 & 0xffff) / 65536d);
        if (level < .78 || height < TideMeters)
            return ReferenceDetailKind.None;
        if (height < StormMeters)
            // No tide reaches a lake, and ice covers a cold beach.
            return lake || climate.Temperature < 0 ? ReferenceDetailKind.None
                : chance < .30 ? height < .9 ? ReferenceDetailKind.Seaweed : ReferenceDetailKind.Branches
                : chance < .42 ? ReferenceDetailKind.Stones : ReferenceDetailKind.None;
        var green = 1 - climate.Snow;
        var closed = _trees.Density(up, ReferencePlants.TreeShare(climate.Weights));
        // Young trees want light and shelter, so most stand at the edge of a group.
        var edge = .35 + 2.6 * closed * (1 - closed);
        Span<double> shares = stackalloc double[(int)ReferenceDetailKind.None];
        shares.Clear();
        shares[(int)ReferenceDetailKind.Branches] = (1 - .7 * climate.Snow) * (.25 + .75 * closed) * ReferencePlants.Share(climate.Weights, Branches);
        shares[(int)ReferenceDetailKind.Stones] = (1 - .7 * climate.Snow) * ReferencePlants.Share(climate.Weights, Stones);
        shares[(int)ReferenceDetailKind.YoungSpruce] = green * edge * ReferencePlants.Share(climate.Weights, YoungSpruces);
        shares[(int)ReferenceDetailKind.YoungBroadleaf] = green * edge * ReferencePlants.Share(climate.Weights, YoungBroadleaves);
        shares[(int)ReferenceDetailKind.Mushrooms] = green * closed * ReferencePlants.Share(climate.Weights, Mushrooms);
        shares[(int)ReferenceDetailKind.TallHerbs] = green * (1 - .8 * closed) * ReferencePlants.Share(climate.Weights, TallHerbs);
        shares[(int)ReferenceDetailKind.DryShrub] = green * (1 - .8 * closed) * ReferencePlants.Share(climate.Weights, DryShrubs);
        shares[(int)ReferenceDetailKind.Agave] = green * ReferencePlants.Share(climate.Weights, Agaves);
        shares[(int)ReferenceDetailKind.Moss] = green * ReferencePlants.Share(climate.Weights, Moss);
        shares[(int)ReferenceDetailKind.LargeLeaves] = (.3 + .7 * closed) * ReferencePlants.Share(climate.Weights, LargeLeaves);
        var sum = 0d;
        foreach (var share in shares)
            sum += share;
        if (chance >= Math.Min(1, sum))
            return ReferenceDetailKind.None;
        second *= sum;
        for (var kind = 0; kind < shares.Length; kind++)
            if ((second -= shares[kind]) < 0)
                return (ReferenceDetailKind)kind;
        return ReferenceDetailKind.None;
    }
}
