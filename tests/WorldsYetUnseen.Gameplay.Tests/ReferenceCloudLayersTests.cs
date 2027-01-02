using System.Numerics;

namespace WorldsYetUnseen.Gameplay.Tests;

internal static class ReferenceCloudLayersTests
{
    private const float Radius = 4096;
    private static readonly ReferenceBiomeBlend Meadow = new(ReferenceBiome.Meadow, 255, 0, 0);
    private static readonly ReferenceBiomeBlend Steppe = new(ReferenceBiome.Steppe, 0, 255, 0);
    private static readonly ReferenceBiomeBlend Highland = new(ReferenceBiome.Highland, 0, 0, 255);

    internal static void GeneraKeepTheirRealLevels()
    {
        foreach (var genus in new[] { ReferenceCloudLayers.Cumulus, ReferenceCloudLayers.Nimbostratus, ReferenceCloudLayers.Cumulonimbus })
            Require(genus.BaseMeters is > 0 and <= 2000);
        foreach (var genus in new[] { ReferenceCloudLayers.Altocumulus, ReferenceCloudLayers.Altostratus })
            Require(genus.BaseMeters >= 2000 && genus.TopMeters <= 7000);
        foreach (var genus in new[] { ReferenceCloudLayers.Cirrus, ReferenceCloudLayers.Cirrostratus })
            Require(genus.BaseMeters >= 5000 && genus.TopMeters <= 13_000);
        // Compression keeps the order, clears the highest mountain (66 m) and stays far below the orbit (500 m).
        float previous = 0;
        for (var meters = 500; meters <= 11_500; meters += 100)
        {
            var altitude = ReferenceCloudLayers.GameAltitude(meters, Radius);
            Require(altitude > previous && altitude is >= 82 and < 148.01f);
            previous = altitude;
        }
        Require(ReferencePlanet.OrbitHeight > 3 * previous);
        // Above high mountains the clouds lie in front of the peaks, and the air and the orbit above everything.
        previous = 0;
        for (var meters = 500; meters <= 11_500; meters += 100)
        {
            var altitude = ReferenceCloudLayers.GameAltitude(meters, 2 * Radius, highMountains: true);
            Require(altitude > previous && altitude is >= 450 and < 1300.1f);
            previous = altitude;
        }
        var alpine = new ReferencePlanet(new Guid("87ac32eb-b206-4aa9-8a58-c066e950e678"), 42, ReferenceWorld.AlpineSummitSea);
        Require(ReferencePlanet.SummitSeaHighestGround < previous && previous < 112 * alpine.AirScale && 112 * alpine.AirScale < alpine.OrbitMeters);
        // The clouds over a place do not change while a craft climbs away from it.
        var weather = new ReferenceWeather(alpine);
        var low = ReferenceCloudWeather.EvaluateCloudiness(weather, new(0, 8200, 0), 9_000, 0);
        foreach (var height in new[] { 8500, 9000, 10_000 })
            Require(Math.Abs(ReferenceCloudWeather.EvaluateCloudiness(weather, new(0, height, 0), 9_000, 0) - low) < 1e-9);
    }

    internal static void EachWeatherHasItsSky()
    {
        Require(Recipe(0, Meadow) is { Oktas: 0, Low.Coverage: 0, Middle.Coverage: 0, High.Coverage: 0 });

        // Fair weather: separate heaps with much blue between them, thin fibres high above.
        var fair = Recipe(.35f, Steppe);
        Require(fair.Low is { Coverage: > .1f and < .4f, Convection: > .75f } && fair.High is { Streaks: 1, OpticalDepth: < 1, Coverage: > .1f });

        // Changeable: rolls and heaps share the sky, gaps remain.
        var broken = Recipe(.5f, Meadow);
        Require(broken.Low is { Coverage: > .4f and < 1, Convection: > .25f and < .85f });

        // Rain: a closed, thick and even deck.
        var rain = Recipe(.64f, Meadow);
        Require(rain.Low is { Coverage: 1, Convection: < .3f, ThicknessMeters: > 25, OpticalDepth: > 20 } && rain.Oktas == 8);

        // Thunderstorm: the tallest and darkest clouds, with an anvil just below the orbit.
        var storm = Recipe(.95f, Meadow);
        Require(storm.Low is { Convection: > .95f, Anvil: > .95f, ThicknessMeters: > 50, OpticalDepth: > 90 } &&
            storm.Low.BaseAltitudeMeters + storm.Low.ThicknessMeters < 160 && storm.Middle.Coverage < .6f && storm.High.Coverage < .6f);

        // Dry highland shows more cirrus than the lowland in the same weather.
        Require(Recipe(.25f, Highland).High.Coverage > Recipe(.25f, Meadow).High.Coverage);
    }

