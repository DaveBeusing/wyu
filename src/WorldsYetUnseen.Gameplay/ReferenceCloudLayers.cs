using System.Numerics;

namespace WorldsYetUnseen.Gameplay;

/// <summary>One cloud genus with values from nature: heights above ground in metres, the vertical optical depth of a
/// full column, and its habit (0 sheet to 1 heaps, and an anvil).</summary>
public readonly record struct CloudGenus(string Name, float BaseMeters, float TopMeters, float OpticalDepth,
    float Convection, float Anvil);

/// <summary>A layer for the renderer, in game metres. Coverage is the covered share of the area.</summary>
public readonly record struct CloudLayerWeather(float BaseAltitudeMeters, float ThicknessMeters, float Coverage,
    float OpticalDepth, float CellSizeMeters, float Convection, float Streaks, float Anvil)
{
    /// <summary>Phase on the periodic noise chart, 0 to <see cref="ReferenceCloudLayers.PeriodCells"/>.</summary>
    public Vector3 AdvectionOffsetCells { get; init; }
}

public readonly record struct CloudLayerWeatherRecipe(uint Seed, Vector3 WindAxis,
    CloudLayerWeather Low, CloudLayerWeather Middle, CloudLayerWeather High)
{
    /// <summary>Covered eighths of the sky, as in a weather report, if the layers were independent.</summary>
    public int Oktas => (int)MathF.Round(8 * (1 - (1 - Low.Coverage) * (1 - Middle.Coverage) * (1 - High.Coverage)));
}

/// <summary>Turns the regional weather into cloud layers that follow real genera. Which genus leads comes from
/// <see cref="ReferenceCloudWeather"/>; this class adds real heights, optical depths and simultaneous layers.</summary>
public static class ReferenceCloudLayers
{
    public const string RecipeId = "wyu.cloud-layers.v1";
    public const int PeriodCells = 256;
    public const ulong DriftPeriodTicks = 64 * ReferenceCloudWeather.AdvectionPeriodTicks;

    // Heights lie in the WMO levels for temperate latitudes: low up to 2 km, middle 2 to 7 km, high 5 to 13 km.
    // Optical depths lie in the satellite classes: cirrus thin, sheets medium, rain and thunder clouds thick.
    public static readonly CloudGenus Cumulus = new("Cumulus", 800, 2000, 15, 1, 0);
    public static readonly CloudGenus Nimbostratus = new("Nimbostratus", 500, 4000, 30, 0, 0);
    public static readonly CloudGenus Cumulonimbus = new("Cumulonimbus", 800, 11_500, 100, 1, 1);
    public static readonly CloudGenus Altocumulus = new("Altocumulus", 3500, 4300, 3, .6f, 0);
    public static readonly CloudGenus Altostratus = new("Altostratus", 3500, 5500, 9, .05f, 0);
    public static readonly CloudGenus Cirrus = new("Cirrus", 8000, 9500, .4f, 0, 0);
    public static readonly CloudGenus Cirrostratus = new("Cirrostratus", 8000, 9500, 1.2f, 0, 0);

    // The lowest possible cloud base stands clear of the highest mountain, the highest top far below the orbit at 500 m.
    private const float ReferenceRadius = 4096, LowestBase = 82, HighestTop = 148;
    // Above mountains of 800 m. Fair-weather clouds lie in front of the peaks, and everything ends below the orbit at 1,900 m.
    private const float HighMountainLowestBase = 450, HighMountainHighestTop = 1300;
    // Cells grow with the thickness of the layers, or the clouds would become narrow columns. The wind is twice as fast.
    private const float HighMountainCells = 6, HighMountainWind = 2;
    private const float LowestReal = 500, HighestReal = 11_500, Compression = 600;

    /// <summary>Altitude in the game for a real height above ground. The atmosphere shrinks from 11.5 km to 66 m.
    /// The logarithm spares the low clouds, which would otherwise be too thin to fly through.</summary>
    public static float GameAltitude(float realMeters, float planetRadiusMeters, bool highMountains = false)
    {
        var part = MathF.Log(1 + (Math.Clamp(realMeters, LowestReal, HighestReal) - LowestReal) / Compression) /
            MathF.Log(1 + (HighestReal - LowestReal) / Compression);
        return highMountains ? HighMountainLowestBase + (HighMountainHighestTop - HighMountainLowestBase) * part
            : planetRadiusMeters / ReferenceRadius * (LowestBase + (HighestTop - LowestBase) * part);
    }

    /// <summary>The height above ground in nature that a game altitude stands for. Below the lowest clouds both grow evenly from zero.</summary>
    public static float RealAltitude(float gameAltitude, float planetRadiusMeters)
    {
        var altitude = gameAltitude * ReferenceRadius / planetRadiusMeters;
        return altitude <= LowestBase ? LowestReal * Math.Max(0, altitude) / LowestBase
            : LowestReal + Compression * (MathF.Exp((altitude - LowestBase) / (HighestTop - LowestBase) * MathF.Log(1 + (HighestReal - LowestReal) / Compression)) - 1);
    }

