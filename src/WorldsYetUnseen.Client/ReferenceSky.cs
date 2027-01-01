using System.Numerics;
using Groundwork.Rendering;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

internal static class ReferenceSky
{
    internal static string Profile => ReferenceNightSky.Enabled ? ReferenceNightSky.ProfileId : ReferenceDaylight.PreviewEnabled
        ? "wyu.far-horizon.atmosphere.v2" : "wyu.far-horizon.atmosphere.v1";
    internal static readonly bool Enabled = Environment.GetEnvironmentVariable("WYU_PACKAGE_G") != "off";

    // The air of the reference planet in metres and inverse metres. Sunlight on the ground uses the same values.
    internal const float ReferenceRadius = ReferencePlanet.RadiusMeters, AirMeters = 112, RayleighMeters = 40, AerosolMeters = 14;
    internal const float AerosolLoss = 0.0024f;
    internal static readonly Vector3 RayleighLoss = new(0.0014f, 0.003f, 0.006f);

    /// <summary>Whether this air was made for mountains of several hundred metres. Clouds and aurora then lie higher.</summary>
    internal static bool HasHighMountains(RenderSky sky) => sky.AtmosphereRadiusMeters > 1.1f * sky.PlanetRadiusMeters;

    internal static RenderSky Create(PlanetVector eye, Vector3 forward, Vector3 up, float fov,
        ulong seed, ulong tick, double fraction, float haze, Vector3? sunDirection = null, bool orbitDemo = false,
        double radius = ReferencePlanet.RadiusMeters, double? air = null)
    {
        // Twice the radius with twice the height of the air and half its density shows the same sky. Higher air, for higher
        // mountains, keeps the sky above and lets the eye see farther along the ground.
        var size = (float)(air ?? radius / ReferencePlanet.RadiusMeters);
        var right = Vector3.Normalize(Vector3.Cross(forward, up));
        var sun = sunDirection ?? ReferenceWeather.SunDirection(tick, fraction);
        var rayleigh = Evening(size, radius, eye, sun) / size;
        var aerosol = ReferenceDaylight.PreviewEnabled ? 1 + 0.35f * Math.Clamp(haze, 0, 1) : 1;
        var sky = new RenderSky(ProceduralGlobe.Float(eye), Vector3.Normalize(forward),
            Vector3.Normalize(Vector3.Cross(right, forward)), fov,
            (float)radius, (float)radius + AirMeters * size, RayleighMeters * size, AerosolMeters * size,
            new Vector3(0.0012f, 0.0026f, 0.005f) * rayleigh, new(0.002f * aerosol / size),
            RayleighLoss * rayleigh, new(AerosolLoss * aerosol / size),
            sun, 16, 0.009f,
            unchecked((uint)seed ^ (uint)(seed >> 32)))
        { Celestial = null };
        return ReferenceNightSky.Enabled
            ? sky with { Celestial = ReferenceNightSky.CreateVisible(sky, tick, fraction, orbitDemo) }
            : sky;
    }

    // The light of a low sun crosses high air on a short way for its height, so the evening would stay blue. More air while
    // the sun is low brings back its red. Twice as much would turn the sky above brown. The blue of the day does not change.
    private static float Evening(float size, double radius, PlanetVector eye, Vector3 sun)
    {
        if (size <= radius / ReferencePlanet.RadiusMeters)
            return 1;
        var t = Math.Clamp(Vector3.Dot(Vector3.Normalize(ProceduralGlobe.Float(eye)), Vector3.Normalize(sun)) / .35f, 0, 1);
        return 1.7f - .7f * t * t * (3 - 2 * t);
    }
}
