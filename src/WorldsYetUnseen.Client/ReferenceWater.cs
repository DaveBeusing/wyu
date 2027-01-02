using System.Numerics;
using System.Runtime.CompilerServices;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

/// <summary>Light, color and wind of the sea for one frame. Every value follows from the place, the clock and the sky of
/// that frame, so a walk, a flight and an orbit over one place show the same water.</summary>
internal static class ReferenceWater
{
    private const int SkySteps = 10;
    private static readonly ConditionalWeakTable<ReferencePlanet, RenderIce> Ice = new();
    // Moonless nights keep a trace of light, as the ground does.
    private static readonly Vector3 NightSky = new(.0025f, .0035f, .0065f);
    // Warm water is clear and turquoise. Cold water holds more life, so it is greener and darker.
    private static readonly Vector3 WarmLoss = new(.32f, .052f, .036f), ColdLoss = new(.46f, .10f, .095f);
    private static readonly Vector3 WarmDeep = new(.004f, .062f, .105f), ColdDeep = new(.006f, .034f, .046f);

    /// <param name="cloudiness">From 0 to 1. Clouds hide the blue sky from the reflection and come with wind.</param>
    /// <param name="ticks">Fixed steps of the world, which stand still in a pause.</param>
    /// <param name="waves">Waves with height, and sunlight that they gather on the seabed. Without them the sea is a smooth sphere,
    /// which costs less.</param>
    internal static RenderWater Create(ReferencePlanet planet, PlanetVector eye, RenderSky sky, float cloudiness, ulong ticks, double fraction,
        bool waves = false)
    {
        var radius = planet.Descriptor.RadiusMeters;
        var up = Unit(eye);
        // High above, a whole ocean is in view and no single climate colors it.
        var height = (float)(Length(eye) - radius);
        var near = 1 - Smooth((height - 40) / 240);
        var warmth = Smooth((float)((planet.Climate!.Evaluate(Scale(up, radius)).Temperature - 2) / 20));
        warmth = .65f + (warmth - .65f) * near;

        var vertical = ProceduralGlobe.Float(up);
        var zenith = Radiance(sky, vertical, vertical);
        // The reflection has one color for all directions. The mean of the roots keeps an evening sun from lighting the whole sea.
        // Counted from the sun, both halves of the sky are the same, and no place or hour changes the directions in one step.
        var sun = Vector3.Normalize(sky.SunDirection);
        var level = sun - vertical * Vector3.Dot(sun, vertical);
        if (level.LengthSquared() < 1e-8f)
            level = Vector3.Cross(vertical, MathF.Abs(vertical.Y) < .9f ? Vector3.UnitY : Vector3.UnitX);
        var toward = Vector3.Normalize(level);
        var side = Vector3.Cross(vertical, toward);
        const float far = .9238795f, close = .3826834f;
        var mean = .25f * (Low(far * toward + close * side) + Low(close * toward + far * side) +
            Low(close * side - far * toward) + Low(far * side - close * toward));
        var horizon = mean * mean;

        // A cloud cover shows its gray underside.
        var cover = .85f * Math.Clamp(cloudiness, 0, 1);
        var gray = new Vector3(.8f * Luminance(horizon));
        zenith = Vector3.Lerp(zenith, gray, cover) + NightSky;
        horizon = Vector3.Lerp(horizon, gray, .7f * cover) + NightSky;

        // Deep water sends back a part of the light that falls into it. A low sun mostly glances off.
        var elevation = Vector3.Dot(vertical, sun);
        var daylight = .003f + Smooth((elevation + .12f) / .62f) * (1 - .4f * cover);
        return new(radius, new(eye.X, eye.Y, eye.Z), Math.Min(ticks / 60d + fraction / 60, RenderWater.MaximumSeconds),
            .16f + .55f * Math.Clamp(cloudiness, 0, 1), Vector3.Lerp(ColdLoss, WarmLoss, warmth),
            daylight * Vector3.Lerp(ColdDeep, WarmDeep, warmth), zenith, horizon)
        {
            Ice = Ice.GetValue(planet, CreateIce),
            Simple = !waves,
            SeabedLight = waves,
            // Waves and clouds run the same way.
            WindDirection = waves ? ReferenceCloudWeather.WindAxis(planet.Descriptor.Seed) : default,
        };

        Vector3 Low(Vector3 direction) => Vector3.SquareRoot(Radiance(sky, vertical, Vector3.Normalize(direction + .08f * vertical)));
    }