    internal static void WeatherMorphsWithoutJumps()
    {
        foreach (var biome in new[] { Meadow, Steppe, Highland })
        {
            var previous = Recipe(0, biome);
            for (var step = 1; step <= 1000; step++)
            {
                var next = Recipe(step / 1000f, biome);
                Compare(previous.Low, next.Low); Compare(previous.Middle, next.Middle); Compare(previous.High, next.High);
                previous = next;
            }
        }

        static void Compare(CloudLayerWeather a, CloudLayerWeather b)
        {
            Require(b.Coverage is >= 0 and <= 1 && b.Convection is >= 0 and <= 1 && b.Anvil is >= 0 and <= 1 && b.ThicknessMeters > 3);
            Require(MathF.Abs(a.Coverage - b.Coverage) < .01f && MathF.Abs(a.Convection - b.Convection) < .01f &&
                MathF.Abs(a.Anvil - b.Anvil) < .01f && MathF.Abs(a.BaseAltitudeMeters - b.BaseAltitudeMeters) < .3f &&
                MathF.Abs(a.ThicknessMeters - b.ThicknessMeters) < .5f && MathF.Abs(a.OpticalDepth / b.OpticalDepth - 1) < .02f);
            // A change of either would make every cloud race around the planet centre.
            Require(a.CellSizeMeters == b.CellSizeMeters && a.Streaks == b.Streaks);
        }
    }

    internal static void DriftFollowsTheWindOnAnyClock()
    {
        var start = Recipe(.5f, Steppe, 0);
        var later = Recipe(.5f, Steppe, 600);
        // Ten seconds at 3.5 m/s along the wind.
        var moved = Wrapped(later.Low.AdvectionOffsetCells - start.Low.AdvectionOffsetCells) * later.Low.CellSizeMeters;
        Require(MathF.Abs(moved.Length() - 35) < 1 && Vector3.Dot(Vector3.Normalize(moved), later.WindAxis) > .999f);
        foreach (var tick in new[] { ReferenceCloudLayers.DriftPeriodTicks - 1, 36_000UL, ulong.MaxValue - 1 })
        {
            var before = Recipe(.5f, Steppe, tick);
            var after = Recipe(.5f, Steppe, tick + 1);
            Require(Wrapped(after.Low.AdvectionOffsetCells - before.Low.AdvectionOffsetCells).Length() < .01f ||
                tick == ulong.MaxValue - 1 && float.IsFinite(after.Low.AdvectionOffsetCells.X));
        }
        Require(Recipe(.5f, Steppe, 777) == Recipe(.5f, Steppe, 777));
        Require(!ReferenceCloudLayers.TryEvaluate(42, Radius, 0, 0, float.NaN, Steppe, out _));
        Require(!ReferenceCloudLayers.TryEvaluate(42, Radius, 0, 1, .5f, Steppe, out _));

        static Vector3 Wrapped(Vector3 cells) => new(Near(cells.X), Near(cells.Y), Near(cells.Z));
        static float Near(float value) => value - ReferenceCloudLayers.PeriodCells * MathF.Round(value / ReferenceCloudLayers.PeriodCells);
    }

    private static CloudLayerWeatherRecipe Recipe(float cloudiness, ReferenceBiomeBlend biome, ulong tick = 9000)
    {
        Require(ReferenceCloudLayers.TryEvaluate(42, Radius, tick, 0, cloudiness, biome, out var recipe));
        return recipe;
    }

    private static void Require(bool condition, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(condition))] string text = "")
    {
        if (!condition) throw new InvalidOperationException(text);
    }
}
