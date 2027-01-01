using System.Numerics;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay.Tests;

/// <summary>Portable checks of the ground fog recipe and of the slow weather clock it shares with the clouds.</summary>
internal static class ReferenceGroundMistTests
{
    private static readonly Guid World = new("aa0567e4-de48-416b-a55d-e21caf4fef6a");
    private static readonly ReferenceBiomeBlend Meadow = new(ReferenceBiome.Meadow, 255, 0, 0);
    private static readonly ReferenceBiomeBlend Steppe = new(ReferenceBiome.Steppe, 0, 255, 0);
    private static readonly ReferenceBiomeBlend Highland = new(ReferenceBiome.Highland, 0, 0, 255);
    private const ulong Day = 36_000;

    internal static void DawnMistInMoistLowlandOnly()
    {
        // A moist valley and clear, dry ground at typical cloudiness for each biome.
        var valley = Enumerable.Range(0, 361).Select(degree => At(degree, .55f, Meadow)).ToArray();
        var dry = Enumerable.Range(0, 361).Select(degree => At(degree, .15f, Steppe)).ToArray();
        var peak = Array.IndexOf(valley, valley.Max());
        Require(peak is >= 0 and <= 10, $"The valley mist peaked {peak} degrees after sunrise.");
        Require(valley[peak] >= .85f && valley[peak] <= ReferenceGroundMist.MaximumDensity, $"The dawn mist reached only {valley[peak]}.");
        Require(valley[90] <= .6f * valley[peak], "The mist did not clear before noon.");
        Require(valley[180] == valley[90] && valley[270] == valley[90], "Evening or midnight gathered dawn mist.");
        Require(valley[345] > valley[90] && valley[345] < valley[peak], "The mist did not gather before sunrise.");
        Require(dry.Max() == dry.Min() && dry[0] < .25f, "Dry ground gathered dawn mist.");
        Require(dry[0] < .25f * valley[peak], "The dry profile is not clearly different from the valley.");
        Require(ReferenceGroundMist.TryEvaluate(0, 1, .3f, Highland, out var ridge) && ridge.DawnMist < .01f &&
            ridge.MountainHazeBlend == 1 && ridge.MaximumHeightMeters == 32, "Highland took part in the valley mist.");
        // On the solar axis the sun stays on the horizon. Morning and evening are the same there.
        Require(ReferenceGroundMist.DawnShare(0, 0) == 0, "The pole of the solar axis has no morning.");
    }

    // The two start places named in docs/cloud-weather-preview.md, at the "Dawn" and "Daylight" ticks of the test menu.
    internal static void ComparisonWorldsKeepTheirProfiles()
    {
        var (valleyDawn, valleyNoon) = Morning(33);
        var (dryDawn, dryNoon) = Morning(30);
        Require(valleyDawn >= .85f && valleyNoon <= .5f, $"World 33 changed: dawn {valleyDawn}, noon {valleyNoon}.");
        Require(dryDawn <= .25f && dryNoon <= .3f, $"World 30 changed: dawn {dryDawn}, noon {dryNoon}.");

        static (float Dawn, float Noon) Morning(ulong seed)
        {
            var planet = new ReferencePlanet(World, seed);
            var weather = new ReferenceWeather(planet);
            var spawn = planet.FindSpawnCandidates().First();
            var position = new PlanetVector(spawn.X, spawn.Y, spawn.Z);
            var up = Vector3.Normalize(new((float)position.X, (float)position.Y, (float)position.Z));
            return (Density(Day), Density(ReferenceWeather.InitialTick));

            float Density(ulong tick)
            {
                Require(ReferenceGroundMist.TryEvaluate(Vector3.Dot(up, ReferenceWeather.SunDirection(tick)),
                    Vector3.Dot(up, ReferenceWeather.SunDirection(tick + ReferenceGroundMist.QuarterDayTicks)),
                    (float)ReferenceCloudWeather.EvaluateCloudiness(weather, position, tick, 0),
                    weather.EvaluateCloudBiome(position), out var recipe), $"World {seed} has no recipe.");
                return recipe.Density;
            }
        }
    }

    internal static void OpticalWeatherChangesSlowlyAndRestores()
    {
        foreach (var seed in new ulong[] { 42, 20261111 })
        {
            var planet = new ReferencePlanet(World, seed);
            var regional = new ReferenceWeather(planet);
            var optical = new ReferenceWeather(planet);
            var position = new PlanetVector(16, 4137, 16);
            Require(ReferenceCloudWeather.EvaluateCloudiness(optical, position, ReferenceWeather.InitialTick, 0) ==
                regional.EvaluateCloudiness(position, ReferenceWeather.InitialTick), "The start weather changed.");
            double previous = ReferenceCloudWeather.EvaluateCloudiness(optical, position, 0, 0), slowest = 0, low = 1, high = 0;
            for (ulong tick = 1; tick <= Day; tick++)
            {
                var current = ReferenceCloudWeather.EvaluateCloudiness(optical, position, tick, 0);
                slowest = Math.Max(slowest, Math.Abs(current - previous));
                (low, high, previous) = (Math.Min(low, current), Math.Max(high, current), current);
                if (tick % 997 == 0)
                    Require(ReferenceCloudWeather.EvaluateCloudiness(new(planet), position, tick, 0) == current,
                        $"Seed {seed}: a restore changed the weather at tick {tick}.");
            }
            // One full change of cloudiness takes at least 3,600 ticks, which is one minute.
            Require(slowest <= 1d / 3_600 + 1e-9, $"Seed {seed}: cloudiness changed {slowest} per tick.");
            Require(high - low > .2, $"Seed {seed}: the day had no weather change.");
            Require(double.IsFinite(ReferenceCloudWeather.EvaluateCloudiness(optical, position, ulong.MaxValue, Math.BitDecrement(1d))),
                "The largest clock was rejected.");
            Console.WriteLine(FormattableString.Invariant($"Optical weather seed {seed}: {low:F2} to {high:F2}, at most {slowest * 60:F4} per second."));
        }
    }