    // The yearly climate fixes the ice edge; neither camera height nor the clock can move it.
    private static RenderIce CreateIce(ReferencePlanet planet)
    {
        PropPoint axis = new(1, 0, 0);
        Span<float> first = stackalloc float[RenderIce.Longitudes];
        Span<float> second = stackalloc float[RenderIce.Longitudes];
        for (var longitude = 0; longitude < RenderIce.Longitudes; longitude++)
        {
            first[longitude] = Edge(longitude, 1);
            second[longitude] = Edge(longitude, -1);
        }
        return new(axis, first, second, .04f);

        float Edge(int longitude, int pole)
        {
            double low = 0, high = 1;
            for (var step = 0; step < 12; step++)
            {
                var middle = (low + high) / 2;
                var direction = RenderIce.Direction(axis, longitude, pole * middle);
                var place = new PlanetVector(direction.X * planet.Descriptor.RadiusMeters,
                    direction.Y * planet.Descriptor.RadiusMeters, direction.Z * planet.Descriptor.RadiusMeters);
                if (planet.Climate!.Evaluate(place).Temperature > -2)
                    low = middle;
                else
                    high = middle;
            }
            return (float)high;
        }
    }

    /// <summary>Light of the clear sky along one direction from the sea level below the eye. The same integral as the sky pass
    /// of the engine, with fewer steps.</summary>
    internal static Vector3 Radiance(RenderSky sky, Vector3 up, Vector3 direction)
    {
        float inner = sky.PlanetRadiusMeters, outer = sky.AtmosphereRadiusMeters;
        var origin = up * (inner + 1);
        var sun = Vector3.Normalize(sky.SunDirection);
        var step = Exit(origin, direction, outer) / SkySteps;
        var mu = Vector3.Dot(direction, sun);
        var rayleigh = .0596831f * (1 + mu * mu);
        var spread = MathF.Max(1.64f - 1.6f * mu, .04f);
        var aerosol = .0286479f / MathF.Sqrt(spread * spread * spread);
        var depth = Vector2.Zero;
        var light = Vector3.Zero;
        for (var index = 0; index < SkySteps; index++)
        {
            var place = origin + direction * ((index + .5f) * step);
            var distance = place.Length();
            var along = Vector3.Dot(place, sun);
            var density = Density(distance) * step;
            var elevation = (along + MathF.Sqrt(MathF.Max((distance - inner) * (distance + inner), 0))) / distance;
            var disk = MathF.Max(sky.SunAngularRadius, .0001f);
            var visible = Smooth((elevation + disk) / (2 * disk));
            if (visible > 0)
                light += visible * Transmission(depth + .5f * density + SolarDepth(place)) *
                    (density.X * rayleigh * sky.RayleighScattering + density.Y * aerosol * sky.AerosolScattering);
            depth += density;
        }
        return light * sky.SunRadiance;

        Vector2 Density(float distance)
        {
            var height = MathF.Max(distance - inner, 0);
            return new(MathF.Exp(-height / sky.RayleighHeightMeters), MathF.Exp(-height / sky.AerosolHeightMeters));
        }

        Vector2 SolarDepth(Vector3 place)
        {
            ReadOnlySpan<float> nodes = [.0694318442f, .3300094782f, .6699905218f, .9305681558f];
            ReadOnlySpan<float> weights = [.1739274226f, .3260725774f, .3260725774f, .1739274226f];
            var length = Exit(place, sun, outer);
            var sum = Vector2.Zero;
            for (var node = 0; node < nodes.Length; node++)
                sum += Density((place + sun * (nodes[node] * length)).Length()) * (weights[node] * length);
            return sum;
        }

        Vector3 Transmission(Vector2 loss)
        {
            var sum = loss.X * sky.RayleighExtinction + loss.Y * sky.AerosolExtinction;
            return new(MathF.Exp(-sum.X), MathF.Exp(-sum.Y), MathF.Exp(-sum.Z));
        }
    }

    private static float Exit(Vector3 origin, Vector3 direction, float radius)
    {
        var along = Vector3.Dot(origin, direction);
        var length = origin.Length();
        return MathF.Sqrt(MathF.Max(along * along + (radius - length) * (radius + length), 0)) - along;
    }

