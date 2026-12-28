using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Gameplay.Tests;

internal static class AuroraScheduleTests
{
    internal static void Run()
    {
        CadenceAndStrength();
        SkippedFramesAndClockBoundaries();
        NightVisibilityDoesNotScheduleEvents();
        AmbientAndWarningsHaveDistinctActivity();
        PreviewPauseAndLargeTime();
        InvalidInputsAreRejected();
        TimeSkipsAndTravelKeepTheEventPhase();
    }

    internal static void CadenceAndStrength()
    {
        (ulong Day, AuroraStormStrength Strength)[] storms =
        {
            (30, AuroraStormStrength.Weak), (60, AuroraStormStrength.Medium),
            (90, AuroraStormStrength.Extreme), (120, AuroraStormStrength.Weak),
            (150, AuroraStormStrength.Medium), (180, AuroraStormStrength.Extreme),
        };
        foreach (ulong seed in new ulong[] { 42, 20261111 })
        {
            var warningNights = 0;
            var stormDays = 0;
            // Include the final storm's decay and return to ambient. Check every
            // intervening day too, so additional storms or warnings cannot hide.
            for (ulong day = 0; day <= 182; day++)
            {
                var phase = AuroraVisualPhase.Ambient;
                var strength = AuroraStormStrength.None;
                foreach (var storm in storms)
                {
                    if (day < storm.Day - 2 || day > storm.Day + 1) continue;
                    strength = storm.Strength;
                    phase = day == storm.Day - 2 ? AuroraVisualPhase.FirstWarningNight :
                        day == storm.Day - 1 ? AuroraVisualPhase.SecondWarningNight :
                        day == storm.Day ? AuroraVisualPhase.Storm : AuroraVisualPhase.Decay;
                }
                var tick = day * AuroraSchedule.TicksPerDay + 27_000;
                var state = AuroraSchedule.Evaluate(seed, tick, 0, -1);
                Require(state.ElapsedDay == day && state.Phase == phase && state.Strength == strength,
                    $"Calendar changed at seed {seed}, day {day}: {state.Phase}/{state.Strength}.");
                if (state.IsVisibleWarning) warningNights++;
                if (state.Phase == AuroraVisualPhase.Storm) stormDays++;

                // One second around each daily sample, using integer frame/tick
                // ratios. Every fifth 30-Hz frame is every 24th 144-Hz frame.
                var shared = new Dictionary<ulong, AuroraVisualState>();
                for (ulong frame = 0; frame <= 30; frame++)
                {
                    var sampleTick = tick + frame * 2;
                    var value = AuroraSchedule.Evaluate(seed, sampleTick, 0, -1);
                    if (frame % 5 == 0) shared.Add(sampleTick, value);
                }
                for (ulong frame = 0; frame <= 144; frame++)
                {
                    var twelfths = frame * 5;
                    var sampleTick = tick + twelfths / 12;
                    var value = AuroraSchedule.Evaluate(seed, sampleTick, (twelfths % 12) / 12d, -1);
                    if (frame % 24 == 0)
                        Require(value == shared[sampleTick], "30/144-Hz pacing changed the calendar or animation clock.");
                }
            }
            Require(warningNights == 12 && stormDays == 6,
                "The complete calendar must contain six storms and exactly twelve warning nights.");
        }
    }

