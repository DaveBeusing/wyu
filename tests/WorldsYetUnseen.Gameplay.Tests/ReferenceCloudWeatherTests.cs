using System.Numerics;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay.Tests;
internal static class ReferenceCloudWeatherTests
{
    internal static void EachFormationLeadsInItsWeather()
    {
        var meadow = new ReferenceBiomeBlend(ReferenceBiome.Meadow, 255, 0, 0);
        var steppe = new ReferenceBiomeBlend(ReferenceBiome.Steppe, 0, 255, 0);
        var highland = new ReferenceBiomeBlend(ReferenceBiome.Highland, 0, 0, 255);
        // Typical cloudiness of each biome; the storm is the upper end over meadow.
        Require(Recipe(.35f, steppe).Cumulus.Weight > .75f);
        Require(Recipe(.62f, meadow).Stratus.Weight > .75f);
        Require(Recipe(.25f, highland).Cirrus.Weight > .75f);
        Require(Recipe(.85f, meadow).Cumulonimbus.Weight > .75f);
        foreach (var biome in new[] { meadow, steppe, highland })
            for (var step = 0; step <= 100; step++)
            {
                var recipe = Recipe(step / 100f, biome);
                CloudLayerRecipe[] layers = [recipe.Cumulus, recipe.Stratus, recipe.Cirrus, recipe.Cumulonimbus];
                Require(layers.All(layer => layer.Weight is >= 0 and <= 1 && layer.Coverage is >= 0 and <= .85f &&
                    layer.ExtinctionPerMeter is > 0 and <= .05f));
                Require(MathF.Abs(layers.Sum(layer => layer.Weight) - 1) < 1e-6f);
                Require(layers.All(layer => layer.FeatureSizeMeters == layers[0].FeatureSizeMeters));
            }
        // Thin cirrus lets the sky through; cumulus and cumulonimbus are dense.
        var any = Recipe(.5f, meadow);
        Require(any.Cirrus.ExtinctionPerMeter < any.Stratus.ExtinctionPerMeter && any.Stratus.ExtinctionPerMeter < any.Cumulus.ExtinctionPerMeter);

        static CloudWeatherRecipe Recipe(float cloudiness, ReferenceBiomeBlend biome)
        {
            Require(ReferenceCloudWeather.TryEvaluate(42, 4096, 12345, .5, cloudiness, biome, out var recipe));
            return recipe;
        }
    }

