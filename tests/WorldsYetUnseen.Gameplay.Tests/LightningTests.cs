using System.Diagnostics;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay.Tests;

internal static class LightningTests
{
    private static readonly Guid Id = new("87ac32eb-b206-4aa9-8a58-c066e950e678");

    // Two hours of play for each world.
    internal static void OnlyStormsHaveLightningAndItStaysBelowTheFlashLimit()
    {
        const int periods = 7200 * 60 / (int)ReferenceLightning.PeriodTicks;
        var stormy = 0;
        foreach (var (world, seed) in new[] { (ReferenceWorld.FarHorizon, 42ul), (ReferenceWorld.FarHorizon, 173ul), (ReferenceWorld.FarHorizon, 351ul),
            (ReferenceWorld.FarHorizon, 7ul), (ReferenceWorld.SummitSea, 42ul) })
        {
            var planet = new ReferencePlanet(Id, seed, world);
            var lightning = new ReferenceLightning(planet);
            var weather = new ReferenceWeather(planet);
            var position = planet.FindSpawnCandidates().First();
            var strikes = new List<LightningStrike>();
            var (times, dry) = (new List<double>(), 0);
            for (ulong period = 75; period < 75 + periods; period++)
            {
                var start = Stopwatch.GetTimestamp();
                var found = lightning.Find(period, position);
                times.Add(Stopwatch.GetElapsedTime(start).TotalMicroseconds);
                if (found is not { } strike)
                    continue;
                Check(strike.Tick == lightning.StartTick(period) && strike.Tick / ReferenceLightning.PeriodTicks == period, "A bolt leaves its period.");
                var (top, ground) = (Height(strike.Start), Height(strike.End));
                var length = Length(Minus(strike.Start, strike.End));
                Check(Math.Abs(ground - Math.Max(0, planet.DistantHeight(Level(strike.End)))) < 2 && top > ground && length is > 10 and < 400,
                    $"A bolt goes from {top:F0} m to {ground:F0} m over {length:F0} m.");
                if (ReferenceCloudWeather.EvaluateCloudiness(weather, strike.End, strike.Tick, 0) < .5) dry++;
                strikes.Add(strike);
            }
            Check(dry == 0, $"{dry} bolts come out of a clear sky.");
            for (var index = 1; index < strikes.Count; index++)
                Check(strikes[index].Tick - strikes[index - 1].Tick >= ReferenceLightning.MinimumGapTicks, "Two bolts are too close in time for sensitive players.");
            var busiest = strikes.Select(first => strikes.Count(strike => strike.Tick >= first.Tick && strike.Tick < first.Tick + 36_000)).DefaultIfEmpty().Max();
            if (strikes.Count > 20) stormy++;
            times.Sort();
            Console.WriteLine(FormattableString.Invariant($"Lightning in {world} {seed}: {strikes.Count} bolts in two hours, {busiest} in the busiest ten minutes, {times.Average():F1} us per period, slowest 1 % {times[times.Count * 99 / 100]:F0} us, longest {times[^1]:F0} us"));

            PlanetVector Level(PlanetVector place)
            {
                var part = planet.Descriptor.RadiusMeters / Length(place);
                return new(place.X * part, place.Y * part, place.Z * part);
            }
            double Height(PlanetVector place) => Length(place) - planet.Descriptor.RadiusMeters;
        }
        Check(stormy >= 3, "Most worlds have no thunderstorm.");
    }

    internal static void BoltsStandStillInTheWorldAndPreferHighGround()
    {
        var planet = new ReferencePlanet(Id, 351);
        var position = planet.FindSpawnCandidates().First();
        var lightning = new ReferenceLightning(planet);
        var other = new ReferenceLightning(new ReferencePlanet(Id, 351));
        int bolts = 0, shared = 0, near = 0;
        double gain = 0;
        for (ulong period = 75; period < 3_675; period++)
        {
            if (lightning.Find(period, position) is not { } strike)
                continue;
            bolts++;
            Check(other.Find(period, position) == strike, "A loaded world has other bolts than the saved one.");
            // Whoever stands within half a cube of a bolt sees the same one.
            if (Length(Minus(strike.End, position)) < 400)
            {
                near++;
                if (lightning.Find(period, new(position.X + 90, position.Y, position.Z - 60)) == strike) shared++;
            }
            gain += planet.DistantHeight(strike.End) - Enumerable.Range(0, 8).Average(side =>
            {
                var (sine, cosine) = Math.SinCos(side * Math.Tau / 8);
                return planet.DistantHeight(new(strike.End.X + 60 * cosine, strike.End.Y, strike.End.Z + 60 * sine));
            });
        }
        Check(near > 3 && shared == near, $"{near - shared} of {near} bolts jump when the player walks.");
        Check(gain / bolts > .5, $"Bolts do not prefer high ground: {gain / bolts:F2} m above their surroundings.");
        Console.WriteLine(FormattableString.Invariant($"{bolts} bolts strike on average {gain / bolts:F1} m above the ground around them"));
    }

