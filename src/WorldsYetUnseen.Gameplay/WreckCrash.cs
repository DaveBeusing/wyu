using System.Collections.Immutable;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay;

/// <summary>One crash of something that nobody can name any more. Crater, trail and the spread of the parts follow from these values.</summary>
/// <param name="Number">Number of the place. Saved changes name it, and it differs from those of all outposts.</param>
/// <param name="Up">Direction from the planet centre to the impact.</param>
/// <param name="Heading">Direction of the flight along the ground.</param>
/// <param name="IsCapsule">A small capsule that stayed whole. Otherwise a larger hull that broke apart.</param>
/// <param name="Speed">From 0 to 1. A fast one digs deeper and throws its parts farther.</param>
/// <param name="Radius">Distance from the impact to the crest of the crater in metres.</param>
/// <param name="Depth">Depth of the crater in metres.</param>
/// <param name="Trail">Length of the trail before the impact in metres. A flat entry leaves a longer one.</param>
public readonly record struct WreckCrash(int Number, PlanetVector Up, PlanetVector Heading, bool IsCapsule, double Speed, double Radius,
    double Depth, double Trail, ulong Seed)
{
    /// <summary>Mean distance of neighboring places. Sea, lakes and steep ground leave more than half of them empty.</summary>
    public const double SpacingMeters = 1300;
    /// <summary>Crater, trail, parts and burned ground end within this distance from the impact.</summary>
    public const double ReachMeters = 120;
    /// <summary>Starts and outposts keep this distance from an impact.</summary>
    public const double ClearanceMeters = 170;
    private const double TrailRadius = 16, LowestAboveWater = 3, MaximumRise = 11;
    private const int SearchPlaces = 9;
    private const double SearchStep = 60, GoldenAngle = 2.399963229728653;

    internal static int PlacesOf(double radius) => (int)Math.Round(4 * Math.PI * radius * radius / (SpacingMeters * SpacingMeters));

    /// <summary>All crashes of a world, which depend on its seed and the ground without them. This asks for the ground at some thousand
    /// places.</summary>
    internal static ImmutableArray<WreckCrash> Find(ReferencePlanet planet)
    {
        var radius = planet.Descriptor.RadiusMeters;
        var count = PlacesOf(radius);
        var seed = new OutpostRandom(planet.Descriptor.Seed ^ 0x777265636B616765UL).Next();
        var found = new WreckCrash?[count];
        Parallel.For(0, count, place => found[place] = Create(planet, place, count, seed));
        return [.. found.OfType<WreckCrash>()];
    }

    private static WreckCrash? Create(ReferencePlanet planet, int place, int count, ulong worldSeed)
    {
        var radius = planet.Descriptor.RadiusMeters;
        var random = new OutpostRandom(worldSeed ^ (ulong)place * 0x9E3779B97F4A7C15UL);
        var x = (2 * place + 1) / (double)count - 1;
        var ring = Math.Sqrt(1 - x * x);
        var (sine, cosine) = Math.SinCos(place * GoldenAngle + (worldSeed >> 11) * (Math.Tau / (1UL << 53)));
        var (middle, east, north) = Axes(new(x, ring * cosine, ring * sine));
        var turn = Share(ref random) * Math.Tau;
        var capsule = random.Next(5) < 2;
        var (speed, size, flat) = (Share(ref random), Share(ref random), Share(ref random));
        var crater = capsule ? 16 + 3 * size : 18 + 8 * size;
        var depth = capsule ? 2 + 1.5 * speed : 3 + 2 * speed + size;
        var trail = capsule ? 18 + 14 * flat : 30 + 36 * flat * (.5 + .5 * speed);
        for (var step = 0; step < SearchPlaces; step++)
        {
            (sine, cosine) = Math.SinCos(turn + step * GoldenAngle);
            var away = SearchStep * Math.Sqrt(step) / radius;
            var (up, right, forward) = Axes(ConstructionMath.Normalize(Mix(Mix(middle, 1, east, cosine * away), 1, north, sine * away)));
            (sine, cosine) = Math.SinCos(Share(ref random) * Math.Tau);
            var crash = new WreckCrash(OutpostSites.PlacesOf(radius) + place, up, Mix(right, cosine, forward, sine), capsule, speed, crater,
                depth, trail, random.Next());
            if (crash.Fits(planet))
                return crash;
        }
        return null;

        static double Share(ref OutpostRandom random) => (random.Next() >> 11) * (1d / (1UL << 53));
    }

    /// <summary>Whether the ground is dry, without a cliff and not much steeper than a meadow where the crash leaves marks.</summary>
    private bool Fits(ReferencePlanet planet)
    {
        var (low, high) = (double.MaxValue, double.MinValue);
        // From the middle outwards, because most places lie in the sea.
        foreach (var along in (ReadOnlySpan<double>)[0, 1, -1, 2])
            foreach (var aside in (ReadOnlySpan<double>)[0, 1, -1])
            {
                var place = Place(planet.Descriptor.RadiusMeters, along < 0 ? -Trail - TrailRadius : along * (Radius + 8), aside * (Radius + 8));
                var height = planet.DistantHeight(place);
                if (height - (planet.WaterLevel(place) ?? double.MinValue) < LowestAboveWater + Depth)
                    return false;
                (low, high) = (Math.Min(low, height), Math.Max(high, height));
                if (high - low > MaximumRise)
                    return false;
            }
        return true;
    }

    /// <summary>A place at the reference radius.</summary>
    /// <param name="along">Metres from the impact in the direction of the flight.</param>
    internal PlanetVector Place(double radius, double along, double aside)
    {
        var side = ConstructionMath.Cross(Heading, Up);
        return ConstructionMath.Scale(ConstructionMath.Normalize(Mix(Mix(Up, radius, Heading, along), 1, side, aside)), radius);
    }

    /// <summary>The marks in the ground: a trail that becomes deeper, and the crater at its end.</summary>
    /// <remarks>A save compares the digest of every bit of these values. The last bits of a sine differ between processors, so
    /// everything is rounded to 1/1024 m.</remarks>
    public ImmutableArray<PlanetShape> Shapes(uint first, double radius)
    {
        var crash = this;
        return
        [
            PlanetShape.Crater(first, On(-Trail), On(-.6 * Radius), TrailRadius, Round(IsCapsule ? 1.2 : 1.8), .5),
            PlanetShape.Crater(first + 1, On(-.3 * Radius), On(.2 * Radius), Round(Radius), Round(Depth), Round(.35 * Depth)),
        ];

        PlanetVector On(double along) => Rounded(crash.Place(radius, along, 0));

        static PlanetVector Rounded(PlanetVector place) => new(Round(place.X), Round(place.Y), Round(place.Z));

        static double Round(double value) => Math.Round(value * 1024) / 1024;
    }

    /// <summary>How much the fire and the impact left at a place: 1 in the crater and on the trail, 0 where nothing is left of it.</summary>
    internal double Scorch(PlanetVector place, double radius)
    {
        var flat = ConstructionMath.Scale(place, radius / ConstructionMath.Length(place));
        var (along, aside) = (ConstructionMath.Dot(flat, Heading), ConstructionMath.Dot(flat, ConstructionMath.Cross(Heading, Up)));
        // The ring around a crater reaches farther ahead, where the fire went.
        var ahead = along > 0 ? along / 1.35 : Math.Min(0, along + Trail);
        var width = along > 0 ? Radius : TrailRadius + (Radius - TrailRadius) * Math.Clamp(1 + along / Trail, 0, 1);
        var away = Math.Sqrt(ahead * ahead + aside * aside) / width;
        if (away >= 2.2)
            return 0;
        // Flames and thrown earth reached farther in some directions.
        away += .22 * Math.Sin(along * .31 + aside * .17) * Math.Sin(aside * .37 - along * .11) * Math.Min(1, away);
        var share = Math.Clamp((1.9 - away) / 1.2, 0, 1);
        return share * share * (3 - 2 * share);
    }

    private static (PlanetVector Up, PlanetVector East, PlanetVector North) Axes(PlanetVector up)
    {
        var seed = Math.Abs(up.X) < .7 ? new PlanetVector(1, 0, 0) : new PlanetVector(0, 1, 0);
        var east = ConstructionMath.Normalize(ConstructionMath.Cross(seed, up));
        return (up, east, ConstructionMath.Cross(up, east));
    }

    private static PlanetVector Mix(PlanetVector a, double x, PlanetVector b, double y) => new(a.X * x + b.X * y, a.Y * x + b.Y * y, a.Z * x + b.Z * y);
}

