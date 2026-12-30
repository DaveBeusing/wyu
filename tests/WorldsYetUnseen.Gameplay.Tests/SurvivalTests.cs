using System.Collections.Immutable;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay.Tests;

internal static class SurvivalTests
{
    private const ulong Day = 36_000;
    private static readonly Guid Id = new("87ac32eb-b206-4aa9-8a58-c066e950e678");
    private static readonly ReferenceBiomeBlend Meadow = new(ReferenceBiome.Meadow, 255, 0, 0);
    private static readonly ReferenceBiomeBlend Steppe = new(ReferenceBiome.Steppe, 0, 255, 0);
    private static readonly ReferenceBiomeBlend Highland = new(ReferenceBiome.Highland, 0, 0, 255);

    internal static void FallsCostTheDocumentedHealth()
    {
        foreach (var (height, damage) in new[] { (0d, 0), (4, 0), (10.3, 0), (11, 0), (12, 200), (22, 2_200), (46, 7_000), (72.7, 7_000), (180, 7_000) })
            Check(SurvivalOperations.FallDamage(Speed(height)) == damage,
                $"A fall of {height} m costs {SurvivalOperations.FallDamage(Speed(height))} instead of {damage}.");
        Check(SurvivalOperations.FallDamage(-20) == 0, "Moving up costs health.");

        var first = SurvivalOperations.Land(SurvivalState.Healthy, Speed(72.7));
        Check(first is { Health: 3_000, RestSeconds: SurvivalState.RecoveryDelaySeconds, IsDead: false }, "One fall must never kill a healthy player.");
        var second = SurvivalOperations.Land(first, Speed(72.7));
        Check(second.IsDead && second.IsValid, "A second deep fall must be deadly.");
        Check(SurvivalOperations.Land(second, Speed(72.7)) == second && SurvivalOperations.AfterSecond(second, 20, false) == second,
            "A dead player changes.");
        Check(SurvivalOperations.Land(first, Speed(5)) == first, "A harmless step interrupts the recovery.");
    }

    internal static void HealthRecoversAfterRest()
    {
        var state = SurvivalOperations.Land(SurvivalState.Healthy, Speed(72.7));
        for (var second = 0; second < 10; second++)
            state = SurvivalOperations.AfterSecond(state, 20, false);
        Check(state is { Health: 3_000, RestSeconds: 0 }, "Health recovers before ten seconds of rest.");
        for (var second = 0; second < 279; second++)
            state = SurvivalOperations.AfterSecond(state, 20, false);
        Check(!state.IsHealthy, "Health recovers too fast.");
        state = SurvivalOperations.AfterSecond(state, 20, false);
        Check(state.IsHealthy, "Health does not recover fully.");

        var cold = new SurvivalState(5_000, -SurvivalState.WarmthWarning - 100, 0, 0);
        cold = SurvivalOperations.AfterSecond(cold, 20, false);
        Check(cold is { Health: 5_000, IsWarned: true }, "Health recovers while the player is cold.");
        Check(SurvivalOperations.AfterSecond(cold, 20, false).Health == 5_025, "Health does not recover once the player is warm again.");
    }

    internal static void ColdAndHeatFollowTheDocumentedTimes()
    {
        foreach (var (temperature, seconds) in new[] { (3d, 2_000), (37, 2_000), (0, 304), (40, 304), (-5, 76), (45, 76), (-40, 50), (90, 50) })
        {
            var state = SurvivalState.Healthy;
            var used = 0;
            while (!state.IsExhausted)
            {
                state = SurvivalOperations.AfterSecond(state, temperature, false);
                Check(++used <= seconds, $"{temperature} °C needs more than {seconds} s.");
            }
            Check(used == seconds && Math.Sign(state.Warmth) == (temperature < 20 ? -1 : 1) && state.SpeedScale == .8,
                $"{temperature} °C exhausts after {used} s instead of {seconds} s.");
            var health = state.Health;
            state = SurvivalOperations.AfterSecond(state, temperature, false);
            Check(health - state.Health == 50, "Exhaustion costs half a point of health per second.");
            for (var second = 0; second < 100; second++)
                state = SurvivalOperations.AfterSecond(state, 20, false);
            Check(state is { Warmth: 0, SpeedScale: 1 }, "Warmth does not return in 100 s.");
        }
        foreach (var temperature in new[] { 5d, 20, 35 })
            Check(SurvivalOperations.AfterSecond(SurvivalState.Healthy, temperature, false).IsHealthy, $"{temperature} °C is not comfortable.");
        Check(SurvivalOperations.AfterSecond(SurvivalState.Healthy, -5, true).IsHealthy &&
            SurvivalOperations.AfterSecond(SurvivalState.Healthy, -6, true).Warmth < 0 &&
            SurvivalOperations.AfterSecond(SurvivalState.Healthy, 25, true).IsHealthy &&
            SurvivalOperations.AfterSecond(SurvivalState.Healthy, 26, true).Warmth > 0, "The coat does not count as ten degrees.");
    }

