using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay.Tests;

/// <summary>Drives the rules over a ground of known depth. The engine decides contact in the same way.</summary>
internal static class SwimmingTests
{
    private const double Step = PlanetSurfaceWalker.StepSeconds;

    // The radial part of a step: weight or water, then contact with the ground.
    private struct Body
    {
        public double Height, Speed, Impact;
        public bool Grounded;

        public void Move(double ground, double vertical)
        {
            var plan = ReferenceSwimming.Plan(-Height, Speed, Grounded, vertical);
            Speed = plan.VerticalSpeed ?? (Grounded ? 0 : Speed - PlanetSurfaceWalker.GravityStrength * Step);
            Height += Speed * Step;
            Impact = 0;
            Grounded = Height <= ground || Grounded && plan.VerticalSpeed is null;
            if (!Grounded) return;
            Impact = Math.Max(0, -Speed);
            (Height, Speed) = (ground, 0);
        }
    }

    internal static void APlayerSettlesAtTheSurface()
    {
        foreach (var fall in new[] { 0d, 1, 5, 20, 72.7 })
        {
            var body = new Body { Height = fall };
            var wet = false;
            for (var step = 0; step < 40 * 60; step++)
            {
                body.Move(-60, 0);
                wet |= body.Height < -ReferenceSwimming.FloatMeters;
                Check(!wet || body.Height < -ReferenceSwimming.FloatMeters + .1, $"A fall of {fall} m throws the player out of the water again.");
            }
            Check(Math.Abs(body.Height + ReferenceSwimming.FloatMeters) < .01 && Math.Abs(body.Speed) < .01,
                $"After a fall of {fall} m the feet rest at {body.Height:0.000} m.");
        }
    }

    internal static void DeepWaterBreaksAFallAndShallowWaterDoesNot()
    {
        foreach (var fall in new[] { 20d, 46, 72.7, 180, 300 })
        {
            var last = int.MaxValue;
            for (var depth = .25; depth <= 8; depth += .25)
            {
                var damage = SurvivalOperations.FallDamage(Landing(fall, depth));
                Check(damage <= last, $"A fall of {fall} m costs more in {depth} m of water than in less.");
                last = damage;
            }
            Check(SurvivalOperations.FallDamage(Landing(fall, 5)) == 0, $"A fall of {fall} m into five metres of water costs health.");
        }
        Check(SurvivalOperations.FallDamage(Landing(46, .25)) > 5_000, "A puddle breaks a deep fall.");
        // 77 m/s is a fall from 300 m. The engine would refuse the step and the player would hang above the water.
        for (var depth = .05; depth <= 8; depth += .05)
            Check(ReferenceSwimming.Plan(depth, -77, grounded: false, -1).VerticalSpeed is { } speed &&
                Math.Abs(speed) <= ReferenceSwimming.MaximumSpeed, $"A deep fall is too fast for the engine in {depth} m of water.");

        static double Landing(double fall, double depth)
        {
            // The engine limits no speed here, so this is the hardest entry.
            var body = new Body { Height = fall };
            for (var step = 0; step < 20 * 60; step++)
            {
                body.Move(-depth, -1);
                if (body.Grounded) return body.Impact;
            }
            throw new InvalidOperationException("The body never reaches the ground.");
        }
    }

    internal static void EveryBeachLeadsOut()
    {
        // From the bottom ten metres down, over open water, to dry ground, without any vertical input.
        foreach (var slope in new[] { .02, .1, .5, 1 })
        {
            var body = new Body { Height = -10, Grounded = true };
            double way = 0, scale = 1, speed = 0;
            for (var step = 0; step < 600 * 60 && body.Height < .5; step++)
            {
                var plan = ReferenceSwimming.Plan(-body.Height, body.Speed, body.Grounded, 0);
                Check(plan.InputScale is >= ReferenceSwimming.SwimScale and <= 1, "The player nearly stands still in the water.");
                Check(step == 0 || Math.Abs(plan.InputScale - scale) < .06, $"The pace jumps at {body.Height:0.00} m.");
                scale = plan.InputScale;
                way += PlanetSurfaceWalker.WalkSpeed * scale * Step;
                var from = body.Height;
                body.Move(Math.Min(.6, -10 + slope * way), 0);
                speed = Math.Max(speed, (body.Height - from) / Step);
            }
            Check(body is { Grounded: true, Height: >= .5 }, $"A beach with slope {slope} holds the player at {body.Height:0.00} m.");
            Check(speed <= PlanetSurfaceWalker.WalkSpeed * 1.01, $"The player leaps at a slope of {slope}.");
        }
    }

