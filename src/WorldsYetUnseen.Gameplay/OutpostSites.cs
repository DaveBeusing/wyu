using System.Collections.Concurrent;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay;

/// <param name="Number">Place of the outpost in its world. Saved changes name it.</param>
/// <param name="Anchor">The origin on the ground. Parts use its frame.</param>
public sealed record OutpostSite(int Number, ConstructionAnchor Anchor, ConstructionFrame Frame, OutpostPlan Plan)
{
    /// <summary>What weather and plants did to it since it was left.</summary>
    public RuinWear Wear { get; init; } = RuinWear.None;
}

/// <summary>
/// The abandoned outposts of one world. Possible places are spread evenly over the planet, and each is decided by its own number,
/// the seed and the natural ground. So an outpost is the same from every direction and after every load. All members can be
/// called from several threads.
/// </summary>
public sealed class OutpostSites : IRuinSites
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
    private readonly ReferenceBiomes _biomes;
    private readonly ReferenceCover _cover;
    private readonly ConcurrentDictionary<int, Lazy<OutpostSite?>> _sites = new();

    public OutpostSites(ReferencePlanet planet)
    {
        ArgumentNullException.ThrowIfNull(planet);
        _planet = planet;
        _radius = planet.Descriptor.RadiusMeters;
        _seed = new OutpostRandom(planet.Descriptor.Seed ^ 0x6F7574706F737473UL).Next();
        Count = PlacesOf(_radius);
        _start = new(planet.PredictSpawn);
        (_biomes, _cover) = (new(planet), new(planet.Descriptor.Seed, _radius));
    }

    internal static int PlacesOf(double radius) => (int)Math.Round(4 * Math.PI * radius * radius / (SpacingMeters * SpacingMeters));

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

    public IEnumerable<OutpostSite> FindNear(PlanetVector position, double meters) => FindPlaces(position, meters).Select(Get).OfType<OutpostSite>();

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
                return new(number, ground.Anchor, ground.Anchor.Frame, plan) { Wear = Age(plan, ground) };
        }
        return null;
    }

    private RuinWear Age(OutpostPlan plan, Ground ground)
    {
        var frame = ground.Anchor.Frame;
        var climate = _biomes.Climate(ground.Anchor.Position);
        // The sun moves around the X axis, so walls that face the nearer pole stay damp, and most of all close to it.
        var high = frame.YAxis.X;
        var shade = new PlanetVector(frame.XAxis.X * high, 0, frame.ZAxis.X * high);
        return RuinWear.Create(plan, climate, ground.Heights.At, shade, (x, z, hash) =>
        {
            var up = ConstructionMath.Normalize(frame.ToWorld(new(x, 0, z)));
            var place = ConstructionMath.Scale(up, _radius);
            var height = _planet.WaterLevel(place) is { } water ? ConstructionMath.Length(ground.Anchor.Position) - _radius - water : ReferencePlants.InlandMeters;
            return _cover.Choose(climate, up, height, lake: false, level: 1, hash);
        });
    }

    // Costs a fraction of the exact ground and rules out most of the sea and the mountains.
    private bool IsLikely(PlanetVector place)
    {
        var up = ConstructionMath.Normalize(place);
        if (_start.Value is { } start && ConstructionMath.Length(ConstructionMath.Subtract(ConstructionMath.Scale(up, _radius),
                ConstructionMath.Scale(ConstructionMath.Normalize(start), _radius))) < StartClearance)
            return false;
        if (_planet.IsNearCrash(place) || !ConstructionAnchor.TryCreate(ConstructionMath.Scale(up, _radius), out var anchor))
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
            var surface = new GroundSurface(planet);
            var up = ConstructionMath.Normalize(place);
            if (!ConstructionAnchor.TryCreate(ConstructionMath.Scale(up, radius + surface.Height(up)), out var anchor))
                return null;
            var frame = anchor.Frame;
            var wet = false;
            var heights = new OutpostGround((x, z) =>
            {
                var direction = ConstructionMath.Normalize(frame.ToWorld(new(x, 0, z)));
                var height = surface.Height(direction);
                wet |= height - (planet.WaterLevel(ConstructionMath.Scale(direction, radius)) ?? double.MinValue) < LowestAboveWater;
                return frame.ToLocal(ConstructionMath.Scale(direction, radius + height)).Y;
            });
            return wet ? null : new(anchor, heights);
        }
    }
}
