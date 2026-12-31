namespace WorldsYetUnseen.Gameplay;

/// <summary>
/// Health and body warmth of the player. It changes in whole numbers and once in a played second, so the same steps
/// always give the same result. The default value is not valid; a new game starts with <see cref="Healthy"/>.
/// </summary>
/// <param name="Health">Hundredths of a point, from 0 (dead) to <see cref="FullHealth"/>.</param>
/// <param name="Warmth">Hundredths of a point, from -<see cref="WarmthLimit"/> (hypothermia) over 0 to +<see cref="WarmthLimit"/> (heat stroke).</param>
/// <param name="RestSeconds">Seconds without damage that are missing before health recovers.</param>
/// <param name="Steps">Fixed steps since the last whole second.</param>
public readonly record struct SurvivalState(ushort Health, short Warmth, byte RestSeconds, byte Steps)
{
    public const int StepsPerSecond = 60;
    public const ushort FullHealth = 10_000;
    public const short WarmthLimit = 10_000;
    /// <summary>From here the player is warned, and health does not recover.</summary>
    public const short WarmthWarning = WarmthLimit / 2;
    public const byte RecoveryDelaySeconds = 10;

    public static SurvivalState Healthy { get; } = new(FullHealth, 0, 0, 0);

    public bool IsDead => Health == 0;
    /// <summary>Nothing to save: only the part of a second that has passed can differ from a new game.</summary>
    public bool IsHealthy => this with { Steps = 0 } == Healthy;
    public bool IsValid => Health <= FullHealth && Warmth is >= -WarmthLimit and <= WarmthLimit &&
        RestSeconds <= RecoveryDelaySeconds && Steps < StepsPerSecond;
    public bool IsWarned => Math.Abs((int)Warmth) >= WarmthWarning;
    /// <summary>Hypothermia or heat stroke, which cost health and slow the player down.</summary>
    public bool IsExhausted => Math.Abs((int)Warmth) == WarmthLimit;
    public double SpeedScale => IsExhausted ? .8 : 1;
}

/// <summary>Calculates one unpublished state. The caller owns its publication.</summary>
public static class SurvivalOperations
{
    /// <summary>A fall from this height costs nothing. It is a little more than the first drop into the cave worlds.</summary>
    public const double SafeFallMeters = 11;
    public const int DamagePerMeter = 200;
    /// <summary>The most health a single fall can cost.</summary>
    public const int MaximumFallDamage = 7_000;
    public const double ColdLimit = 5;
    public const double HeatLimit = 35;
    /// <summary>Clothing counts in the cold and in the heat.</summary>
    public const double CoatWarmth = 10;

    private const int RecoveryPerSecond = 25;
    private const int ExhaustionPerSecond = 50;
    private const int ReturnPerSecond = 100;
    private const int DrowningPerSecond = 500;
    private const int MaximumWarmthPerSecond = 200;

    /// <summary>Counts fixed steps. Call <see cref="AfterSecond"/> once for each completed second.</summary>
    public static SurvivalState AddSteps(SurvivalState state, int steps, out int seconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(steps);
        var total = (long)state.Steps + steps;
        seconds = checked((int)(total / SurvivalState.StepsPerSecond));
        return state with { Steps = (byte)(total % SurvivalState.StepsPerSecond) };
    }

    /// <summary>One second in air of this temperature, in degrees Celsius.</summary>
    public static SurvivalState AfterSecond(SurvivalState state, double temperature, bool coat)
    {
        if (!double.IsFinite(temperature))
            throw new ArgumentOutOfRangeException(nameof(temperature));
        if (state.IsDead)
            return state;
        var warmth = NextWarmth(state.Warmth, temperature + (coat ? CoatWarmth : 0));
        var next = state with { Warmth = (short)warmth };
        if (next.IsExhausted)
            return Hurt(next, ExhaustionPerSecond);
        if (state.RestSeconds > 0)
            return next with { RestSeconds = (byte)(state.RestSeconds - 1) };
        return next.IsWarned ? next
            : next with { Health = (ushort)Math.Min(SurvivalState.FullHealth, state.Health + RecoveryPerSecond) };
    }

    /// <summary>One second below water without air. A healthy player has twenty of them.</summary>
    public static SurvivalState AfterSecondWithoutAir(SurvivalState state) => state.IsDead ? state : Hurt(state, DrowningPerSecond);

    /// <summary>Applies the end of a fall. Only the speed lost in the contact counts, not the way down.</summary>
    /// <param name="speed">Lost downward speed in metres per second.</param>
    public static SurvivalState Land(SurvivalState state, double speed)
    {
        var damage = FallDamage(speed);
        return damage == 0 || state.IsDead ? state : Hurt(state, damage);
    }

    /// <summary>Health that an impact costs, in hundredths of a point.</summary>
    public static int FallDamage(double speed)
    {
        if (!double.IsFinite(speed))
            throw new ArgumentOutOfRangeException(nameof(speed));
        if (speed <= 0)
            return 0;
        var height = speed * speed / (2 * Groundwork.Voxels.PlanetSurfaceWalker.GravityStrength);
        return (int)Math.Clamp(Math.Round((height - SafeFallMeters) * DamagePerMeter), 0, MaximumFallDamage);
    }

    private static int NextWarmth(int warmth, double felt)
    {
        var beyond = felt < ColdLimit ? felt - ColdLimit : felt > HeatLimit ? felt - HeatLimit : 0;
        // The square keeps a little cold harmless for long and makes hard frost dangerous quickly.
        var change = (int)Math.Min(MaximumWarmthPerSecond, Math.Round(beyond * beyond * 100 / 75));
        // Up to 0.6 °C beyond a limit changes nothing that can be counted. That is still comfortable, or an exhausted
        // player would stay exhausted there until death.
        if (change == 0)
            return warmth > 0 ? Math.Max(0, warmth - ReturnPerSecond) : Math.Min(0, warmth + ReturnPerSecond);
        return Math.Clamp(warmth + Math.Sign(beyond) * change, -SurvivalState.WarmthLimit, SurvivalState.WarmthLimit);
    }

    private static SurvivalState Hurt(SurvivalState state, int damage) => state with
    {
        Health = (ushort)Math.Max(0, state.Health - damage),
        RestSeconds = SurvivalState.RecoveryDelaySeconds
    };
}
