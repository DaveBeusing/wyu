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
        ReferenceWeather weather, out RenderSky result, bool? fogOverride = null, bool orbitDemo = false,
        FlightWeather? flight = null)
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
        var regional = flight ?? FlightWeather.At(position);
        var biome = regional.Biome(weather, position);
        float cloudiness = regional.Cloudiness(weather, position, weatherTick, weatherFraction);
        var up = Vector3.Normalize(sky.EyeMeters);
        // Dawn mist belongs to the saved clock, like the weather. A lighting preview cannot summon it.
        if (!ReferenceGroundMist.TryEvaluate(Elevation(0), Elevation(ReferenceGroundMist.QuarterDayTicks),
                cloudiness, biome, out var mist)) return false;
        // Match the actual presented lighting, including a presentation-only
        // night override, while regional weather keeps the saved-world clock.
        var sun = Vector3.Normalize(sky.SunDirection);
        float daylight = Math.Clamp(Vector3.Dot(up, sun) * 2 + .3f, 0, 1);
        // Existing regional weather/biome and saved clock supply the recipe.
        // Native heights are upper geometric proxies, not exact terrain heights
        // or a conservative bound on physical fog density.
        var fog = new GroundFogProfile(GroundFogShape.ValleyMist,
            -24, 96, mist.MaximumHeightMeters, fogOverride == true ? ReferenceGroundMist.MaximumDensity : mist.Density,
            new Vector3(ExtinctionPerMeter),
            // Dense fog reaches the radiance in brackets. It stays darker than a lit cloud at night.
            ExtinctionPerMeter * Vector3.Lerp(new(.02f, .028f, .042f), new(.9f, 1.03f, 1.24f), daylight))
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

    private static bool ValidPosition(PlanetVector p, double radius) => double.IsFinite(radius) && radius is >= 1 and <= 1e9 &&
        double.IsFinite(p.X) && double.IsFinite(p.Y) && double.IsFinite(p.Z) &&
        Math.Abs(p.X) <= 2 * radius && Math.Abs(p.Y) <= 2 * radius && Math.Abs(p.Z) <= 2 * radius &&
        (p.X != 0 || p.Y != 0 || p.Z != 0);
}