    internal static void NoTemperatureHoldsThePlayerExhausted()
    {
        for (var tenths = -100; tenths <= 500; tenths++)
            foreach (var limit in new short[] { -SurvivalState.WarmthLimit, SurvivalState.WarmthLimit })
            {
                var temperature = tenths / 10d;
                var next = SurvivalOperations.AfterSecond(SurvivalState.Healthy with { Warmth = limit }, temperature, false);
                var worse = SurvivalOperations.AfterSecond(SurvivalState.Healthy, temperature, false).Warmth * Math.Sign(limit) > 0;
                Check(next.IsExhausted == worse, $"{temperature} °C holds a player at {limit / 100} without cooling or heating.");
            }
    }

    // One dry day from noon at 14 m, as in the approved design.
    internal static void ADayInEachRegionIsAsDangerousAsPlanned()
    {
        Check(Live(Meadow, 14, false) is { LowestHealth: SurvivalState.FullHealth, Warned: false }, "A meadow is dangerous.");
        Check(Live(Steppe, 14, false) is { LowestHealth: SurvivalState.FullHealth, Warned: false }, "A steppe is dangerous without a coat.");
        Check(Live(Steppe, 14, true) is { LowestHealth: SurvivalState.FullHealth, Warned: true }, "A coat has no price at noon in the steppe.");
        Check(Live(Highland, 14, true) is { LowestHealth: SurvivalState.FullHealth, Warned: false }, "The coat does not protect in the highland.");
        var night = Live(Highland, 14, false);
        Check(night.Last.Health is > 5_300 and < 5_450 && night.LowestHealth is > 3_000 and < 3_300, $"A highland night leaves {night.LowestHealth / 100d} health.");
        Check(!Live(Highland, 26, false).Last.IsDead, "A highland night is deadly below 28 m.");
        Check(Live(Highland, 30, false).Last.IsDead, "A night on high ground is survived without a coat.");

        static (SurvivalState Last, int LowestHealth, bool Warned) Live(ReferenceBiomeBlend biome, double altitude, bool coat)
        {
            var state = SurvivalState.Healthy;
            int lowest = state.Health;
            var warned = false;
            for (var second = 0; second < 600; second++)
            {
                var temperature = ReferenceTemperature.Open(biome, Math.Cos(Math.Tau * second / 600), altitude, 0);
                state = SurvivalOperations.AfterSecond(state, temperature, coat);
                lowest = Math.Min(lowest, state.Health);
                warned |= state.IsWarned;
            }
            return (state, lowest, warned);
        }
    }

    internal static void CallLengthDoesNotChangeTheResult()
    {
        var random = new Random(20261230);
        var expected = Run(() => 1);
        Check(!expected.IsHealthy && expected.IsValid, "The run does not cover damage.");
        Check(Run(() => 60) == expected && Run(() => random.Next(1, 300)) == expected, "The number of steps per call changes the result.");

        static SurvivalState Run(Func<int> length)
        {
            var state = SurvivalState.Healthy;
            const int total = 45_017;
            var elapsed = 0;
            for (var done = 0; done < total;)
            {
                var steps = Math.Min(length(), total - done);
                done += steps;
                state = SurvivalOperations.AddSteps(state, steps, out var seconds);
                for (; seconds > 0; seconds--)
                    state = SurvivalOperations.AfterSecond(state, 12 * Math.Cos(elapsed++ / 90d) - 4, false);
            }
            Check(state.Steps == total % 60, "Steps are lost.");
            return state;
        }
    }

