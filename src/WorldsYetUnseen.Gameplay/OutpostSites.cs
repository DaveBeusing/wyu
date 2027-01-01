using System.Collections.Concurrent;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay;

/// <param name="Number">Place of the outpost in its world. Saved changes name it.</param>
/// <param name="Anchor">The origin on the ground. Parts use its frame.</param>
public sealed record OutpostSite(int Number, ConstructionAnchor Anchor, ConstructionFrame Frame, OutpostPlan Plan);

/// <summary>
/// The abandoned outposts of one world. Possible places are spread evenly over the planet, and each is decided by its own number,
/// the seed and the natural ground. So an outpost is the same from every direction and after every load. All members can be
/// called from several threads.
/// </summary>
public sealed class OutpostSites
{
    /// <summary>Mean distance of neighboring places. Steep, wet or icy ground leaves about half of them empty.</summary>
    public const double SpacingMeters = 1000;
    /// <summary>No outpost stands this close to the start of a world.</summary>
    public const double StartClearance = 200;
    /// <summary>Every part is closer than this to the origin of its outpost.</summary>
    public const double RadiusMeters = 24;
    private const double LowestAboveWater = 1.5, SearchStep = 30;
    private const int SearchPlaces = 24;
    private const double GoldenAngle = 2.399963229728653;

    private readonly ReferencePlanet _planet;
    private readonly double _radius;
    private readonly ulong _seed;
    private readonly Lazy<PlanetVector?> _start;
    private readonly ConcurrentDictionary<int, Lazy<OutpostSite?>> _sites = new();

    public OutpostSites(ReferencePlanet planet)
    {
        ArgumentNullException.ThrowIfNull(planet);
        _planet = planet;
        _radius = planet.Descriptor.RadiusMeters;
        _seed = new OutpostRandom(planet.Descriptor.Seed ^ 0x6F7574706F737473UL).Next();
        Count = (int)Math.Round(4 * Math.PI * _radius * _radius / (SpacingMeters * SpacingMeters));
        _start = new(planet.PredictSpawn);
    }

    /// <summary>Number of possible places.</summary>
    public int Count { get; }

