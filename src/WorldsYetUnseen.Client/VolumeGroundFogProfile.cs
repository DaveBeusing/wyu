using System.Numerics;
using Groundwork.Rendering;
using Groundwork.Rendering.Optics;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

// Optional north-chart visual proxy. Every cell still needs engine-issued mesh
// coverage; the request never expands the terrain plan or requests terrain.
internal static class VolumeGroundFogProfile
{
    internal static bool TryFootprint(PlanetVector position, double radius, out NorthGroundFogFootprint footprint)
    {
        footprint = default;
        if (!ValidPosition(position, radius) || position.Y <= radius * .5) return false;
        double u = position.X / position.Y, v = position.Z / position.Y;
        // Binary endpoints remain exact in the native constant codec. The field
        // follows the staged local interest, not subsequent weather/camera updates.
        double cu = Math.Floor(u * 1024) / 1024, cv = Math.Floor(v * 1024) / 1024;
        const double half = 2d / 1024;
        if (cu - half < -1 || cu + half > 1 || cv - half < -1 || cv + half > 1) return false;
        double radial = Math.Sqrt(position.X * position.X + position.Y * position.Y + position.Z * position.Z);
        footprint = new(cu - half, cu + half, cv - half, cv + half, Math.Max(1, radial - 8));
        return true;
    }

    internal static bool TryApply(RenderSky sky, PlanetVector position, ulong tick, double fraction,
        ReferenceWeather weather, out RenderSky result, bool? fogOverride = null)
    {
        result = sky;
        if (!VolumeCloudProfile.ValidSky(sky) || !ValidPosition(position, sky.PlanetRadiusMeters) ||
            !VolumeCloudProfile.TryNormalizePresentationClock(tick, fraction, out var weatherTick, out var weatherFraction) ||
            sky.Optical is not { VolumeSky: true, VolumeForeground: true }) return false;
        if (fogOverride == false)
        {
            result = sky with { GroundFog = null };
            return true;
        }
        var biome = weather.EvaluateCloudBiome(position);
        float cloudiness = (float)weather.EvaluateCloudiness(position, weatherTick, weatherFraction);
        float highland = biome.Highland / 255f;
        // Match the actual presented lighting, including a presentation-only
        // night override, while regional weather keeps the saved-world clock.
        var sun = Vector3.Normalize(sky.SunDirection);
        float daylight = Math.Clamp(Vector3.Dot(Vector3.Normalize(sky.EyeMeters), sun) * 2 + .3f, 0, 1);
        // Existing regional weather/biome and saved clock supply the recipe.
        // Native heights are upper geometric proxies, not exact terrain heights
        // or a conservative bound on physical fog density.
        var fog = new GroundFogProfile(highland > .5f ? GroundFogShape.MountainHaze : GroundFogShape.ValleyMist,
            -24, 96, 12 + 20 * highland, fogOverride == true ? .9f : cloudiness * (.25f + .5f * biome.Meadow / 255f),
            new Vector3(.012f), new Vector3(.001f + .012f * daylight, .002f + .014f * daylight, .004f + .018f * daylight));
        if (!fog.IsValid(sky.PlanetRadiusMeters)) return false;
        result = sky with { GroundFog = fog };
        return true;
    }

    private static bool ValidPosition(PlanetVector p, double radius) => double.IsFinite(radius) && radius is >= 1 and <= 1e9 &&
        double.IsFinite(p.X) && double.IsFinite(p.Y) && double.IsFinite(p.Z) &&
        Math.Abs(p.X) <= 2 * radius && Math.Abs(p.Y) <= 2 * radius && Math.Abs(p.Z) <= 2 * radius &&
        (p.X != 0 || p.Y != 0 || p.Z != 0);
}
