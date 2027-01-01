using System.Numerics;
using Groundwork.Rendering;
using Groundwork.Rendering.Optics;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

/// <summary>Opt-in game recipe adapter; current-world depth/coverage admission remains engine-owned.</summary>
internal static class VolumeCloudProfile
{
    // RenderSky's detailed validator is engine-internal; use the supported public frame boundary.
    internal static bool ValidSky(RenderSky sky) => new RenderFrame(1, Vector4.Zero) { Sky = sky }.IsValid;

    internal static string FormatConsoleStatus(VolumeAuroraOptions? options, bool skyEnabled, string value = "")
    {
        if (value.Length != 0)
            return "Usage: render clouds (read-only; select --preview-clouds at startup). See optical HUD for actual admission.";
        if (options is null) return "Clouds: unavailable in this mode.";
        if (!options.PreviewClouds) return "Clouds: off (choose them in Settings under Sky and hills, or start with --preview-clouds).";
        var quality = options.PreviewCloudShapeOnly ? "shape-only light" : "full light";
        return skyEnabled
            ? $"Clouds: requested ({quality}; startup-only). See optical HUD for actual admission."
            : $"Clouds: sky off (startup request: {quality}). See optical HUD for actual admission.";
    }

    // Existing camera interpolation includes 1; weather recipes require canonical [0,1).
    // Carry only this presentation sample, never the saved simulation clock.
    internal static bool TryNormalizePresentationClock(ulong tick, double fraction,
        out ulong canonicalTick, out double canonicalFraction)
    {
        canonicalTick = tick;
        canonicalFraction = fraction;
        if (!double.IsFinite(fraction) || fraction is < 0 or > 1) return false;
        if (fraction == 1)
        {
            if (tick == ulong.MaxValue) return false;
            canonicalTick = tick + 1;
            canonicalFraction = 0;
        }
        return true;
    }

    // Starlight and airglow, far brighter than in nature. Only this light shows clouds at night:
    // the clouds reach about a hundredth of the white level, so stars and aurora stay brighter.
    private static readonly Vector3 NightAmbient = new(1.1f, 1.5f, 2);

    // The engine squeezes the chart along Y by the cirrus weight, measured from the planet centre. Without a
    // correction, clouds over the starting face would cross dozens of noise cells while cirrus comes or goes.
    // Holding that face still keeps them in place there; elsewhere the pattern stays fixed to the planet too.
    private static Vector3 HoldNorthChart(Vector3 offset, CloudProfile cloud, float planetRadiusMeters)
    {
        double cells = (double)(planetRadiusMeters + cloud.BaseAltitudeMeters) / cloud.FeatureSizeMeters * cloud.FormationWeights!.Value.Z;
        double y = offset.Y + cells;
        return offset with { Y = (float)(y - CloudField.PeriodCells * Math.Floor(y / CloudField.PeriodCells)) };
    }

    private static float Daylight(RenderSky sky)
    {
        var elevation = Vector3.Dot(Vector3.Normalize(sky.EyeMeters), Vector3.Normalize(sky.SunDirection));
        var daylight = Math.Clamp((elevation + .12f) / .3f, 0, 1);
        return daylight * daylight * (3 - 2 * daylight);
    }

    /// <summary>Clouds for the start options: the blended single layer or the layers of real genera.</summary>
    internal static bool TryApply(RenderSky sky, ulong seed, ulong tick, double fraction, float cloudiness,
        ReferenceBiomeBlend biome, VolumeAuroraOptions options, out RenderSky result) => options.PreviewCloudLayers
        ? TryApplyLayers(sky, seed, tick, fraction, cloudiness, biome, out result)
        : TryApply(sky, seed, tick, fraction, cloudiness, biome,
            options.PreviewCloudShapeOnly ? CloudLightDensityQuality.ShapeOnly : CloudLightDensityQuality.Full, out result);

    // Dense layers add the light of a whole hemisphere of sky, where the thin single layer shows only a trace of it.
    // At night they would glow with the ambient light above, so they receive a tenth.
    private static readonly Vector3 LayerSkylight = new(1, 1.35f, 1.95f);

