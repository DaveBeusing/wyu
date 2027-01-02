using System.Diagnostics;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay.Tests;

internal static class WindTests
{
    private static readonly Guid Id = new("87ac32eb-b206-4aa9-8a58-c066e950e678");

    // Two hours of play for each world, sampled four times a second as in the game.
    internal static void WindFollowsWeatherAndStaysTheSameAfterALoad()
    {
        foreach (var (world, seed) in new[] { (ReferenceWorld.FarHorizon, 42ul), (ReferenceWorld.FarHorizon, 351ul), (ReferenceWorld.SummitSea, 42ul) })
        {
            var planet = new ReferencePlanet(Id, seed, world);
            var weather = new ReferenceWeather(planet);
            var wind = new ReferenceWind(planet);
            var loaded = new ReferenceWind(new ReferencePlanet(Id, seed, world));
            var place = planet.FindSpawnCandidates().First();
            float step = 0, last = -1, before = 0;
            int showers = 0;
            bool wet = true;
            var (fair, storm, times) = (new List<float>(), new List<float>(), new List<double>());
            for (var tick = ReferenceWeather.InitialTick; tick < ReferenceWeather.InitialTick + 7200 * 60; tick += 15)
            {
                var cloudiness = (float)ReferenceCloudWeather.EvaluateCloudiness(weather, place, tick, 0);
                var start = Stopwatch.GetTimestamp();
                var (direction, strength) = wind.Evaluate(place, tick, cloudiness);
                times.Add(Stopwatch.GetElapsedTime(start).TotalMicroseconds);
                Check(strength is >= 0 and <= 1 && Math.Abs(direction.Length() - 1) < 1e-5 &&
                    Math.Abs(direction.X * place.X + direction.Y * place.Y + direction.Z * place.Z) < .01, "The wind does not blow along the ground.");
                if (tick % 9_000 == 0) Check(loaded.Evaluate(place, tick, cloudiness) == new PlaceWind(direction, strength), "A loaded world has another wind.");
                if (last >= 0) step = Math.Max(step, Math.Abs(strength - last));
                last = strength;
                if (cloudiness < .4f) fair.Add(strength);
                if (cloudiness > .72f) storm.Add(strength);
                // The first rain of each shower.
                var rain = cloudiness > ReferenceRain.MinimumCloudiness;
                if (rain && !wet) (showers, before) = (showers + 1, before + strength);
                wet = rain;
            }
            times.Sort();
            Console.WriteLine(FormattableString.Invariant($"Wind in {world} {seed}: fair {Mean(fair):F2}, first rain {before / Math.Max(1, showers):F2}, storm {Mean(storm):F2}, fastest change {4 * step:F2} per second, {times.Average():F1} us, slowest 1 % {times[times.Count * 99 / 100]:F1} us"));
            Check(storm.Count == 0 || fair.Count == 0 || Mean(storm) > 2 * Mean(fair), "A storm is as calm as fair weather.");
            Check(showers == 0 || fair.Count == 0 || before / showers > 1.5f * Mean(fair), "The wind does not rise before the rain.");
            Check(step < .1f, $"The wind jumps by {step}.");
        }

        static float Mean(List<float> values) => values.Count == 0 ? 0 : values.Average();
    }

    internal static void ReliefForestAndMorningCalmTheAir()
    {
        var planet = new ReferencePlanet(Id, 42, ReferenceWorld.SummitSea);
        var wind = new ReferenceWind(planet);
        var random = new Random(512);
        var jumps = new List<float>();
        var (summits, valleys) = (new List<float>(), new List<float>());
        for (var sample = 0; sample < 20_000; sample++)
        {
            var up = new PlanetVector(random.NextDouble() - .5, random.NextDouble() - .5, random.NextDouble() - .5);
            var length = Math.Sqrt(up.X * up.X + up.Y * up.Y + up.Z * up.Z) / planet.Descriptor.RadiusMeters;
            var place = new PlanetVector(up.X / length, up.Y / length, up.Z / length);
            var strength = wind.Evaluate(place, 9_000, .6f).Strength;
            jumps.Add(Math.Abs(wind.Evaluate(new(place.X + 1, place.Y, place.Z), 9_000, .6f).Strength - strength));
            var around = (planet.DistantHeight(Move(place, 150, 0)) + planet.DistantHeight(Move(place, -150, 0)) +
                planet.DistantHeight(Move(place, 0, 150)) + planet.DistantHeight(Move(place, 0, -150))) / 4;
            var height = planet.DistantHeight(place);
            if (height > 5 && height - around > 20) summits.Add(strength);
            if (height > 5 && height - around < -20) valleys.Add(strength);
        }
        var axis = ReferenceCloudWeather.WindAxis(42);
        var poles = wind.Evaluate(new(axis.X * 8192d, 0, axis.Z * 8192d), 9_000, 1).Strength;
        Check(summits.Count > 20 && valleys.Count > 20 && summits.Average() > 1.3f * valleys.Average(), $"Summits {summits.Average():F2}, valleys {valleys.Average():F2}.");
        // The game eases a step at a cliff over a second. Anywhere else a walk must not change the wind.
        jumps.Sort();
        Check(jumps[^200] < .05f && jumps[^1] < .4f, $"One metre changes the wind by {jumps[^200]}, at most {jumps[^1]}.");
        Check(poles < .01f, "The wind blows into the ground where the clouds rise.");

        // The same fair weather at every hour: the calmest one is in the morning.
        var far = new ReferencePlanet(Id, 42);
        var (light, spot) = (new ReferenceWind(far), far.FindSpawnCandidates().First());
        var hours = Enumerable.Range(0, 24).Select(hour => Enumerable.Range(0, 20).Average(day =>
            light.Evaluate(spot, (ulong)(day * 36_000 + hour * 1_500), .3f).Strength)).ToArray();
        var calmest = Array.IndexOf(hours, hours.Min());
        Check(calmest is >= 21 or <= 2 && hours.Min() < .6 * hours.Average(), $"Hour {calmest} is the calmest.");
        Console.WriteLine(FormattableString.Invariant($"Summits {summits.Average():F2}, valleys {valleys.Average():F2}, morning {hours.Min():F2}, day {hours.Average():F2}, change over a metre {jumps[^200]:F3}, at most {jumps[^1]:F2}"));

        static PlanetVector Move(PlanetVector place, double x, double z) => new(place.X + x, place.Y, place.Z + z);
    }

    internal static void GustsTravelWithTheWind()
    {
        var wind = new ReferenceWind(new ReferencePlanet(Id, 351));
        var axis = ReferenceCloudWeather.WindAxis(351);
        float low = 1, high = 0, step = 0, last = -1;
        for (ulong tick = 0; tick < 36_000; tick++)
        {
            var gust = ReferenceWind.Gust(new(100, 4096, -50), wind.Travel(tick));
            (low, high) = (Math.Min(low, gust), Math.Max(high, gust));
            if (last >= 0) step = Math.Max(step, Math.Abs(gust - last));
            last = gust;
            // Two seconds later the same gust is two seconds of wind further on.
            var meters = 2 * ReferenceWind.GustMetersPerSecond;
            var moved = ReferenceWind.Gust(new(100 + axis.X * meters, 4096, -50 + axis.Z * meters), wind.Travel(tick + 120));
            Check(Math.Abs(moved - gust) < 1e-3, "A gust does not travel with the wind.");
        }
        Check(low < .4f && high > .85f && step < .02f, $"Gusts reach from {low} to {high} with steps of {step}.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