    internal static void InputDivesAndRises()
    {
        var body = new Body { Height = -ReferenceSwimming.FloatMeters };
        for (var step = 0; step < 4 * 60; step++) body.Move(-20, -1);
        Check(Math.Abs(body.Speed + ReferenceSwimming.DiveSpeed) < .01 && body.Height < -5, "Diving does not reach its speed.");
        for (var step = 0; step < 20 * 60; step++) body.Move(-20, -1);
        Check(body is { Grounded: true, Height: -20 }, "A diver does not stay on the ground.");
        for (var step = 0; step < 4 * 60; step++) body.Move(-20, 0);
        Check(Math.Abs(body.Speed - ReferenceSwimming.RiseSpeed) < .01, "An idle diver does not rise slowly.");
        for (var step = 0; step < 4 * 60; step++) body.Move(-20, 1);
        Check(Math.Abs(body.Speed - ReferenceSwimming.DiveSpeed) < .01, "Rising does not reach its speed.");
        for (var step = 0; step < 20 * 60; step++)
        {
            body.Move(-20, 1);
            Check(body.Height < -ReferenceSwimming.FloatMeters + .1, "Rising lifts the player out of the water.");
        }
    }

    internal static void DryGroundChangesNothing()
    {
        foreach (var depth in new[] { 0, -.001, -500 })
            foreach (var grounded in new[] { false, true })
                Check(ReferenceSwimming.Plan(depth, -12, grounded, -1) == new SwimStep(1, null), "Water acts on dry ground.");
        Check(ReferenceSwimming.Plan(ReferenceSwimming.AnkleMeters, 0, true, 0) == new SwimStep(1, null), "A puddle slows the player down.");
        Check(ReferenceSwimming.Plan(1, 0, true, 1) is { VerticalSpeed: null }, "A wading player jumps.");
        Check(ReferenceSwimming.Felt(17, 3, -1) == 17 && ReferenceSwimming.CoatHelps(0), "Water cools a dry player.");
    }

    internal static void AirLastsForTheDocumentedTime()
    {
        var breath = default(BreathState);
        Check(breath is { IsValid: true, IsWarned: false, Remaining: 1 }, "The default has no full air.");
        breath = breath.After(45 * 60 - 1, true);
        Check(!breath.IsWarned && breath.After(1, true).IsWarned, "The warning does not come after 45 s.");
        breath = breath.After(15 * 60, true);
        Check(!breath.IsEmpty && breath.After(1, true).IsEmpty && breath.After(int.MaxValue, true).IsEmpty, "The air does not last 60 s.");
        var single = breath;
        for (var step = 0; step < 137; step++) single = single.After(1, false);
        Check(single == breath.After(137, false), "The length of a call changes the air.");
        Check(breath.After(5 * 60, false) == default && breath.After(int.MaxValue, false) == default, "Air does not return within 5 s.");

        var state = SurvivalState.Healthy;
        var seconds = 0;
        while (!state.IsDead) { state = SurvivalOperations.AfterSecondWithoutAir(state); seconds++; }
        Check(seconds == 20 && state.IsValid && SurvivalOperations.AfterSecondWithoutAir(state) == state, $"Without air a player lives {seconds} s.");
    }

    internal static void ColdWaterCoolsFasterThanAir()
    {
        // Seconds until a swimmer is exhausted. Mild and warm water is comfortable for ever.
        foreach (var (water, expected) in new[] { (-1.8, 50), (0d, 50), (5, 118), (10, 834) })
        {
            var state = SurvivalState.Healthy;
            var seconds = 0;
            for (; !state.IsExhausted && seconds < 5_000; seconds++)
                state = SurvivalOperations.AfterSecond(state, ReferenceSwimming.Felt(15, water, 2), ReferenceSwimming.CoatHelps(2));
            Check(seconds == expected, $"Water of {water} °C exhausts after {seconds} s instead of {expected} s.");
        }
        foreach (var water in new[] { 13d, 20, 30 })
            Check(SurvivalOperations.AfterSecond(SurvivalState.Healthy, ReferenceSwimming.Felt(15, water, 2), false).IsHealthy, $"Water of {water} °C is not comfortable.");
        Check(ReferenceSwimming.WaterTemperature(-30) == ReferenceSwimming.ColdestWater && ReferenceSwimming.WaterTemperature(12) == 12, "Water does not follow the climate.");
        Check(!ReferenceSwimming.CoatHelps(1) && ReferenceSwimming.CoatHelps(.3), "A wet coat warms.");
    }

    internal static void InvalidValuesAreRejected()
    {
        foreach (var action in new Action[]
        {
            () => ReferenceSwimming.Plan(double.NaN, 0, false, 0), () => ReferenceSwimming.Plan(1, double.PositiveInfinity, false, 0),
            () => ReferenceSwimming.Plan(1, 0, false, 1.1), () => ReferenceSwimming.Plan(1, 0, false, double.NaN),
            () => default(BreathState).After(-1, true),
        })
        {
            try { action(); }
            catch (ArgumentOutOfRangeException) { continue; }
            throw new InvalidOperationException("An invalid value is accepted.");
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