    internal static void TemperatureFollowsPlaceAndTime()
    {
        Check(Near(ReferenceTemperature.Open(Meadow, 1, 0, 0), 22) && Near(ReferenceTemperature.Open(Steppe, -1, 10, 0), 10) &&
            Near(ReferenceTemperature.Open(Highland, -1, 30, 1), -9), "Region, height, sun or rain has a wrong share.");
        Check(ReferenceTemperature.AtDepth(-9, .5) == -9 && ReferenceTemperature.AtDepth(-9, 2.5) == 12 &&
            ReferenceTemperature.AtDepth(-9, 80) == 12 && ReferenceTemperature.AtDepth(-9, -3) == -9, "The ground does not protect.");

        foreach (var seed in new ulong[] { 1, 42, 20261111 })
        {
            var planet = new ReferencePlanet(Id, seed);
            var biomes = new ReferenceBiomes(planet);
            var start = planet.PredictSpawn()!.Value;
            var noon = ReferenceTemperature.Surface(planet, biomes, start, ReferenceWeather.InitialTick, 0);
            var midnight = ReferenceTemperature.Surface(planet, biomes, start, ReferenceWeather.InitialTick + Day / 2, 0);
            Check(noon > midnight + 10 && midnight > SurvivalOperations.ColdLimit && noon < SurvivalOperations.HeatLimit + 1,
                $"World {seed} starts with {midnight:F1} to {noon:F1} °C.");
            Check(ReferenceTemperature.Surface(planet, new(planet), start, ReferenceWeather.InitialTick + 3 * Day, 0) == noon,
                "A loaded world has another temperature than the saved one.");
            Check(Math.Abs(ReferenceTemperature.Depth(planet, start)) < 1.5, "The start is not at ground level.");

            // Walking and waiting must never make the temperature jump.
            double steepest = 0, last = double.NaN;
            for (var step = 0; step < 6_000; step++)
            {
                var angle = step * 4d / ReferencePlanet.RadiusMeters;
                var point = new PlanetVector(4110 * Math.Sin(angle), 4110 * Math.Cos(angle), 30);
                var value = ReferenceTemperature.Surface(planet, biomes, point, (ulong)step * 60, 0);
                if (step > 0) steepest = Math.Max(steepest, Math.Abs(value - last));
                last = value;
            }
            Check(steepest < 2, $"The temperature jumps by {steepest:F1} °C within one second of walking.");
        }
        // The start area reaches 80 m around the pole. No seed may put cold highland there.
        for (ulong seed = 0; seed < 500; seed++)
        {
            var biomes = new ReferenceBiomes(new(Id, seed));
            foreach (var x in new[] { -80, 80 })
                foreach (var z in new[] { -80, 80 })
                    Check(biomes.Evaluate(new(x, ReferencePlanet.RadiusMeters + 47, z)).Highland == 0, $"World {seed} starts in the highland.");
        }
    }

    internal static void OnlyAWornCoatWarms()
    {
        Check(!InventoryState.Starter.WearsCoat, "A packed coat warms.");
        var worn = InventoryOperations.Equip(InventoryState.Starter, 2);
        Check(worn.Status == InventoryChangeStatus.Applied && worn.State.WearsCoat, "A worn coat does not warm.");
    }

    internal static void InvalidValuesAreRejected()
    {
        Check(SurvivalState.Healthy.IsValid && new SurvivalState(0, -10_000, 10, 59).IsValid, "A valid state is refused.");
        foreach (var state in ImmutableArray.Create<SurvivalState>(new(10_001, 0, 0, 0), new(1, 10_001, 0, 0), new(1, -10_001, 0, 0),
                     new(1, short.MinValue, 0, 0), new(1, 0, 11, 0), new(1, 0, 0, 60)))
            Check(!state.IsValid, $"{state} counts as valid.");
        Throws(() => SurvivalOperations.AfterSecond(SurvivalState.Healthy, double.NaN, false));
        Throws(() => SurvivalOperations.FallDamage(double.PositiveInfinity));
        Throws(() => SurvivalOperations.AddSteps(SurvivalState.Healthy, -1, out _));
    }

    private static double Speed(double height) => Math.Sqrt(2 * PlanetSurfaceWalker.GravityStrength * height);
    private static bool Near(double value, double expected) => Math.Abs(value - expected) < 1e-9;

    private static void Throws(Action action)
    {
        try { action(); }
        catch (ArgumentOutOfRangeException) { return; }
        throw new InvalidOperationException("An invalid value was accepted.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