    internal static void DistanceFogFollowsTheSlowWeather()
    {
        foreach (var seed in new ulong[] { 42, 478, 7 })
        {
            var planet = new ReferencePlanet(World, seed);
            var regional = new ReferenceWeather(planet);
            var visible = new ReferenceWeather(planet);
            var position = new PlanetVector(16, 4137, 16);
            Require(ReferenceCloudWeather.EvaluateAtmosphere(visible, position, ReferenceWeather.InitialTick) ==
                regional.Evaluate(position, ReferenceWeather.InitialTick), "The start weather changed.");
            float previous = Share(0, 0), fastest = 0, low = 1, high = 0;
            for (ulong tick = 60; tick <= Day; tick += 60)
            {
                var current = Share(tick, 0);
                fastest = Math.Max(fastest, Math.Abs(current - previous));
                (low, high, previous) = (Math.Min(low, current), Math.Max(high, current), current);
                if (tick % 3_000 != 0)
                    continue;
                var air = ReferenceCloudWeather.EvaluateAtmosphere(visible, position, tick, .5);
                var light = regional.Evaluate(position, tick, .5);
                Require(air.Tint == light.Tint && air.Sky == light.Sky, "The light left the clock of the day.");
                Require(air == ReferenceCloudWeather.EvaluateAtmosphere(new(planet), position, tick, .5), "Continue changed the fog.");
                // A camera between two steps can reach the next one.
                Require(Math.Abs(Share(tick, 1) - Share(tick + 1, 0)) < 1e-6f, "The fog jumped between two steps.");
            }
            Require(fastest < .03f, $"Seed {seed}: the fog over ground 400 m away changed by {fastest} within a second.");
            Require(high - low > .1f, $"Seed {seed}: the day had no fog change.");
            Console.WriteLine(FormattableString.Invariant($"Distance fog seed {seed}: {low:F2} to {high:F2} at 400 m, at most {fastest:F4} per second."));

            float Share(ulong tick, double fraction) => ReferenceWeatherStatus.FogAmount(
                ReferenceCloudWeather.EvaluateAtmosphere(visible, position, tick, fraction), 400);
        }
    }

    internal static void MistChangesWithoutJumps()
    {
        const int stepsPerDegree = 100;
        foreach (var amplitude in new[] { 1f, .5f, .05f })
        {
            var previous = At(0, .55f, Meadow, amplitude);
            for (var step = 1; step <= 360 * stepsPerDegree; step++)
            {
                var current = At(step / (double)stepsPerDegree, .55f, Meadow, amplitude);
                // 0.01 degrees is one tick. The steepest smoothstep changes 1.5 / 0.5 per unit of elevation.
                Require(Math.Abs(current - previous) < 9 * Math.Tau / Day, $"Mist jumped at {step / (double)stepsPerDegree} degrees.");
                previous = current;
            }
        }
        var weather = new ReferenceWeather(new ReferencePlanet(World, 42));
        float? last = null;
        for (var metre = 0; metre <= 6_000; metre++)
        {
            var (sin, cos) = Math.SinCos(metre / 4096d);
            var position = new PlanetVector(4137 * sin, 4137 * cos, 200);
            Require(ReferenceGroundMist.TryEvaluate(0, 1, (float)ReferenceCloudWeather.EvaluateCloudiness(weather, position, 0, 0),
                weather.EvaluateCloudBiome(position), out var recipe), "Recipe unavailable.");
            Require(last is null || Math.Abs(recipe.Density - last.Value) < .08f, $"Mist jumped {recipe.Density - last} at metre {metre}.");
            last = recipe.Density;
        }
    }

    internal static void InvalidInputsAreRejected()
    {
        Require(!ReferenceGroundMist.TryEvaluate(float.NaN, 0, .5f, Meadow, out _) &&
            !ReferenceGroundMist.TryEvaluate(0, 1.1f, .5f, Meadow, out _) &&
            !ReferenceGroundMist.TryEvaluate(0, 0, 1.1f, Meadow, out _) &&
            !ReferenceGroundMist.TryEvaluate(0, 0, .5f, default, out _), "An invalid input produced fog.");
        foreach (var fraction in new[] { double.NaN, -.1, 1 })
        {
            var rejected = false;
            try { ReferenceCloudWeather.EvaluateCloudiness(new(new ReferencePlanet(World, 42)), new(0, 4096, 0), 0, fraction); }
            catch (ArgumentOutOfRangeException) { rejected = true; }
            Require(rejected, "An invalid clock fraction was accepted.");
        }
    }

    // Degrees of the local solar day: 0 sunrise, 90 noon, 180 sunset, 270 midnight.
    private static float At(double degrees, float cloudiness, ReferenceBiomeBlend biome, float amplitude = 1)
    {
        var (sin, cos) = Math.SinCos(degrees * Math.PI / 180);
        Require(ReferenceGroundMist.TryEvaluate(amplitude * (float)sin, amplitude * (float)cos, cloudiness, biome, out var recipe),
            "The recipe rejected an ordinary time of day.");
        return recipe.Density;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