/// <summary>Finds the crash around a place among those of the whole planet. Every vertex of the ground and every plant asks, so this
/// allocates nothing.</summary>
internal sealed class WreckMap
{
    private const double Edge = 256;
    private readonly double _radius;
    private readonly ImmutableArray<WreckCrash> _crashes;
    private readonly int _half, _edge;
    // Two places per cell, each one more than its index. A table answers much faster than a dictionary, and most answers are no.
    private readonly (ushort First, ushort Second)[] _cells;

    internal WreckMap(ImmutableArray<WreckCrash> crashes, double radius)
    {
        (_crashes, _radius) = (crashes, radius);
        const double reach = WreckCrash.ClearanceMeters;
        _half = (int)Math.Ceiling((radius + reach) / Edge) + 1;
        _edge = 2 * _half;
        _cells = new (ushort, ushort)[_edge * _edge * _edge];
        for (var index = 0; index < crashes.Length; index++)
        {
            var middle = ConstructionMath.Scale(crashes[index].Up, radius);
            for (var z = Cell(middle.Z - reach); z <= Cell(middle.Z + reach); z++)
                for (var y = Cell(middle.Y - reach); y <= Cell(middle.Y + reach); y++)
                    for (var x = Cell(middle.X - reach); x <= Cell(middle.X + reach); x++)
                    {
                        ref var cell = ref _cells[Place(x, y, z)];
                        // No three places are this close together.
                        cell = cell.First == 0 ? ((ushort)(index + 1), (ushort)0) : (cell.First, (ushort)(index + 1));
                    }
        }
    }

    /// <summary>The crash whose impact is closer than <see cref="WreckCrash.ClearanceMeters"/>, or null.</summary>
    internal WreckCrash? Find(PlanetVector place) => FindIndex(place) is >= 0 and var index ? _crashes[index] : null;

    /// <summary>The same as a place in the list of crashes, or -1.</summary>
    internal int FindIndex(PlanetVector place)
    {
        var flat = ConstructionMath.Scale(place, _radius / ConstructionMath.Length(place));
        var near = _cells[Place(Cell(flat.X), Cell(flat.Y), Cell(flat.Z))];
        if (near.First == 0)
            return -1;
        var (first, second) = (Away(near.First), near.Second == 0 ? double.MaxValue : Away(near.Second));
        return Math.Min(first, second) >= WreckCrash.ClearanceMeters ? -1 : (first <= second ? near.First : near.Second) - 1;

        double Away(ushort entry) => ConstructionMath.Length(ConstructionMath.Subtract(ConstructionMath.Scale(_crashes[entry - 1].Up, _radius), flat));
    }

    private int Place(int x, int y, int z) => ((z + _half) * _edge + y + _half) * _edge + x + _half;

    private static int Cell(double value) => (int)Math.Floor(value / Edge);
}