    internal static void SkippedFramesAndClockBoundaries()
    {
        var tick = 30 * AuroraSchedule.TicksPerDay;
        var atBoundary = AuroraSchedule.Evaluate(42, tick, 0, -1);
        Require(AuroraSchedule.Evaluate(42, tick - 1, 1, -1) == atBoundary,
            "Inclusive interpolation shifted the schedule or animation at a day boundary.");
        _ = AuroraSchedule.Evaluate(42, 7, .125, -1);
        _ = AuroraSchedule.Evaluate(42, tick - 15_000, .25, -1);
        Require(AuroraSchedule.Evaluate(42, tick, 0, -1) == atBoundary,
            "Skipped display frames changed a clock-derived visual state.");
        var repeatTick = AuroraSchedule.TicksPerDay * 90;
        for (ulong day = 28; day <= 31; day++)
        {
            var first = AuroraSchedule.Evaluate(42, day * AuroraSchedule.TicksPerDay + 27_000, .5, -1);
            var later = AuroraSchedule.Evaluate(42, day * AuroraSchedule.TicksPerDay + 27_000 + repeatTick, .5, -1);
            Require(first.Phase == later.Phase && first.Strength == later.Strength && first.Activity == later.Activity,
                "The 90-day visual cadence did not repeat independently of animation time.");
        }
        var huge = AuroraSchedule.Evaluate(42, ulong.MaxValue, 1, -1);
        Require(huge.ElapsedDay == ulong.MaxValue / AuroraSchedule.TicksPerDay +
                (ulong.MaxValue % AuroraSchedule.TicksPerDay == AuroraSchedule.TicksPerDay - 1 ? 1UL : 0UL) &&
            double.IsFinite(huge.SimulationTimeSeconds) && huge.SimulationTimeSeconds is >= 0 and < 4096,
            "Large tick interpolation overflowed or lost the bounded animation phase.");
    }

    internal static void NightVisibilityDoesNotScheduleEvents()
    {
        var tick = 29 * AuroraSchedule.TicksPerDay + 27_000;
        var night = AuroraSchedule.Evaluate(42, tick, .25, -1);
        var day = AuroraSchedule.Evaluate(42, tick, .25, 1);
        Require(night.IsVisibleWarning && day.Activity == 0 && !day.IsVisibleWarning,
            "The warning is not restricted to dark presentation.");
        Require(night.Phase == day.Phase && night.Strength == day.Strength &&
            night.ElapsedDay == day.ElapsedDay && night.SimulationTimeSeconds == day.SimulationTimeSeconds,
            "A lighting override changed clock-derived phase, strength or animation time.");
        var previous = 1f;
        for (var i = 0; i <= 100; i++)
        {
            var sample = AuroraSchedule.Evaluate(42, tick, 0, -.2f + i * .0017f);
            Require(sample.NightVisibility <= previous && sample.NightVisibility is >= 0 and <= 1,
                "Twilight visibility was discontinuous or unbounded.");
            previous = sample.NightVisibility;
        }
    }

    internal static void AmbientAndWarningsHaveDistinctActivity()
    {
        var ambient = AtDay(20);
        var first = AtDay(28);
        var second = AtDay(29);
        Require(ambient.Activity <= .05f && first.Activity > ambient.Activity * 4 && second.Activity > first.Activity,
            "Ambient activity can falsely resemble a scheduled warning.");
        // Activity is the sole generic engine control for source strength, curtain width and fold motion.
        // Renderer geometry/motion consumption is verified by engine tests, not duplicated here.
        foreach (var day in new ulong[] { 0, 20, 28, 29, 30, 31, 58, 59, 60, 61, 88, 89, 90, 91 })
        {
            var state = AtDay(day);
            Require(state.Activity is >= 0 and <= 1,
                "The visual recipe exceeded its activity bounds.");
        }
    }

