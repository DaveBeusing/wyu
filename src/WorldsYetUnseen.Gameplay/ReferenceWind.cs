using System.Numerics;
using Groundwork.Voxels;
using static WorldsYetUnseen.Gameplay.ConstructionMath;

namespace WorldsYetUnseen.Gameplay;

/// <summary>Wind at one place and time.</summary>
/// <param name="Direction">Unit vector along the ground that points where the wind blows to.</param>
/// <param name="Strength">From 0 in calm air to 1 in a storm. Gusts take up to three quarters of it away.</param>
public readonly record struct PlaceWind(Vector3 Direction, float Strength);

/// <summary>Wind from the weather that already forms the clouds. It adds no state: the same place and tick always give the
/// same wind. It only changes what the player sees and hears.</summary>
public sealed class ReferenceWind(ReferencePlanet planet)
{
    public const string RecipeId = "wyu.wind.v1";
    /// <summary>Gusts always cross the ground at this speed. Only their strength follows the weather, so they never jump.</summary>
    public const double GustMetersPerSecond = 8;
    // The world vision asks for a new regional target every two to five minutes.
    private const ulong TargetTicks = 3 * 3_600;
    private const double TargetMeters = 1_500, ReliefMeters = 150;
    private readonly ReferenceBiomes _biomes = new(planet);
    private readonly ReferenceGroves _groves = new(planet.Descriptor.Seed, planet.Descriptor.RadiusMeters);
    private readonly Vector3 _axis = ReferenceCloudWeather.WindAxis(planet.Descriptor.Seed);

    /// <summary>How far the air has moved since the start of the weather clock. Together with <see cref="Gust"/> it places the gusts.</summary>
    public PlanetVector Travel(ulong tick, double fraction = 0)
    {
        var meters = GustMetersPerSecond * (tick / 60d + fraction / 60);
        return new(_axis.X * meters, _axis.Y * meters, _axis.Z * meters);
    }

    /// <param name="cloudiness">Of the slow weather at this place, as the clouds and the rain read it.</param>
    public PlaceWind Evaluate(PlanetVector place, ulong tick, float cloudiness)
    {
        if (cloudiness is not (>= 0 and <= 1))
            throw new ArgumentOutOfRangeException(nameof(cloudiness));
        var up = Scale(place, 1 / Length(place));
        // The clouds move along one axis. Where it points into the sky or the ground, no wind is left.
        var axis = new PlanetVector(_axis.X, _axis.Y, _axis.Z);
        var along = Subtract(axis, Scale(up, Dot(axis, up)));
        var level = Length(along);
        var direction = level > 1e-3 ? Scale(along, 1 / level) : Normalize(Cross(up, Math.Abs(up.Y) < .9 ? new(0, 1, 0) : new(1, 0, 0)));

        // Clouds thicken before it rains, so the wind rises ahead of the first drops and is strongest in a thunderstorm.
        var front = Smooth((cloudiness - .5f) / .3f);
        var breeze = .06f + .34f * Breeze(up, tick);
        // The air lies still while the mist of the morning stands.
        var sun = ReferenceWeather.SunDirection(tick);
        var later = ReferenceWeather.SunDirection(tick + ReferenceGroundMist.QuarterDayTicks);
        breeze *= 1 - .85f * ReferenceGroundMist.DawnShare(Against(sun), Against(later));
        var strength = (breeze + (1 - breeze) * .9f * front) * Smooth((float)(level / .4)) * Exposure(up);
        return new(new((float)direction.X, (float)direction.Y, (float)direction.Z), Math.Clamp(strength, 0, 1));

        float Against(Vector3 light) => Math.Clamp((float)(light.X * up.X + light.Y * up.Y + light.Z * up.Z), -1, 1);
    }

    /// <summary>Share of the strength that a gust lets through at a place, from a quarter to all of it. Four waves of 47 to 113 m
    /// move with the air. The engine bends the plants with the same waves.</summary>
    public static float Gust(PlanetVector place, PlanetVector travel)
    {
        var air = Subtract(place, travel);
        var sum = Wave(.012284 * (air.X + air.Y + air.Z)) + Wave(.0094647 * (-air.X + air.Y - air.Z)) +
            Wave(.0069560 * (-air.X - air.Y + air.Z)) + Wave(.0051093 * (air.X - air.Y - air.Z));
        return .25f + .75f * Math.Clamp(.5f + .25f * sum, 0, 1);

        static float Wave(double phase)
        {
            var part = MathF.Abs((float)(2 * (phase - Math.Floor(phase)) - 1));
            return part * part * (6 - 4 * part) - 1;
        }
    }

    // Summits stand in the wind and valleys out of it. Trees around a place keep half of it off.
    private float Exposure(PlanetVector up)
    {
        var radius = planet.Descriptor.RadiusMeters;
        var ground = Scale(up, radius);
        var side = Normalize(Cross(up, Math.Abs(up.Y) < .9 ? new(0, 1, 0) : new(1, 0, 0)));
        var other = Cross(up, side);
        var height = Height(ground);
        var around = (Height(Aside(side, ReliefMeters)) + Height(Aside(side, -ReliefMeters)) + Height(Aside(other, ReliefMeters)) + Height(Aside(other, -ReliefMeters))) / 4;
        var relief = 1 + .35f * Math.Clamp((float)(height - around) / 30, -1, 1);
        // Woods begin a few metres above the sea.
        var beach = planet.HasSea ? Smooth((float)height / 5) : 1;
        if (beach <= 0)
            return relief;
        var trees = ReferencePlants.TreeShare(_biomes.Climate(Scale(up, radius + height)).Weights);
        return relief * (1 - .5f * beach * (float)(trees * _groves.Density(ground, trees)));

        PlanetVector Aside(PlanetVector direction, double meters) => Subtract(ground, Scale(direction, meters));
        double Height(PlanetVector place) => Math.Max(0, planet.DistantHeight(Scale(place, radius / Length(place))));
    }

    // Random targets from 0 to 1 in space and time, with smooth ways between them.
    private float Breeze(PlanetVector up, ulong tick)
    {
        var scale = planet.Descriptor.RadiusMeters / TargetMeters;
        var (x, y, z) = (up.X * scale, up.Y * scale, up.Z * scale);
        var (x0, y0, z0, t0) = ((long)Math.Floor(x), (long)Math.Floor(y), (long)Math.Floor(z), tick / TargetTicks);
        Span<float> part = [Smooth((float)(x - x0)), Smooth((float)(y - y0)), Smooth((float)(z - z0)), Smooth(tick % TargetTicks / (float)TargetTicks)];
        var sum = 0f;
        for (var corner = 0; corner < 16; corner++)
        {
            var weight = 1f;
            for (var axis = 0; axis < 4; axis++)
                weight *= (corner >> axis & 1) == 1 ? part[axis] : 1 - part[axis];
            var hash = Mix(Mix(Mix(Mix(planet.Descriptor.Seed ^ 0x77696e64UL ^ (ulong)(x0 + (corner & 1))) ^ (ulong)(y0 + (corner >> 1 & 1))) ^
                (ulong)(z0 + (corner >> 2 & 1))) ^ (t0 + (ulong)(corner >> 3)));
            sum += weight * ((hash >> 40) / 16_777_216f);
        }
        return sum;
    }

    private static ulong Mix(ulong value) => ReferenceGroves.Mix(value);
    private static float Smooth(float value) { float t = Math.Clamp(value, 0, 1); return t * t * (3 - 2 * t); }
}
