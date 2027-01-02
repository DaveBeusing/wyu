using System.Numerics;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay;

public enum CloudFormation { Cumulus, Stratus, Cirrus, Cumulonimbus }
public readonly record struct CloudLayerRecipe(CloudFormation Formation, float Weight, float Coverage,
    float BaseAltitudeMeters, float ThicknessMeters, float FeatureSizeMeters, float ExtinctionPerMeter);
public readonly record struct CloudWeatherRecipe(uint Seed, ulong Tick, double TickFraction,
    double AnimationSeconds, Vector3 WindMetersPerSecond, CloudLayerRecipe Cumulus,
    CloudLayerRecipe Stratus, CloudLayerRecipe Cirrus, CloudLayerRecipe Cumulonimbus)
{
    /// <summary>Periodic chart phase for the future verified adapter. Overrides wind-times-seconds advection;
    /// independent of profile weights, camera, region, radius and floating-point absolute time.</summary>
    public Vector3 AdvectionOffsetCells { get; init; }
}

/// <summary>Game-owned visual recipes from the existing regional weather and biome blend.
/// No renderer admission, terrain access, persistence or weather simulation is introduced.</summary>
public static class ReferenceCloudWeather
{
    public const string RecipeId = "wyu.cloud-weather.v3";
    public const ulong AdvectionPeriodTicks = 4096 * 60;
    // Tick/fraction remain exact; the seconds convenience value loses sub-tick precision at very large clocks.

    /// <summary>The regional weather picks a new target every 60 ticks. Clouds, ground fog and distance fog follow it this many
    /// times slower, so a formation takes a minute to change instead of a second.</summary>
    public const ulong WeatherSlowdown = 60;

    /// <summary>Cloudiness for clouds and ground fog from the canonical regional weather. A new world and an old
    /// save without a clock both start at <see cref="ReferenceWeather.InitialTick"/>, where the slow and the
    /// regional clock agree. Give this its own <see cref="ReferenceWeather"/>: sharing one with the regional
    /// clock would replace its 16 cached regions on every call.</summary>
    public static double EvaluateCloudiness(ReferenceWeather weather, PlanetVector position, ulong tick, double fraction)
    {
        ArgumentNullException.ThrowIfNull(weather);
        if (!double.IsFinite(fraction) || fraction is < 0 or >= 1) throw new ArgumentOutOfRangeException(nameof(fraction));
        var (slowTick, slowFraction) = SlowClock(tick, fraction);
        return weather.EvaluateCloudiness(position, slowTick, slowFraction);
    }

    /// <summary>Light and distance fog that the player sees. The light follows the clock, and the fog follows the same slow
    /// weather as the clouds. On the regional clock, the fog over distant ground changed by up to 70% within a second.</summary>
    public static ReferenceAtmosphere EvaluateAtmosphere(ReferenceWeather weather, PlanetVector position, ulong tick,
        double fraction = 0, Vector3? sunDirection = null)
    {
        ArgumentNullException.ThrowIfNull(weather);
        var (slowTick, slowFraction) = SlowClock(tick, fraction);
        return weather.Evaluate(position, tick, fraction, sunDirection, slowTick, slowFraction);
    }

    private static (ulong Tick, double Fraction) SlowClock(ulong tick, double fraction)
    {
        const ulong offset = ReferenceWeather.InitialTick - ReferenceWeather.InitialTick / WeatherSlowdown;
        // The largest fraction can round up to one, which the regional clock rejects.
        return (tick / WeatherSlowdown + offset,
            Math.Min((tick % WeatherSlowdown + fraction) / WeatherSlowdown, Math.BitDecrement(1d)));
    }

    /// <summary>Unit vector along which the clouds of a planet drift. It never changes.</summary>
    public static Vector3 WindAxis(ulong planetSeed)
    {
        var seed = unchecked((uint)(planetSeed ^ (planetSeed >> 32) ^ 0x9e3779b9));
        float angle = (seed & 65535) * (MathF.Tau / 65536);
        return new(MathF.Cos(angle), 0, MathF.Sin(angle));
    }

