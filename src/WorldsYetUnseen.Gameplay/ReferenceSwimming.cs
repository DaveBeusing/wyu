using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay;

/// <summary>What the water does in one fixed step.</summary>
/// <param name="InputScale">Factor for the walking input. Swimming uses the same input with a lower speed.</param>
/// <param name="VerticalSpeed">Speed for the water step of the engine, or null for an ordinary walking step.</param>
public readonly record struct SwimStep(double InputScale, double? VerticalSpeed);

/// <summary>
/// Wading, swimming and diving. Each value follows from the depth and the speed of the player alone, so the same steps
/// always give the same way. Depths are metres from the surface of the water down to the feet. The host reads them from
/// the sea level of the world. All numbers are starting values.
/// </summary>
public static class ReferenceSwimming
{
    /// <summary>Up to here water does not slow the player down.</summary>
    public const double AnkleMeters = .2;
    /// <summary>Depth of the feet of a resting swimmer. The eyes are then a quarter of a metre above the water.</summary>
    public const double FloatMeters = 1.35;
    public const double EyeMeters = 1.6;
    /// <summary>Half the walking speed, two metres per second.</summary>
    public const double SwimScale = .5;
    /// <summary>Metres per second up and down with full input.</summary>
    public const double DiveSpeed = 1.5;
    /// <summary>Metres per second that an idle diver rises.</summary>
    public const double RiseSpeed = .6;
    /// <summary>Water takes this much more warmth than air of the same temperature, in degrees.</summary>
    public const double WaterLoss = 8;
    /// <summary>Seawater freezes here.</summary>
    public const double ColdestWater = -1.8;
    public const double WarmestWater = 30;
    /// <summary>The water step of the engine refuses faster movement. Only a fall from more than about 180 m reaches it.</summary>
    public const double MaximumSpeed = 60;

    // Resistance per second at rest, and in addition per second and metre per second.
    private const double SlowDrag = 4;
    private const double FastDrag = .5;
    // Rise per second for each metre below the resting depth. A quarter of the resistance settles without bobbing.
    private const double Settling = 1;

    /// <param name="depth">Depth of the feet, zero or less out of the water.</param>
    /// <param name="speed">Radial speed after the previous step, upwards positive.</param>
    /// <param name="grounded">The previous step ended on ground.</param>
    /// <param name="vertical">Input from -1 (dive) to 1 (rise).</param>
    public static SwimStep Plan(double depth, double speed, bool grounded, double vertical)
    {
        if (!double.IsFinite(depth))
            throw new ArgumentOutOfRangeException(nameof(depth));
        if (!double.IsFinite(speed))
            throw new ArgumentOutOfRangeException(nameof(speed));
        if (vertical is not (>= -1 and <= 1))
            throw new ArgumentOutOfRangeException(nameof(vertical));
        if (depth <= 0)
            return new(1, null);
        var scale = 1 - (1 - SwimScale) * Math.Clamp((depth - AnkleMeters) / (FloatMeters - AnkleMeters), 0, 1);
        // Who can stand walks, and a diver on the ground stays there only while diving.
        if (grounded && depth <= FloatMeters)
            return new(scale, null);

        // The part of the body in the water carries it and slows it down. The rest has its weight.
        var carried = Immersion(depth);
        var below = Math.Max(0, depth - FloatMeters) * Settling;
        var target = vertical < 0 ? vertical * DiveSpeed
            : Math.Min(below, RiseSpeed + vertical * (DiveSpeed - RiseSpeed));
        var next = speed - PlanetSurfaceWalker.GravityStrength * (1 - carried) * PlanetSurfaceWalker.StepSeconds;
        var drag = (SlowDrag + FastDrag * Math.Abs(next - target)) * carried * PlanetSurfaceWalker.StepSeconds;
        return new(scale, Math.Clamp(next + (target - next) * Math.Min(1, drag), -MaximumSpeed, MaximumSpeed));
    }

    /// <summary>Part of the body in the water, from 0 to 1.</summary>
    public static double Immersion(double depth) => Math.Clamp(depth / FloatMeters, 0, 1);

    /// <summary>A coat warms only while most of the body is dry.</summary>
    public static bool CoatHelps(double depth) => Immersion(depth) < .5;

    /// <summary>Water follows the yearly mean of the air above it, without day and night.</summary>
    public static double WaterTemperature(double yearlyAir) => Math.Clamp(yearlyAir, ColdestWater, WarmestWater);

    /// <summary>The temperature that the body feels, for <see cref="SurvivalOperations.AfterSecond"/>.</summary>
    public static double Felt(double air, double water, double depth) => air + (water - WaterLoss - air) * Immersion(depth);
}

/// <summary>Air of the player. The default value is full, so a game without water needs no value for it.</summary>
/// <param name="Used">Fixed steps of air that are used up.</param>
public readonly record struct BreathState(ushort Used)
{
    public const int Capacity = 60 * SurvivalState.StepsPerSecond;
    /// <summary>From here the player is warned: fifteen seconds are left.</summary>
    public const int Warning = Capacity - 15 * SurvivalState.StepsPerSecond;
    private const int RefillPerStep = 12;

    public bool IsValid => Used <= Capacity;
    public bool IsEmpty => Used == Capacity;
    public bool IsWarned => Used >= Warning;
    public double Remaining => 1 - (double)Used / Capacity;

    /// <summary>Counts fixed steps with the eyes below or above the surface. Full air returns within five seconds.</summary>
    public BreathState After(int steps, bool below)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(steps);
        return new((ushort)Math.Clamp(below ? Used + (long)steps : Used - (long)steps * RefillPerStep, 0, Capacity));
    }
}
