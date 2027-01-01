using System.Numerics;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

internal static class ReferenceSunlight
{
    // On by default. WYU_WP15=off keeps the previous uniform daylight without terrain shadows.
    internal static bool Enabled { get; } = IsEnabled(Environment.GetEnvironmentVariable("WYU_WP15"));

    /// <summary>Fine structure on the ground and on cave walls. It needs the sunlight. WYU_TERRAIN_GRAIN=off leaves both smooth.</summary>
    internal static bool Grain { get; } = Enabled && IsEnabled(Environment.GetEnvironmentVariable("WYU_TERRAIN_GRAIN"));

    /// <summary>Warm sunlight and blue skylight instead of gray light. WYU_SUN_COLOR=off keeps the gray light.</summary>
    internal static bool Color { get; } = Enabled && IsEnabled(Environment.GetEnvironmentVariable("WYU_SUN_COLOR"));

    /// <summary>A sunlit and a shaded side on plants and rocks without maps. Without it they stay as bright at night as by day.
    /// WYU_PROP_SUNLIGHT=off turns it off.</summary>
    internal static bool Props { get; } = Enabled && IsEnabled(Environment.GetEnvironmentVariable("WYU_PROP_SUNLIGHT"));

    private static bool IsEnabled(string? mode) => mode != "off";

    // The legacy globe has vertex colors but no normals. Approximate its tint using the local radial normal.
    internal static Vector4 GlobeTint(PlanetVector position, RenderSunlight sun)
    {
        var up = Vector3.Normalize(ProceduralGlobe.Float(position));
        var light = sun.Ambient + Math.Max(0, Vector3.Dot(up, sun.Direction)) * sun.Direct;
        // A tint ends at one. One scale for all channels keeps the color of the light.
        return new(light / Math.Max(1, Math.Max(light.X, Math.Max(light.Y, light.Z))), 1);
    }

    /// <summary>Gives the globe the light of the near ground, with the shade of the clouds if that has it.</summary>
    /// <param name="near">The same camera after <see cref="Apply"/> and the picture effects.</param>
    internal static VolumeCamera OverGlobe(VolumeCamera camera, VolumeCamera near) => near.Sunlight is not { } sun ? camera : camera with
    {
        Tint = GlobeTint(camera.Position, sun),
        Water = near.Water,
        Image = near.Image,
        CloudShadows = near.CloudShadows is { } shade ? shade with { SunlightInColor = GlobeSunShare(camera.Position, sun) } : null,
    };

    // The tint holds sunlight and skylight in one color. Clouds may take only the first away.
    private static Vector3 GlobeSunShare(PlanetVector position, RenderSunlight sun)
    {
        var up = Vector3.Normalize(ProceduralGlobe.Float(position));
        var direct = Math.Max(0, Vector3.Dot(up, sun.Direction)) * sun.Direct;
        return Vector3.Clamp(direct / Vector3.Max(direct + sun.Ambient, new(1e-6f)), Vector3.Zero, Vector3.One);
    }

    internal static VolumeCamera Apply(VolumeCamera camera, ulong tick, double fraction, bool orbitDemo = false,
        bool propShadows = false)
    {
        var sun = camera.Sky?.SunDirection ??
            (orbitDemo ? OrbitDemoPreset.SunDirection(tick, fraction) : ReferenceWeather.SunDirection(tick, fraction));
        var up = Vector3.Normalize(ProceduralGlobe.Float(camera.Position));
        var elevation = Vector3.Dot(sun, up);
        RenderSunlight sunlight;
        if (ReferenceDaylight.PreviewEnabled)
        {
            var light = ReferenceDaylight.Evaluate(elevation);
            sunlight = new(sun, light.Direct, light.Ambient);
        }
        else if (Color && !orbitDemo)
        {
            var (direct, ambient) = SunlightColor.Evaluate(elevation);
            sunlight = new(sun, direct, ambient);
        }
        else
        {
            var horizon = Math.Clamp(elevation / 0.12f, 0, 1);
            var direct = 0.65f * camera.Tint.X * horizon * horizon * (3 - 2 * horizon);
            var ambient = camera.Tint.X - direct;
            sunlight = orbitDemo
                ? new(sun, direct * new Vector3(1f, 0.75f, 0.50f), ambient * new Vector3(0.72f, 0.85f, 1f))
                : new(sun, new(direct), new(ambient));
        }
        return camera with
        {
            Tint = Vector4.One,
            Sunlight = sunlight,
            TerrainShadows = sunlight.Direct.X > 0,
            PropShadows = propShadows && sunlight.Direct.X > 0,
            PropSunlight = Props,
            TerrainGrain = Grain,
        };
    }

    internal static void Verify()
    {
        if (!IsEnabled(null) || !IsEnabled("") || !IsEnabled("on") || IsEnabled("off"))
            throw new InvalidOperationException("Sunlight and terrain shadows must be on unless WYU_WP15=off.");
        SunlightColor.Verify();
        var sun = new RenderSunlight(Vector3.UnitY, new(0.6f), new(0.3f));
        if (Vector4.Distance(GlobeTint(new(0, 10, 0), sun), new(0.9f, 0.9f, 0.9f, 1)) > 1e-5f ||
            Vector4.Distance(GlobeTint(new(10, 0, 0), sun), new(0.3f, 0.3f, 0.3f, 1)) > 1e-5f)
            throw new InvalidOperationException("The globe must match level terrain under the same sunlight.");
        // In full shade the globe keeps exactly the skylight, as the near ground does.
        var eye = new PlanetVector(0, 10, 0);
        var globe = new VolumeCamera(default, eye, Vector3.UnitX, Vector3.UnitY, 1, 0.08f, 100, Vector4.One, Vector4.One);
        var near = globe with { Sunlight = sun, CloudShadows = new(Strength: 1) };
        if (OverGlobe(globe, near) is not { Sunlight: null, CloudShadows: { Strength: 1 } shade } shaded ||
            Vector3.Distance(new Vector3(shaded.Tint.X, shaded.Tint.Y, shaded.Tint.Z) * (Vector3.One - shade.SunlightInColor), sun.Ambient) > 1e-5f ||
            OverGlobe(globe, near with { CloudShadows = null }).CloudShadows is not null || OverGlobe(globe, globe) != globe ||
            OverGlobe(globe, near with { Sunlight = sun with { Direction = -Vector3.UnitY } }).CloudShadows!.Value.SunlightInColor != Vector3.Zero)
            throw new InvalidOperationException("Clouds must take only the sunlight from the globe.");
        // The renderer refuses a globe tint above one. That ended the flight when the sun was high.
        for (var step = -100; step <= 100; step++)
        {
            var elevation = step / 100f;
            var (direct, ambient) = SunlightColor.Evaluate(elevation);
            var light = new RenderSunlight(new(MathF.Sqrt(1 - elevation * elevation), elevation, 0), direct, ambient);
            // White clouds add up to the light of a clear sky again.
            var cloudy = globe with { Position = new(0, 4200, 0), Sunlight = light with { Ambient = ambient * 2 }, CloudShadows = new(Strength: 1) };
            if (!ProceduralGlobe.Frame(1, OverGlobe(globe with { Position = cloudy.Position }, cloudy)).IsValid)
                throw new InvalidOperationException($"The renderer refuses the globe under a sun at {elevation}.");
        }
    }
}