    private static float Luminance(Vector3 color) => Vector3.Dot(color, new(.2126f, .7152f, .0722f));

    private static float Smooth(float t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * (3 - 2 * t);
    }
}

internal sealed partial class VolumeExploration
{
    // Without hills, only the terrain window holds the water of a lake.
    private const double WindowLakeMeters = 40, WindowLakeRefreshMeters = 8;
    private (PlanetDistantTerrain? Hills, PlanetVector Place, RenderLakes? Lakes)? _visibleLakes;
    private readonly ReferenceShore _shore = new();

    /// <summary>The sea and the lakes of a world that has them, or null. The menu can switch it off, which shows its dry floor.</summary>
    private RenderWater? VisibleWater(in VolumeCamera camera, (ulong Tick, double Fraction) clock)
    {
        if (cave is not null || reference is not { HasSea: true } || !AudioSettings.Sea || camera.Sky is not { } sky)
            return null;
        if (!VolumeCloudProfile.TryNormalizePresentationClock(clock.Tick, clock.Fraction, out var tick, out var fraction))
            throw new ArgumentOutOfRangeException(nameof(clock));
        clock = (tick, fraction);
        // The clouds of the sky, whose clock is slower than that of the regional weather.
        var cloudiness = _opticalWeather is null ? 0 : (float)ReferenceCloudWeather.EvaluateCloudiness(_opticalWeather,
            WeatherPosition(camera.Position, _flightPad), clock.Tick, clock.Fraction);
        return ReferenceWater.Create(planet, camera.Position, sky, cloudiness, clock.Tick, clock.Fraction,
            AudioSettings.SeaWaves) with
        {
            Lakes = VisibleLakes(reference, camera.Position),
            Shore = AudioSettings.SeaWaves ? _shore.Around(reference, camera.Position) : null,
            Sunlight = camera.Sunlight ?? ReferenceSunlight.Apply(camera, clock.Tick, clock.Fraction).Sunlight,
        };
    }

    /// <summary>Only lakes whose whole shore lies on drawn hills. The globe behind them is so coarse that lakes would hang over it.</summary>
    private RenderLakes? VisibleLakes(ReferencePlanet world, PlanetVector eye)
    {
        var hills = DrawsDistantTerrain ? _distantTerrain : null;
        var place = Scale(Unit(eye), world.Descriptor.RadiusMeters);
        if (_visibleLakes is { } known && known.Hills == hills &&
            (hills is not null || Length(Subtract(place, known.Place)) < WindowLakeRefreshMeters))
            return known.Lakes;
        Span<PlanetLake> found = stackalloc PlanetLake[RenderLakes.Maximum];
        var count = hills is not null ? FindDrawnLakes(world, hills, found) : world.FindLakes(place, WindowLakeMeters, found);
        Span<RenderLake> lakes = stackalloc RenderLake[RenderLakes.Maximum];
        for (var index = 0; index < count; index++)
        {
            var lake = found[index];
            var surface = Scale(new(lake.X, lake.Y, lake.Z), world.Descriptor.RadiusMeters + lake.LevelCells);
            lakes[index] = new(new(lake.X, lake.Y, lake.Z), lake.LevelCells, lake.RadiusCells)
            {
                Ice = (float)world.Climate!.Evaluate(surface).Snow,
            };
        }
        var result = count == 0 ? null : new RenderLakes(lakes[..count]);
        _visibleLakes = (hills, place, result);
        return result;
    }

    internal static int FindDrawnLakes(ReferencePlanet world, PlanetDistantTerrain hills, Span<PlanetLake> lakes)
    {
        var low = hills.Minimum.Vertex(0, 0, 0);
        var half = hills.Width * PlanetDescriptor.BrickEdge / 2d;
        var middle = Unit(new(low.X + half, low.Y + half, low.Z + half));
        var radius = world.Descriptor.RadiusMeters;
        // The range counts on a plane that touches the planet in the middle of the window.
        var covered = Math.Atan((hills.RangeMeters - ProceduralGlobe.HillsEdgeMeters) / radius);
        var count = 0;
        foreach (var lake in lakes[..world.FindLakes(Scale(middle, radius), hills.RangeMeters, lakes)])
            if (Math.Acos(Math.Min(1, Dot(middle, new(lake.X, lake.Y, lake.Z)))) + lake.RadiusCells / radius <= covered)
                lakes[count++] = lake;
        return count;
    }
}
