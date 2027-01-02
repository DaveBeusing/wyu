using System.Collections.Concurrent;
using System.Collections.Immutable;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay;

/// <summary>The abandoned places of a world that parts stand on: outposts and wrecks. All members can be called from several threads.</summary>
public interface IRuinSites
{
    /// <summary>All sites whose origin could be closer than a distance. The first call for a site designs it, which takes a few
    /// milliseconds.</summary>
    IEnumerable<OutpostSite> FindNear(PlanetVector position, double meters);

    /// <summary>Whether trees and rocks stay away from this ground.</summary>
    bool Covers(PlanetVector ground);
}

/// <summary>The wrecks of one world. Its planet already has their craters, and this adds the parts.</summary>
public sealed class WreckSites : IRuinSites
{
    private readonly ReferencePlanet _planet;
    private readonly ConcurrentDictionary<int, Lazy<Wreck?>> _sites = new();

    private sealed record Wreck(OutpostSite Site, ImmutableArray<Footprint> Ground);

    public WreckSites(ReferencePlanet planet)
    {
        ArgumentNullException.ThrowIfNull(planet);
        _planet = planet;
    }

    public ImmutableArray<WreckCrash> Crashes => _planet.Crashes;

    /// <param name="index">Place in <see cref="Crashes"/>.</param>
    public OutpostSite? Get(int index) => Find(index)?.Site;

    private Wreck? Find(int index) => _sites.GetOrAdd(index, static (key, sites) => new(() => sites.Create(sites.Crashes[key])), this).Value;

    public IEnumerable<OutpostSite> FindNear(PlanetVector position, double meters)
    {
        var up = ConstructionMath.Normalize(position);
        var least = Math.Cos(Math.Min(Math.PI, meters / _planet.Descriptor.RadiusMeters));
        for (var index = 0; index < Crashes.Length; index++)
            if (ConstructionMath.Dot(Crashes[index].Up, up) >= least && Get(index) is { } site)
                yield return site;
    }

    public bool Covers(PlanetVector ground)
    {
        // Every plant asks this, so it allocates nothing.
        var index = _planet.FindCrash(ground);
        if (index < 0)
            return false;
        if (Crashes[index].Scorch(ground, _planet.Descriptor.RadiusMeters) > .6)
            return true;
        if (Find(index) is not { } wreck)
            return false;
        var local = wreck.Site.Frame.ToLocal(ground);
        foreach (ref readonly var part in wreck.Ground.AsSpan())
            if (part.Covers(local.X, local.Z))
                return true;
        return false;
    }

    /// <summary>Ground below a part, as a rectangle along its longer side.</summary>
    private readonly record struct Footprint(double X, double Z, double AlongX, double AlongZ, double Length, double Width)
    {
        // Radius of the largest stone, so that none beside a part reaches into it.
        private const double PlantMargin = 1.2;

        internal static Footprint Of(ConstructionBox box)
        {
            var (a, b, c) = (Side(box.XAxis, box.HalfExtent.X), Side(box.YAxis, box.HalfExtent.Y), Side(box.ZAxis, box.HalfExtent.Z));
            var longest = Square(a) >= Square(b) && Square(a) >= Square(c) ? a : Square(b) >= Square(c) ? b : c;
            var size = Math.Sqrt(Square(longest));
            var (x, z) = (longest.X / size, longest.Z / size);
            return new(box.Center.X, box.Center.Z, x, z, Reach(x, z) + PlantMargin, Reach(-z, x) + PlantMargin);

            double Reach(double x, double z) => Math.Abs(a.X * x + a.Z * z) + Math.Abs(b.X * x + b.Z * z) + Math.Abs(c.X * x + c.Z * z);
            static (double X, double Z) Side(PlanetVector axis, double half) => (axis.X * half, axis.Z * half);
            static double Square((double X, double Z) side) => side.X * side.X + side.Z * side.Z;
        }

        internal bool Covers(double x, double z)
        {
            (x, z) = (x - X, z - Z);
            return Math.Abs(x * AlongX + z * AlongZ) < Length && Math.Abs(z * AlongX - x * AlongZ) < Width;
        }
    }

    private static readonly ConstructionFrame Flat = new(default, new(1, 0, 0), new(0, 1, 0), new(0, 0, 1));

    private Wreck? Create(WreckCrash crash)
    {
        var radius = _planet.Descriptor.RadiusMeters;
        var surface = new GroundSurface(_planet);
        if (!ConstructionAnchor.TryCreate(ConstructionMath.Scale(crash.Up, radius + surface.Height(crash.Up)), out var anchor))
            return null;
        var frame = anchor.Frame;
        var (x, z) = (ConstructionMath.Dot(crash.Heading, frame.XAxis), ConstructionMath.Dot(crash.Heading, frame.ZAxis));
        var length = Math.Sqrt(x * x + z * z);
        var plan = WreckPlanner.Create(crash, (east, north) =>
        {
            var direction = ConstructionMath.Normalize(frame.ToWorld(new(east, 0, north)));
            return frame.ToLocal(ConstructionMath.Scale(direction, radius + surface.Height(direction))).Y;
        }, (x / length, z / length), Trees(crash));
        var wear = RuinWear.Create(plan, _planet.Climate!.Evaluate(anchor.Position), static (_, _) => 0, default, static (_, _, _) => ReferenceCoverKind.None);
        return new(new(crash.Number, anchor, frame, plan) { Wear = wear }, [.. plan.Parts.Select(static part => Footprint.Of(part.Box(Flat)))]);
    }

    // As many as stood there.
    private int Trees(WreckCrash crash)
    {
        var most = _planet.Climate!.Evaluate(ConstructionMath.Scale(crash.Up, _planet.Descriptor.RadiusMeters)).Dominant switch
        {
            ClimateZone.Taiga or ClimateZone.TemperateForest or ClimateZone.TropicalForest => 7,
            ClimateZone.Meadow or ClimateZone.Savanna => 2,
            _ => 0,
        };
        return most == 0 ? 0 : most / 2 + (int)(crash.Seed % (ulong)most);
    }
}

/// <summary>Several kinds of sites as one.</summary>
public sealed class WorldRuins(params ImmutableArray<IRuinSites> kinds) : IRuinSites
{
    public IEnumerable<OutpostSite> FindNear(PlanetVector position, double meters) => kinds.SelectMany(kind => kind.FindNear(position, meters));

    public bool Covers(PlanetVector ground)
    {
        foreach (var kind in kinds)
            if (kind.Covers(ground))
                return true;
        return false;
    }
}