    private static bool TryApplyLayers(RenderSky sky, ulong seed, ulong tick, double fraction, float cloudiness,
        ReferenceBiomeBlend biome, out RenderSky result)
    {
        result = sky;
        if (!ValidSky(sky) || sky.Optical is not { VolumeSky: true, ReferenceBody: false } ||
            !ReferenceCloudLayers.TryEvaluate(seed, sky.PlanetRadiusMeters, tick, fraction, cloudiness, biome, out var weather, ReferenceSky.HasHighMountains(sky))) return false;
        var daylight = Daylight(sky);
        var candidate = sky with
        {
            Clouds = null,
            CloudLayers = new(weather.Seed, weather.WindAxis, Layer(weather.Low), Layer(weather.Middle), Layer(weather.High)),
            CloudLighting = new(Vector3.Normalize(sky.SunDirection), new(sky.SunRadiance * daylight),
                Vector3.Lerp(.1f * NightAmbient, LayerSkylight, daylight), .98f, sky.PlanetRadiusMeters, 4),
        };
        if (!ValidSky(candidate)) return false;
        result = candidate;
        return true;

        static CloudLayer Layer(CloudLayerWeather layer) => new(layer.BaseAltitudeMeters, layer.ThicknessMeters, layer.Coverage,
            layer.OpticalDepth, layer.CellSizeMeters, layer.Convection, layer.Streaks, layer.Anvil)
        { AdvectionOffsetCells = layer.AdvectionOffsetCells };
    }

    internal static bool TryApply(RenderSky sky, ulong seed, ulong actualTick, double actualFraction,
        float cloudiness, ReferenceBiomeBlend biome, CloudLightDensityQuality quality, out RenderSky result)
    {
        result = sky;
        if (!ValidSky(sky) || sky.Optical is not { VolumeSky: true, ReferenceBody: false } ||
            quality is not (CloudLightDensityQuality.Full or CloudLightDensityQuality.ShapeOnly) ||
            !ReferenceCloudWeather.TryEvaluate(seed, sky.PlanetRadiusMeters, actualTick, actualFraction,
                cloudiness, biome, out var weather)) return false;
        var a = weather.Cumulus; var b = weather.Stratus; var c = weather.Cirrus; var d = weather.Cumulonimbus;
        var weights = new Vector4(a.Weight, b.Weight, c.Weight, d.Weight);
        weights /= weights.X + weights.Y + weights.Z + weights.W;
        float Blend(float x, float y, float z, float w) => Vector4.Dot(weights, new(x, y, z, w));
        var cloud = new CloudProfile(CloudShape.Cumulus, weather.Seed, weather.AnimationSeconds,
            Blend(a.BaseAltitudeMeters, b.BaseAltitudeMeters, c.BaseAltitudeMeters, d.BaseAltitudeMeters),
            Blend(a.ThicknessMeters, b.ThicknessMeters, c.ThicknessMeters, d.ThicknessMeters),
            Blend(a.FeatureSizeMeters, b.FeatureSizeMeters, c.FeatureSizeMeters, d.FeatureSizeMeters),
            weather.WindMetersPerSecond, Blend(a.Coverage, b.Coverage, c.Coverage, d.Coverage),
            new(Blend(a.ExtinctionPerMeter, b.ExtinctionPerMeter, c.ExtinctionPerMeter, d.ExtinctionPerMeter)), Vector3.Zero)
        { FormationWeights = weights };
        cloud = cloud with { AdvectionOffsetCells = HoldNorthChart(weather.AdvectionOffsetCells, cloud, sky.PlanetRadiusMeters) };
        var daylight = Daylight(sky);
        var lighting = new CloudIllumination(Vector3.Normalize(sky.SunDirection),
            new(sky.SunRadiance * daylight), Vector3.Lerp(NightAmbient, new(.265f), daylight), .95f,
            sky.PlanetRadiusMeters, 4) { LightDensityQuality = quality };
        var candidate = sky with { Clouds = cloud, CloudLighting = lighting };
        if (!ValidSky(candidate)) return false;
        result = candidate;
        return true;
    }
}
