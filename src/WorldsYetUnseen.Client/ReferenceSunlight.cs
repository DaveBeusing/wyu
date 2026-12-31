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

    private static bool IsEnabled(string? mode) => mode != "off";

    // The legacy globe has vertex colors but no normals. Approximate its tint using the local radial normal.
    internal static Vector4 GlobeTint(PlanetVector position, RenderSunlight sun)
    {
        var up = Vector3.Normalize(ProceduralGlobe.Float(position));
        var light = sun.Ambient + Math.Max(0, Vector3.Dot(up, sun.Direction)) * sun.Direct;
        return new(light, 1);
    }

    /// <summary>The same light over that globe. Only its water has normals, so it brings the sunlight itself.</summary>
    internal static VolumeCamera OnGlobe(VolumeCamera camera, RenderSunlight sun) => camera with
    {
        Tint = GlobeTint(camera.Position, sun),
        Water = camera.Water is { } water ? water with { Sunlight = sun } : null,
    };

    internal static VolumeCamera Apply(VolumeCamera camera, ulong tick, double fraction, bool orbitDemo = false)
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
        };
    }

    internal static void Verify()
    {
        if (!IsEnabled(null) || !IsEnabled("") || !IsEnabled("on") || IsEnabled("off"))
            throw new InvalidOperationException("Sunlight and terrain shadows must be on unless WYU_WP15=off.");
        var sun = new RenderSunlight(Vector3.UnitY, new(0.6f), new(0.3f));
        if (Vector4.Distance(GlobeTint(new(0, 10, 0), sun), new(0.9f, 0.9f, 0.9f, 1)) > 1e-5f ||
            Vector4.Distance(GlobeTint(new(10, 0, 0), sun), new(0.3f, 0.3f, 0.3f, 1)) > 1e-5f)
            throw new InvalidOperationException("The globe must match level terrain under the same sunlight.");
    }
}