    public static bool TryEvaluate(ulong planetSeed, float planetRadiusMeters, ulong tick, double fraction,
        float cloudiness, ReferenceBiomeBlend biome, out CloudLayerWeatherRecipe recipe, bool highMountains = false)
    {
        recipe = default;
        if (!ReferenceCloudWeather.TryEvaluate(planetSeed, planetRadiusMeters, tick, fraction, cloudiness, biome, out var weather))
            return false;
        float sheet = weather.Stratus.Weight, storm = weather.Cumulonimbus.Weight;
        float moist = .35f + .65f * biome.Meadow / 255f;

        // Low level: fair-weather heaps, a rain deck or a thunderstorm. Halfway between heaps and deck lies
        // stratocumulus: rolls with narrow gaps. The deck closes completely once it leads. Growing towers stay
        // embedded in it at first and tear it open only as a full thunderstorm.
        float heaps = 1 - sheet - storm;
        var low = Blend(heaps, Cumulus, sheet, Nimbostratus, storm, Cumulonimbus);
        float broken = .5f * Smooth(cloudiness / .7f);
        float lowCoverage = Mix(Mix(broken, 1, Smooth(sheet / .75f)), .6f, Smooth((storm - .2f) / .8f));

        // Middle level: small heaps in changing weather, a closed veil when rain comes near. A rain deck
        // already fills this height, so the separate layer leaves. Around thunderstorms it breaks up.
        float rain = Smooth((cloudiness - .4f) / .3f);
        var middle = Blend(1 - rain, Altocumulus, rain, Altostratus);
        float middleCoverage = moist * Mix(.35f * Smooth((cloudiness - .15f) / .3f), .9f, rain) * (1 - Smooth(sheet / .75f)) * (1 - .5f * storm);

        // High level: fibres in fair weather, a thin veil ahead of a front. Dry highland has the clearest view of it.
        var high = Blend(1 - rain, Cirrus, rain, Cirrostratus);
        float highCoverage = Mix(.45f * Smooth(cloudiness / .3f) * (.6f + .4f * biome.Highland / 255f), .8f, rain) * (1 - .5f * storm);

        // Cells about 4, 5.5 and 4 km apart in nature, scaled by 1 to 70 like the low clouds in height. They stay
        // fixed, because the noise scales about the planet centre and a change would make clouds race sideways.
        recipe = new(weather.Seed, Vector3.Normalize(weather.WindMetersPerSecond),
            Layer(low, lowCoverage, 55, 0, 3.5f), Layer(middle, middleCoverage, 80, 0, 5), Layer(high, highCoverage, 60, 1, 7.5f));
        return true;

        CloudLayerWeather Layer(CloudGenus genus, float coverage, float cell, float streaks, float metersPerSecond)
        {
            float bottom = GameAltitude(genus.BaseMeters, planetRadiusMeters, highMountains);
            var (wider, faster) = highMountains ? (HighMountainCells, HighMountainWind) : (1f, 1f);
            // Streaks draw the chart out to eight times its length, so the same phase carries them eight times as far.
            float cellsPerPeriod = metersPerSecond * DriftPeriodTicks / 60f * faster / (cell * wider * (1 + 7 * streaks));
            return new(bottom, GameAltitude(genus.TopMeters, planetRadiusMeters, highMountains) - bottom, coverage, genus.OpticalDepth,
                cell * wider * planetRadiusMeters / ReferenceRadius, genus.Convection, streaks, genus.Anvil)
            { AdvectionOffsetCells = Drift(Vector3.Normalize(weather.WindMetersPerSecond), cellsPerPeriod, tick, fraction) };
        }
    }

    // Whole numbers of chart periods in an exact tick period keep the drift free of jumps on any clock. The long
    // period leaves enough whole numbers to follow the wind direction.
    private static Vector3 Drift(Vector3 wind, float cellsPerPeriod, ulong tick, double fraction)
    {
        double phase = (tick % DriftPeriodTicks + fraction) / DriftPeriodTicks;
        return new(Cells(wind.X), 0, Cells(wind.Z));

        float Cells(float component)
        {
            double cells = PeriodCells * Math.Round((double)component * cellsPerPeriod / PeriodCells) * phase;
            return (float)(cells - PeriodCells * Math.Floor(cells / PeriodCells));
        }
    }

    // Optical depths of clouds spread over orders of magnitude, so they blend on a logarithmic scale.
    private static CloudGenus Blend(float a, CloudGenus x, float b, CloudGenus y, float c = 0, CloudGenus z = default)
    {
        z = c > 0 ? z : x;
        return new("", a * x.BaseMeters + b * y.BaseMeters + c * z.BaseMeters, a * x.TopMeters + b * y.TopMeters + c * z.TopMeters,
            MathF.Exp(a * MathF.Log(x.OpticalDepth) + b * MathF.Log(y.OpticalDepth) + c * MathF.Log(z.OpticalDepth)),
            a * x.Convection + b * y.Convection + c * z.Convection, a * x.Anvil + b * y.Anvil + c * z.Anvil);
    }

    private static float Mix(float a, float b, float t) => a + (b - a) * t;
    private static float Smooth(float value) { float t = Math.Clamp(value, 0, 1); return t * t * (3 - 2 * t); }
}
