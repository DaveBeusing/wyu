namespace WorldsYetUnseen.Gameplay;

/// <summary>Presentation phases only. These values never authorize storms, damage, radio or machine effects.</summary>
public enum AuroraVisualPhase : byte
{
    Ambient,
    FirstWarningNight,
    SecondWarningNight,
    Storm,
    Decay,
    Preview,
}

/// <summary>Internal visual recipe strength, not a new precise player forecast or hazard event.</summary>
public enum AuroraStormStrength : byte { None, Weak, Medium, Extreme }

/// <summary>Immutable renderer-independent presentation inputs. Simulation time remains caller-owned.</summary>
public readonly record struct AuroraVisualState(uint Seed, double SimulationTimeSeconds, ulong ElapsedDay,
    AuroraVisualPhase Phase, AuroraStormStrength Strength, float Activity, float NightVisibility)
{
    public static string RecipeId => AuroraSchedule.RecipeId;
    public bool IsVisibleWarning => Activity > 0 && (Phase is AuroraVisualPhase.FirstWarningNight or AuroraVisualPhase.SecondWarningNight);


}

/// <summary>Pure visual mapping of the saved reference clock and caller-supplied local solar altitude.
/// Day zero begins at tick zero; day 30 begins after 30 complete 36,000-tick reference days.
/// This matches the reference sun's day and the 60 Hz walking clock. It owns no world clock,
/// storm events, weather, radiation, battery charge, radio state or progression.</summary>
public static class AuroraSchedule
{
    public const string RecipeId = "wyu.reference-aurora.v1";
    public const ulong TicksPerDay = 36_000;
    public const ulong TicksPerSecond = 60;
    public const double AnimationPeriodSeconds = 4096;
    private const ulong AnimationPeriodTicks = 245_760;

    /// <param name="solarAltitudeSine">Dot product of local radial up and sun direction, not radians.
    /// Ordinary float roundoff around [-1,1] is clamped. It affects visibility only, never the scheduled phase.</param>
    public static AuroraVisualState Evaluate(ulong seed, ulong tick, double fraction, float solarAltitudeSine)
    {
        ValidateFraction(fraction);
        if (!float.IsFinite(solarAltitudeSine) || solarAltitudeSine is < -1.0001f or > 1.0001f)
            throw new ArgumentOutOfRangeException(nameof(solarAltitudeSine));
        var day = tick / TicksPerDay;
        // Inclusive walking interpolation can reach the next day without overflowing tick + 1.
        if (tick % TicksPerDay + fraction >= TicksPerDay) day++;
        var slot = day % 30;
        var phase = slot switch
        {
            28 => AuroraVisualPhase.FirstWarningNight,
            29 => AuroraVisualPhase.SecondWarningNight,
            0 when day != 0 => AuroraVisualPhase.Storm,
            1 when day > 30 => AuroraVisualPhase.Decay,
            _ => AuroraVisualPhase.Ambient,
        };
        var occurrence = phase is AuroraVisualPhase.FirstWarningNight or AuroraVisualPhase.SecondWarningNight
            ? day / 30 + 1 : day / 30;
        var strength = phase == AuroraVisualPhase.Ambient ? AuroraStormStrength.None : (occurrence % 3) switch
        {
            1 => AuroraStormStrength.Weak,
            2 => AuroraStormStrength.Medium,
            _ => AuroraStormStrength.Extreme,
        };
        var peak = strength switch
        {
            AuroraStormStrength.Weak => .65f,
            AuroraStormStrength.Medium => .85f,
            AuroraStormStrength.Extreme => 1f,
            _ => .05f,
        };
        var sourceActivity = phase switch
        {
            AuroraVisualPhase.FirstWarningNight => .6f * peak,
            AuroraVisualPhase.SecondWarningNight => .8f * peak,
            AuroraVisualPhase.Storm => peak,
            AuroraVisualPhase.Decay => .35f * peak,
            _ => .05f,
        };
        var night = 1 - Smooth(-.2f, -.03f, Math.Clamp(solarAltitudeSine, -1, 1));
        return new(VisualSeed(seed), SimulationSeconds(tick, fraction), day, phase, strength,
            sourceActivity * night, night);
    }

    /// <summary>Explicit visual preview; no authoritative day, scheduled event or hazard is advanced.
    /// The caller controls pause/resume by repeating the same simulation time.</summary>
    public static AuroraVisualState CreatePreview(ulong seed, double simulationTimeSeconds, float activity)
    {
        if (!double.IsFinite(simulationTimeSeconds) || simulationTimeSeconds < 0)
            throw new ArgumentOutOfRangeException(nameof(simulationTimeSeconds));
        if (!float.IsFinite(activity) || activity is < 0 or > 1)
            throw new ArgumentOutOfRangeException(nameof(activity));
        return new(VisualSeed(seed), simulationTimeSeconds % AnimationPeriodSeconds, 0,
            AuroraVisualPhase.Preview, AuroraStormStrength.None, activity, 1);
    }

    private static double SimulationSeconds(ulong tick, double fraction) =>
        ((tick % AnimationPeriodTicks + fraction) / TicksPerSecond) % AnimationPeriodSeconds;

    private static void ValidateFraction(double fraction)
    {
        if (!double.IsFinite(fraction) || fraction is < 0 or > 1)
            throw new ArgumentOutOfRangeException(nameof(fraction));
    }

    private static float Smooth(float start, float end, float value)
    {
        var t = Math.Clamp((value - start) / (end - start), 0, 1);
        return t * t * (3 - 2 * t);
    }

    private static uint VisualSeed(ulong seed)
    {
        unchecked
        {
            seed = (seed ^ (seed >> 30)) * 0xbf58476d1ce4e5b9UL;
            seed = (seed ^ (seed >> 27)) * 0x94d049bb133111ebUL;
            seed ^= seed >> 31;
            return (uint)seed ^ (uint)(seed >> 32);
        }
    }
}
