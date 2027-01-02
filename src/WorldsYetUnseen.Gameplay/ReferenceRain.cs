using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay;

/// <summary>Rain from the weather that already forms the clouds. It adds no state: the same place and tick
/// always give the same strength.</summary>
public static class ReferenceRain
{
    public const string RecipeId = "wyu.rain.v1";

    /// <summary>Rain and thunder clouds lead for more than half of the time over meadow. Rain falls only at this
    /// cloudiness and above, which leaves short showers with minutes between them.</summary>
    public const float MinimumCloudiness = .7f;
    // Rain ends within this height above the lowest cloud base.
    private const float CloudFadeMeters = 8;

    /// <summary>Strength from 0 (dry) to 1. Give this the slow weather that the clouds read.</summary>
    public static float Strength(ReferenceWeather weather, PlanetDescriptor planet, PlanetVector position, ulong tick, double fraction)
    {
        ArgumentNullException.ThrowIfNull(weather);
        ArgumentNullException.ThrowIfNull(planet);
        var cloudiness = (float)ReferenceCloudWeather.EvaluateCloudiness(weather, position, tick, fraction);
        if (cloudiness <= MinimumCloudiness)
            return 0;
        var radius = (float)planet.RadiusMeters;
        var biome = weather.EvaluateCloudBiome(position);
        if (!ReferenceCloudWeather.TryEvaluate(planet.Seed, radius, tick, fraction, cloudiness, biome, out var clouds) ||
            !ReferenceCloudLayers.TryEvaluate(planet.Seed, radius, tick, fraction, cloudiness, biome, out var layers, weather.HasHighMountains))
            return 0;
        var altitude = Math.Sqrt(position.X * position.X + position.Y * position.Y + position.Z * position.Z) - planet.RadiusMeters;
        return Strength(cloudiness, clouds.Stratus.Weight + clouds.Cumulonimbus.Weight) *
            Smooth(1 - (float)(altitude - layers.Low.BaseAltitudeMeters) / CloudFadeMeters);
    }

    /// <param name="rainClouds">Share of the rain deck and the thunderstorm among the cloud formations.</param>
    public static float Strength(float cloudiness, float rainClouds) =>
        Smooth((rainClouds - .55f) / .35f) * Smooth((cloudiness - MinimumCloudiness) / .2f);

    private static float Smooth(float value) { float t = Math.Clamp(value, 0, 1); return t * t * (3 - 2 * t); }
}