    public static bool TryEvaluate(ulong planetSeed, float planetRadiusMeters, ulong tick, double fraction,
        float cloudiness, ReferenceBiomeBlend biome, out CloudWeatherRecipe recipe)
    {
        recipe = default;
        if (planetRadiusMeters is not (>= 1 and <= 1e9f) || !double.IsFinite(fraction) || fraction is < 0 or >= 1 ||
            cloudiness is not (>= 0 and <= 1) || biome.Dominant is < ReferenceBiome.Meadow or > ReferenceBiome.Highland ||
            biome.Meadow + biome.Steppe + biome.Highland != 255) return false;
        // One formation leads in each kind of weather, and neighbours blend smoothly: cirrus over dry highland,
        // cumulus in fair weather, a stratus deck over moist meadow, cumulonimbus at the highest cloudiness.
        // Each formation takes its share of what the ones before it left, so the weights add up to one.
        float storm = Smooth((cloudiness - .6f) / .3f);
        float stratus = Smooth((cloudiness - .35f) / .3f) * (.3f + .7f * biome.Meadow / 255f);
        float cirrus = (1 - Smooth((cloudiness - .1f) / .5f)) * (.25f + .75f * biome.Highland / 255f);
        float remaining = 1 - storm;
        stratus *= remaining;
        remaining -= stratus;
        cirrus *= remaining;
        float cumulus = remaining - cirrus;
        float coverage = .85f * Smooth(cloudiness);
        var seed = unchecked((uint)(planetSeed ^ (planetSeed >> 32) ^ 0x9e3779b9));
        var axis = WindAxis(planetSeed);
        float speed = Math.Clamp(planetRadiusMeters * .002f, .01f, 64);
        _ = TryAdvectionOffsetCells(planetSeed, tick, fraction, out var offset);
        recipe = new(seed, tick, fraction, tick / 60d + fraction / 60,
            new(axis.X * speed, 0, axis.Z * speed),
            Layer(CloudFormation.Cumulus, cumulus, coverage, .02f, .012f, .03f),
            Layer(CloudFormation.Stratus, stratus, coverage, .028f, .006f, .012f),
            // Thin cirrus already shows in dry weather, where the other formations have almost no coverage.
            Layer(CloudFormation.Cirrus, cirrus, .6f * Smooth(cloudiness / .3f), .04f, .006f, .006f),
            Layer(CloudFormation.Cumulonimbus, storm, coverage, .02f, .05f, .03f)) { AdvectionOffsetCells = offset };
        return true;

        // All formations share one feature size. A size that follows the weights would rescale the noise chart
        // around the planet centre and make every cloud race through it during a transition.
        CloudLayerRecipe Layer(CloudFormation formation, float weight, float layerCoverage, float baseHeight,
            float thickness, float extinction) =>
            new(formation, weight, layerCoverage, baseHeight * planetRadiusMeters, thickness * planetRadiusMeters,
                MathF.Max(.01f, .018f * planetRadiusMeters), extinction);
    }
    /// <summary>Reduce the exact tick before conversion; at most four signed whole64-cell cycles
    /// per4096 seconds join continuously on the periodic noise chart. Zero and64 are equivalent.</summary>
    public static bool TryAdvectionOffsetCells(ulong planetSeed, ulong tick, double fraction, out Vector3 offset)
    {
        offset = default;
        if (!double.IsFinite(fraction) || fraction is < 0 or >= 1) return false;
        uint seed = unchecked((uint)(planetSeed ^ (planetSeed >> 32) ^ 0x9e3779b9));
        double phase = (tick % AdvectionPeriodTicks + fraction) / AdvectionPeriodTicks;
        int cyclesX = 1 + (int)(seed & 3);
        int cyclesZ = -1 - (int)((seed >> 8) & 3);
        offset = new(Wrap(64 * cyclesX * phase), 0, Wrap(64 * cyclesZ * phase));
        return true;

        static float Wrap(double cell) => (float)(cell - 64 * Math.Floor(cell / 64));
    }

    private static float Smooth(float value) { float t = Math.Clamp(value, 0, 1); return t * t * (3 - 2 * t); }
}