    internal static void RecipesAndClock()
    {
        var biome = new ReferenceBiomeBlend(ReferenceBiome.Meadow, 255, 0, 0);
        Require(ReferenceCloudWeather.TryEvaluate(42, 4096, 12345, .5, .6f, biome, out var a));
        Require(ReferenceCloudWeather.TryEvaluate(42, 4096, 12345, .5, .6f, biome, out var b) && a == b);
        Require(a.Cumulus.BaseAltitudeMeters == .02f * 4096 && a.Cumulonimbus.BaseAltitudeMeters == .02f * 4096 &&
            a.Stratus.BaseAltitudeMeters == .028f * 4096 && a.Cirrus.BaseAltitudeMeters == .04f * 4096);
        Require(ReferenceCloudWeather.TryEvaluate(42, 4096, 12345, .5, 0, biome, out var clear) &&
            clear.Cumulus.Coverage == 0 && clear.Stratus.Coverage == 0 && clear.Cirrus.Coverage == 0 && clear.Cumulonimbus.Coverage == 0);
        Require(ReferenceCloudWeather.TryEvaluate(42, 4096, 12345, .5, 1, biome, out var overcast) && overcast.Cumulus.Coverage == .85f);
        Require(clear.AdvectionOffsetCells == a.AdvectionOffsetCells && overcast.AdvectionOffsetCells == a.AdvectionOffsetCells);
        Require(a.Cumulus.Formation == CloudFormation.Cumulus && a.Cirrus.BaseAltitudeMeters > a.Cumulus.BaseAltitudeMeters);
        Require(a.Cumulonimbus.ThicknessMeters > a.Stratus.ThicknessMeters && a.WindMetersPerSecond.Length() <= 64.001f);
        Require(MathF.Abs(a.Cumulus.Weight + a.Stratus.Weight + a.Cirrus.Weight + a.Cumulonimbus.Weight - 1) < 1e-6f);
        Require(ReferenceCloudWeather.TryEvaluate(42, 4096, ulong.MaxValue, .75, 1, biome, out var large) && double.IsFinite(large.AnimationSeconds) && large.Tick == ulong.MaxValue && large.TickFraction == .75);
        Require(ReferenceCloudWeather.TryEvaluate(42, 4096, 12346, .5, .6f, biome, out var next) && next.AnimationSeconds > a.AnimationSeconds);
        Require(!ReferenceCloudWeather.TryEvaluate(42, 4096, 0, double.NaN, .5f, biome, out _));
        Require(!ReferenceCloudWeather.TryEvaluate(42, 4096, 0, 0, float.NaN, biome, out _));
        Require(!ReferenceCloudWeather.TryEvaluate(42, 4096, 0, 0, .5f, default, out _));
        Require(ReferenceCloudWeather.TryAdvectionOffsetCells(42, ulong.MaxValue, .75, out var hugePhase));
        Require(ReferenceCloudWeather.TryAdvectionOffsetCells(42, ulong.MaxValue % ReferenceCloudWeather.AdvectionPeriodTicks, .75, out var reducedPhase) && hugePhase == reducedPhase);
        Require(ReferenceCloudWeather.TryAdvectionOffsetCells(42, ReferenceCloudWeather.AdvectionPeriodTicks - 1, .99999, out var end));
        Require(ReferenceCloudWeather.TryAdvectionOffsetCells(42, ReferenceCloudWeather.AdvectionPeriodTicks, 0, out var start));
        Require(TorusDistance(end.X, start.X) < .001f && TorusDistance(end.Z, start.Z) < .001f);
        Require(!ReferenceCloudWeather.TryAdvectionOffsetCells(42, 0, double.NaN, out _));
        Require(!ReferenceCloudWeather.TryAdvectionOffsetCells(42, 0, 1, out _));
        float previousStorm = 0, previousCoverage = 0;
        for (int step = 0; step <= 1000; step++)
        {
            Require(ReferenceCloudWeather.TryEvaluate(42, 4096, 12345, .5, step / 1000f, biome, out var sample));
            Require(sample.AdvectionOffsetCells == a.AdvectionOffsetCells &&
                sample.AdvectionOffsetCells.X is >= 0 and <= 64 && sample.AdvectionOffsetCells.Z is >= 0 and <= 64);
            Require(sample.Cumulus.Weight is >= 0 and <= 1 && sample.Stratus.Weight is >= 0 and <= 1 &&
                sample.Cirrus.Weight is >= 0 and <= 1 && sample.Cumulonimbus.Weight is >= 0 and <= 1);
            Require(MathF.Abs(sample.Cumulonimbus.Weight - previousStorm) < .02f);
            previousStorm = sample.Cumulonimbus.Weight;
            Require(sample.Cumulus.Coverage >= previousCoverage && sample.Cumulus.Coverage is >= 0 and <= .85f &&
                sample.Cumulus.Coverage - previousCoverage < .002f);
            previousCoverage = sample.Cumulus.Coverage;
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        for (int repeat = 0; repeat < 1024; repeat++)
            Require(ReferenceCloudWeather.TryEvaluate(42, 4096, 12345, .5, .6f, biome, out _));
        Require(GC.GetAllocatedBytesForCurrentThread() == allocated);
        var planet = new ReferencePlanet(Guid.Parse("d01c8504-82df-4d38-b693-b6fad2aa4ddf"), 42);
        var weather = new ReferenceWeather(planet);
        var point = new PlanetVector(0, 4096, 0);
        var density = weather.EvaluateCloudiness(point, 12345, .5);
        _ = weather.EvaluateCloudiness(new(4096, 0, 0), 9999);
        Require(weather.EvaluateCloudiness(point, 12345, .5) == density);
        var sunDay = ReferenceWeather.SunDirection(9000); var sunNight = ReferenceWeather.SunDirection(27000);
        Require(Vector3.Dot(sunDay, sunNight) < -.99f);
        Require(weather.EvaluateCloudiness(point, 12345, .5) == density);
    }
    private static float TorusDistance(float a, float b) => MathF.Min(MathF.Abs(a - b), 64 - MathF.Abs(a - b));
    private static void Require(bool condition) { if (!condition) throw new InvalidOperationException("Cloud weather recipe regression."); }
}