    internal static void ThunderArrivesAfterItsBoltAndSurvivesALoad()
    {
        var planet = new ReferencePlanet(Id, 351);
        var position = planet.FindSpawnCandidates().First();
        var lightning = new ReferenceLightning(planet);
        var thunder = new Thunder(lightning, background: false);
        const ulong first = ReferenceWeather.InitialTick, last = first + 3600 * 60;
        var heard = new List<(ulong Tick, ThunderClap Clap)>();
        for (var tick = first; tick < last; tick++)
        {
            if (thunder.Update(tick, position) is { } clap)
            {
                var delay = (tick - clap.Strike.Tick) / 60d;
                Check(delay - clap.DistanceMeters / Thunder.SpeedOfSound is >= 0 and < 2.01 / 60, $"Thunder over {clap.DistanceMeters:F0} m takes {delay:F2} s.");
                heard.Add((tick, clap));
            }
        }
        Check(heard.Count > 20 && heard.Select(static entry => entry.Clap.Strike).Distinct().Count() == heard.Count, "Thunder is missing or repeats itself.");
        var expected = 0;
        for (var period = first / ReferenceLightning.PeriodTicks; lightning.StartTick(period) < last - 300; period++)
            if (lightning.Find(period, position) is { } strike && strike.Tick > first && NearestDistance(strike) < Thunder.AudibleMeters) expected++;
        Check(Math.Abs(heard.Count - expected) <= 1, $"{expected} bolts in reach made {heard.Count} thunders.");

        // Save between the bolt and its thunder, and load: the same thunder comes at the same tick, and no old one returns.
        foreach (var (tick, clap) in heard.Where(static entry => entry.Tick - entry.Clap.Strike.Tick > 20).Take(5))
        {
            var loaded = new Thunder(lightning, background: false);
            for (var now = clap.Strike.Tick + 10; now < tick; now++)
                Check(loaded.Update(now, position) is null || heard.Any(entry => entry.Tick == now), "A loaded game invents thunder.");
            Check(loaded.Update(tick, position) == clap, "A loaded game loses the thunder of an earlier bolt.");
            var later = new Thunder(lightning, background: false);
            Check(later.Update(tick + 1, position) is null, "A loaded game repeats thunder.");
        }
        // With a worker the same thunder comes at the same ticks, and the game thread has almost nothing to do.
        var worker = new Thunder(lightning);
        var times = new List<double>();
        for (var tick = first; tick < heard[3].Tick + 1; tick++)
        {
            var start = Stopwatch.GetTimestamp();
            var clap = worker.Update(tick, position);
            times.Add(Stopwatch.GetElapsedTime(start).TotalMicroseconds);
            Check(clap == heard.Find(entry => entry.Tick == tick).Clap || clap is null && heard.All(entry => entry.Tick != tick), "The worker changes the thunder.");
            SpinWait.SpinUntil(() => !worker.Searching);
        }
        times.Sort();
        Console.WriteLine(FormattableString.Invariant($"{heard.Count} thunders in one hour, {times.Average():F2} us per tick, slowest 1 % {times[times.Count * 99 / 100]:F1} us"));

        double NearestDistance(LightningStrike strike)
        {
            var best = double.MaxValue;
            for (var part = 0; part <= 20; part++)
                best = Math.Min(best, Length(Minus(new(strike.Start.X + (strike.End.X - strike.Start.X) * part / 20,
                    strike.Start.Y + (strike.End.Y - strike.Start.Y) * part / 20, strike.Start.Z + (strike.End.Z - strike.Start.Z) * part / 20), position)));
            return best;
        }
    }

    internal static void ThunderIsSharpNearbyAndDullFarAwayAndInCaves()
    {
        var close = Thunder.Mix(50, 0);
        var far = Thunder.Mix(1200, 0);
        var cave = Thunder.Mix(50, 1);
        Check(close is { Crack: > .8f, Roll: > .8f, Rumble: < .1f }, $"Near thunder: {close}");
        Check(far is { Crack: 0, Roll: 0, Rumble: > .1f and < .4f }, $"Far thunder: {far}");
        Check(cave is { Crack: 0, Roll: 0, Rumble: > .3f and < .6f }, $"Thunder in a cave: {cave}");
        Check(Thunder.Mix(Thunder.AudibleMeters, 0) == default, "Thunder ends with a jump.");
        for (var meters = 0; meters < 1600; meters += 5)
            foreach (var mix in new[] { Thunder.Mix(meters, 0), Thunder.Mix(meters, .5f), Thunder.Mix(meters, 1) })
                Check(mix.Crack is >= 0 and <= 1 && mix.Roll is >= 0 and <= 1 && mix.Rumble is >= 0 and <= 1, "Loudness is out of range.");
        // The share of sign changes grows with the height of a sound.
        var (crack, roll, rumble) = (Pitch(GameplaySound.ThunderCrack), Pitch(GameplaySound.ThunderRoll), Pitch(GameplaySound.ThunderRumble));
        Check(crack > 3 * roll && roll > 2 * rumble, $"The sounds do not get lower: {crack:F0}, {roll:F0}, {rumble:F0} Hz.");
        Console.WriteLine(FormattableString.Invariant($"Crack {crack:F0} Hz, roll {roll:F0} Hz, rumble {rumble:F0} Hz"));
        Throws(() => Thunder.Mix(-1, 0));
        Throws(() => Thunder.Mix(double.NaN, 0));
        Throws(() => Thunder.Mix(0, 1.1f));

        static double Pitch(GameplaySound sound)
        {
            var samples = GameplayAudioRecipes.CreatePcm(sound, 48_000);
            var changes = 0;
            for (var index = 1; index < samples.Length; index++)
                if (samples[index] > 0 != samples[index - 1] > 0) changes++;
            return changes / 2d * 48_000 / samples.Length;
        }
    }

    private static PlanetVector Minus(PlanetVector a, PlanetVector b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    private static double Length(PlanetVector value) => Math.Sqrt(value.X * value.X + value.Y * value.Y + value.Z * value.Z);

    private static void Throws(Action action)
    {
        try { action(); }
        catch (ArgumentOutOfRangeException) { return; }
        throw new InvalidOperationException("An invalid value was accepted.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
