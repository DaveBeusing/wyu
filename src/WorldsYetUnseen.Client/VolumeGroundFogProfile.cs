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
    // The lowest ground in the field may lie this far below the walker.
    private const double GroundBelowMeters = 24;
    private const float ExtinctionPerMeter = .04f;
    // The share of the sun that a closed sky takes, and what average ground sends back.
    private const float CloudShade = .8f, GroundReflectance = .25f;

    internal static bool TryFootprint(PlanetVector position, double radius, out NorthGroundFogFootprint footprint)
    {
        footprint = default;
        if (!ValidPosition(position, radius) || position.Y <= radius * .5) return false;
        double u = position.X / position.Y, v = position.Z / position.Y;
        // Binary endpoints remain exact in the native constant codec. The field
        // follows the staged local interest, not subsequent weather/camera updates.
        // The eighth keeps every cell side off u = 0 and v = 0. The mesh seams there lie exactly
        // on such a side, and the engine then has to reject both neighbouring cells.
        double cu = (Math.Floor(u * 1024) + .125) / 1024, cv = (Math.Floor(v * 1024) + .125) / 1024;
        // About 36 m to each side. The 128 m terrain box around the walker still encloses it.
        const double half = 9d / 1024;
        if (cu - half < -1 || cu + half > 1 || cv - half < -1 || cv + half > 1) return false;
        double radial = Math.Sqrt(position.X * position.X + position.Y * position.Y + position.Z * position.Z);
        footprint = new(cu - half, cu + half, cv - half, cv + half, Math.Max(1, radial - GroundBelowMeters));
        return true;
    }

    internal static bool TryApply(RenderSky sky, PlanetVector position, ulong tick, double fraction,
        ReferenceWeather weather, out RenderSky result, bool? fogOverride = null, bool orbitDemo = false)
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
        float cloudiness = (float)ReferenceCloudWeather.EvaluateCloudiness(weather, position, weatherTick, weatherFraction);
        var up = Vector3.Normalize(sky.EyeMeters);
        // Dawn mist belongs to the saved clock, like the weather. A lighting preview cannot summon it.
        if (!ReferenceGroundMist.TryEvaluate(Elevation(0), Elevation(ReferenceGroundMist.QuarterDayTicks),
                cloudiness, biome, out var mist)) return false;
        // Match the actual presented lighting, including a presentation-only
        // night override, while regional weather keeps the saved-world clock.
        var sun = Vector3.Normalize(sky.SunDirection);
        float elevation = Vector3.Dot(up, sun);
        // Existing regional weather/biome and saved clock supply the recipe.
        // Native heights are upper geometric proxies, not exact terrain heights
        // or a conservative bound on physical fog density.
        var fog = new GroundFogProfile(GroundFogShape.ValleyMist,
            -24, 96, mist.MaximumHeightMeters, fogOverride == true ? ReferenceGroundMist.MaximumDensity : mist.Density,
            new Vector3(ExtinctionPerMeter),
            ExtinctionPerMeter * Radiance(elevation, sky.CloudLayers is null && sky.Clouds is null ? 0 : cloudiness))
        { MountainHazeBlend = mist.MountainHazeBlend };
        if (!fog.IsValid(sky.PlanetRadiusMeters)) return false;
        result = sky with { GroundFog = fog };
        return true;

        float Elevation(ulong later)
        {
            var clock = weatherTick % 36_000 + later;
            return Vector3.Dot(up, orbitDemo ? OrbitDemoPreset.SunDirection(clock, weatherFraction)
                : ReferenceWeather.SunDirection(clock, weatherFraction));
        }
    }

    /// <summary>What dense fog looks like from inside, in the units of a white surface on the ground. Fog takes the light of the
    /// same sun and sky as that surface, so it never outshines it.</summary>
    internal static Vector3 Radiance(float elevation, float cloudiness)
    {
        var (sun, air) = SunlightColor.Evaluate(elevation);
        sun *= 1 - CloudShade * Math.Clamp(cloudiness, 0, 1);
        // A droplet sends the sun to all sides, a quarter of what a surface across its way sends back. Half of its sky is
        // above it, and the other half is the ground that sun and sky light.
        var ground = GroundReflectance * (air + sun * Math.Max(elevation, 0));
        // The skylight of the night is brighter than a real one, so that the ground stays readable. Fog keeps dark.
        float daylight = Math.Clamp(elevation * 2 + .3f, 0, 1);
        return Vector3.Lerp(new(.02f, .028f, .042f), sun / 4 + (air + ground) / 2, daylight);
    }

    private static bool ValidPosition(PlanetVector p, double radius) => double.IsFinite(radius) && radius is >= 1 and <= 1e9 &&
        double.IsFinite(p.X) && double.IsFinite(p.Y) && double.IsFinite(p.Z) &&
        Math.Abs(p.X) <= 2 * radius && Math.Abs(p.Y) <= 2 * radius && Math.Abs(p.Z) <= 2 * radius &&
        (p.X != 0 || p.Y != 0 || p.Z != 0);
}