    /// <summary>The outpost of a place, or null. The first call designs it, which takes a few milliseconds.</summary>
    public OutpostSite? Get(int number)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(number);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(number, Count);
        return _sites.GetOrAdd(number, static (key, sites) => new(() => sites.Create(key)), this).Value;
    }

    /// <summary>The numbers of all places whose outpost could be closer than a distance.</summary>
    public IEnumerable<int> FindPlaces(PlanetVector position, double meters)
    {
        var (first, last, up, least) = Search(position, meters);
        for (var number = first; number <= last; number++)
            if (ConstructionMath.Dot(Direction(number), up) >= least)
                yield return number;
    }

    private (int First, int Last, PlanetVector Up, double Least) Search(PlanetVector position, double meters)
    {
        var up = ConstructionMath.Normalize(position);
        // The search moves an outpost away from its place.
        var span = Math.Min(Math.PI, (meters + SearchReach) / _radius);
        // Places are in the order of their first coordinate, which differs by less than the distance between them.
        return (Math.Max(0, (int)Math.Floor(((up.X - span + 1) * Count - 1) / 2)),
            Math.Min(Count - 1, (int)Math.Ceiling(((up.X + span + 1) * Count - 1) / 2)), up, Math.Cos(span));
    }

    /// <summary>Whether a building or its way in covers this ground. Plants and rocks stay away from it.</summary>
    public bool Covers(PlanetVector ground)
    {
        // Every plant asks this, so it allocates nothing.
        var (first, last, up, least) = Search(ground, RadiusMeters);
        for (var number = first; number <= last; number++)
        {
            if (ConstructionMath.Dot(Direction(number), up) < least || Get(number) is not { } site)
                continue;
            var local = site.Frame.ToLocal(ground);
            if (Math.Abs(local.Y) > RadiusMeters)
                continue;
            foreach (var area in site.Plan.Areas)
                if (area.Covers(local.X, local.Z))
                    return true;
        }
        return false;
    }

    private static readonly double SearchReach = SearchStep * Math.Sqrt(SearchPlaces);

    private PlanetVector Direction(int number)
    {
        var x = (2 * number + 1) / (double)Count - 1;
        var ring = Math.Sqrt(1 - x * x);
        // Every world turns the same pattern another way.
        var (sine, cosine) = Math.SinCos(number * GoldenAngle + (_seed >> 11) * (Math.Tau / (1UL << 53)));
        return new(x, ring * cosine, ring * sine);
    }

    private OutpostSite? Create(int number)
    {
        var random = new OutpostRandom(_seed ^ (ulong)number * 0x9E3779B97F4A7C15UL);
        var turn = random.Next(360) * Math.Tau / 360;
        var middle = ConstructionMath.Scale(Direction(number), _radius);
        if (!ConstructionAnchor.TryCreate(middle, out var place))
            return null;
        var around = place.Frame;
        for (var step = 0; step < SearchPlaces; step++)
        {
            var (sine, cosine) = Math.SinCos(turn + step * GoldenAngle);
            var away = SearchStep * Math.Sqrt(step);
            var candidate = around.ToWorld(new(cosine * away, 0, sine * away));
            if (!IsLikely(candidate) || Ground.TryCreate(_planet, candidate) is not { } ground)
                continue;
            if (OutpostPlanner.Create(random.Next(), ground.Heights) is { } plan)
                return new(number, ground.Anchor, ground.Anchor.Frame, plan);
        }
        return null;
    }

    // Costs a fraction of the exact ground and rules out most of the sea and the mountains.
    private bool IsLikely(PlanetVector place)
    {
        var up = ConstructionMath.Normalize(place);
        if (_start.Value is { } start && ConstructionMath.Length(ConstructionMath.Subtract(ConstructionMath.Scale(up, _radius),
                ConstructionMath.Scale(ConstructionMath.Normalize(start), _radius))) < StartClearance)
            return false;
        if (!ConstructionAnchor.TryCreate(ConstructionMath.Scale(up, _radius), out var anchor))
            return false;
        var frame = anchor.Frame;
        var (low, high) = (double.MaxValue, double.MinValue);
        for (var z = -1; z <= 1; z++)
            for (var x = -1; x <= 1; x++)
            {
                var point = frame.ToWorld(new(x * 12, 0, z * 12));
                var height = _planet.DistantHeight(point);
                if (height - (_planet.WaterLevel(point) ?? double.MinValue) < LowestAboveWater)
                    return false;
                (low, high) = (Math.Min(low, height), Math.Max(high, height));
            }
        return high - low < 5;
    }

    private sealed record Ground(ConstructionAnchor Anchor, OutpostGround Heights)
    {
        internal static Ground? TryCreate(ReferencePlanet planet, PlanetVector place)
        {
            var radius = planet.Descriptor.RadiusMeters;
            var known = new Dictionary<LatticeCoordinate, double>(4096);
            var up = ConstructionMath.Normalize(place);
            if (!ConstructionAnchor.TryCreate(ConstructionMath.Scale(up, radius + Height(up)), out var anchor))
                return null;
            var frame = anchor.Frame;
            var wet = false;
            var heights = new OutpostGround((x, z) =>
            {
                var direction = ConstructionMath.Normalize(frame.ToWorld(new(x, 0, z)));
                var height = Height(direction);
                wet |= height - (planet.WaterLevel(ConstructionMath.Scale(direction, radius)) ?? double.MinValue) < LowestAboveWater;
                return frame.ToLocal(ConstructionMath.Scale(direction, radius + height)).Y;
            });
            return wet ? null : new(anchor, heights);

            // The mesh crosses the cells between the heights of their corners, so this follows it closely.
            double Height(PlanetVector direction)
            {
                var height = planet.DistantHeight(ConstructionMath.Scale(direction, radius));
                for (var pass = 0; pass < 2; pass++)
                {
                    var point = ConstructionMath.Scale(direction, radius + height);
                    var (x, y, z) = (Math.Floor(point.X), Math.Floor(point.Y), Math.Floor(point.Z));
                    var (u, v, w) = (point.X - x, point.Y - y, point.Z - z);
                    height = 0;
                    for (var corner = 0; corner < 8; corner++)
                    {
                        var (i, j, k) = (corner & 1, corner >> 1 & 1, corner >> 2);
                        var share = (i == 0 ? 1 - u : u) * (j == 0 ? 1 - v : v) * (k == 0 ? 1 - w : w);
                        if (share == 0)
                            continue;
                        var vertex = new LatticeCoordinate((long)x + i, (long)y + j, (long)z + k);
                        if (!known.TryGetValue(vertex, out var elevation))
                            known[vertex] = elevation = planet.Field.SampleLandform(vertex).Elevation / (double)PlanetDensityField.UnitsPerCell;
                        height += share * elevation;
                    }
                }
                return height;
            }
        }
    }
}