    internal static void PreviewPauseAndLargeTime()
    {
        var liveBefore = AtDay(29);
        var preview = AuroraSchedule.CreatePreview(42, 123.25, .75f);
        Require(preview == AuroraSchedule.CreatePreview(42, 123.25, .75f), "A paused preview changed.");
        Require(preview.Phase == AuroraVisualPhase.Preview && preview.Strength == AuroraStormStrength.None &&
            preview.ElapsedDay == 0 && !preview.IsVisibleWarning && preview.Activity == .75f,
            "An explicit preview pretended to be a scheduled world warning/event.");
        Require(AtDay(29) == liveBefore, "Preview mutated the live schedule.");
        var resumed = AuroraSchedule.CreatePreview(42, 123.5, .75f);
        Require(resumed.Seed == preview.Seed && resumed.SimulationTimeSeconds > preview.SimulationTimeSeconds,
            "Resume changed seed or failed to follow caller simulation time.");
        var period = 4096 * AuroraSchedule.TicksPerSecond;
        var huge = AuroraSchedule.Evaluate(0xfedcba9876543210, ulong.MaxValue, .25, -1);
        Require(huge.SimulationTimeSeconds == AuroraSchedule.Evaluate(0xfedcba9876543210,
            ulong.MaxValue % period, .25, -1).SimulationTimeSeconds,
            "Large saved ticks were converted to floating point before modular reduction.");
        Require(AuroraSchedule.CreatePreview(42, 4096, .75f).SimulationTimeSeconds == 0 &&
            AuroraSchedule.CreatePreview(42, 0, .75f).Seed != AuroraSchedule.CreatePreview(43, 0, .75f).Seed,
            "Preview wrap or stable seed mapping failed.");
    }

    internal static void TimeSkipsAndTravelKeepTheEventPhase()
    {
        // Sleep through to the next midnight, or play every second of it, at three places on the planet.
        System.Numerics.Vector3[] places = [new(0, 1, 0), new(0, -1, 0), System.Numerics.Vector3.Normalize(new(.6f, .5f, -.4f))];
        foreach (var start in new ulong[] { 27, 29, 59, 89 })
        {
            var tick = start * AuroraSchedule.TicksPerDay + 27_000;
            var target = tick + AuroraSchedule.TicksPerDay;
            var played = At(tick, places[0]);
            for (var now = tick; now <= target; now += AuroraSchedule.TicksPerSecond)
            {
                var current = At(now, places[(int)(now / 600 % 3)]);
                Require(current.ElapsedDay is var day && (day == start || day == start + 1) &&
                    current.Phase == At(now, places[0]).Phase && current.Strength == At(now, places[1]).Strength &&
                    current.SimulationTimeSeconds == At(now, places[2]).SimulationTimeSeconds, "Travel changed the event.");
                played = At(now, places[0]);
            }
            Require(played == At(target, places[0]), "A time skip reached another event than playing through the night.");
        }
        // Skipping over the storm night does not postpone it.
        Require(AtDay(33).Phase == AuroraVisualPhase.Ambient && AtDay(58).Phase == AuroraVisualPhase.FirstWarningNight,
            "A skipped storm moved the calendar.");

        static AuroraVisualState At(ulong tick, System.Numerics.Vector3 up) =>
            AuroraSchedule.Evaluate(42, tick, 0, System.Numerics.Vector3.Dot(up, ReferenceWeather.SunDirection(tick)));
    }

    internal static void InvalidInputsAreRejected()
    {
        foreach (var fraction in new[] { double.NaN, double.PositiveInfinity, -.01, 1.01 })
            Reject(() => AuroraSchedule.Evaluate(42, 0, fraction, -1));
        foreach (var sun in new[] { float.NaN, float.PositiveInfinity, -1.01f, 1.01f })
            Reject(() => AuroraSchedule.Evaluate(42, 0, 0, sun));
        foreach (var time in new[] { double.NaN, double.PositiveInfinity, -1d })
            Reject(() => AuroraSchedule.CreatePreview(42, time, .5f));
        foreach (var activity in new[] { float.NaN, float.PositiveInfinity, -.01f, 1.01f })
            Reject(() => AuroraSchedule.CreatePreview(42, 0, activity));
    }

    private static AuroraVisualState AtDay(ulong day) =>
        AuroraSchedule.Evaluate(42, day * AuroraSchedule.TicksPerDay + 27_000, 0, -1);

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Reject(Action action)
    {
        try { action(); }
        catch (ArgumentOutOfRangeException) { return; }
        throw new InvalidOperationException("Invalid aurora inputs were accepted.");
    }
}
