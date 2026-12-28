using System.Numerics;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay;

public enum CloudFormation { Cumulus, Stratus, Cirrus, Cumulonimbus }
public readonly record struct CloudLayerRecipe(CloudFormation Formation, float Weight, float Coverage,
    float BaseAltitudeMeters, float ThicknessMeters, float FeatureSizeMeters);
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
    public const string RecipeId = "wyu.cloud-weather.v2";
    public const ulong AdvectionPeriodTicks = 4096 * 60;
    // Tick/fraction remain exact; the seconds convenience value loses sub-tick precision at very large clocks.

    /// <summary>The regional weather picks a new target every 60 ticks. Clouds and ground fog follow it this many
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
        const ulong offset = ReferenceWeather.InitialTick - ReferenceWeather.InitialTick / WeatherSlowdown;
        // The largest fraction can round up to one, which the regional clock rejects.
        return weather.EvaluateCloudiness(position, tick / WeatherSlowdown + offset,
            Math.Min((tick % WeatherSlowdown + fraction) / WeatherSlowdown, Math.BitDecrement(1d)));
    }

    public static bool TryEvaluate(ulong planetSeed, float planetRadiusMeters, ulong tick, double fraction,
        float cloudiness, ReferenceBiomeBlend biome, out CloudWeatherRecipe recipe)
    {
        recipe = default;
        if (planetRadiusMeters is not (>= 1 and <= 1e9f) || !double.IsFinite(fraction) || fraction is < 0 or >= 1 ||
            cloudiness is not (>= 0 and <= 1) || biome.Dominant is < ReferenceBiome.Meadow or > ReferenceBiome.Highland ||
            biome.Meadow + biome.Steppe + biome.Highland != 255) return false;
        // Smooth formation weights retain all four identities through weather/biome transitions.
        float storm = Smooth((cloudiness - .65f) / .35f);
        float stratus = cloudiness * (.25f + .5f * biome.Meadow / 255f) * (1 - storm);
        float cirrus = (1 - cloudiness) * (.2f + .5f * biome.Highland / 255f);
        float cumulus = (1 - storm) * (1 - stratus) * (1 - cirrus);
        float total = storm + stratus + cirrus + cumulus;
        var seed = unchecked((uint)(planetSeed ^ (planetSeed >> 32) ^ 0x9e3779b9));
        float angle = (seed & 65535) * (MathF.Tau / 65536);
        float speed = Math.Clamp(planetRadiusMeters * .002f, .01f, 64);
        _ = TryAdvectionOffsetCells(planetSeed, tick, fraction, out var offset);
        recipe = new(seed, tick, fraction, tick / 60d + fraction / 60,
            new(MathF.Cos(angle) * speed, 0, MathF.Sin(angle) * speed),
            Layer(CloudFormation.Cumulus, cumulus, .02f, .01f, .016f),
            Layer(CloudFormation.Stratus, stratus, .028f, .006f, .03f),
            Layer(CloudFormation.Cirrus, cirrus, .04f, .006f, .024f),
            Layer(CloudFormation.Cumulonimbus, storm, .02f, .05f, .02f)) { AdvectionOffsetCells = offset };
        return true;

        CloudLayerRecipe Layer(CloudFormation formation, float weight, float baseHeight, float thickness, float feature) =>
            new(formation, weight / total, .85f * Smooth(cloudiness), baseHeight * planetRadiusMeters,
                thickness * planetRadiusMeters, MathF.Max(.01f, feature * planetRadiusMeters));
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
