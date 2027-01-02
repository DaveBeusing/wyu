using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay;

/// <summary>A verified place on Far Horizon with a camera. X and Z are metres on the positive-Y face, yaw zero looks along +X.</summary>
public readonly record struct ReferenceViewpoint(ulong Seed, int X, int Z, float Yaw, float Pitch, ulong Tick);

/// <summary>A verified place on Summit Sea with a camera.</summary>
/// <param name="Place">Near the ground. <see cref="ReferencePlanet.FindViewpoint"/> gives the exact height.</param>
/// <param name="Heading">Direction of the look in radians: 0 is towards the sunrise, a quarter turn towards the cold pole at -X.</param>
public readonly record struct SummitSeaViewpoint(PlanetVector Place, double Heading, float Pitch, ulong Tick);

/// <summary>Two places in one world, found by a search over 80 seeds. Both look over lower ground to several ridges
/// behind each other. A player can walk from one to the other and take off beside each.</summary>
public static class ReferenceViewpoints
{
    private const ulong Seed = 18;
    // The sun rises at +Z. At this time it stands about eleven degrees high.
    private const ulong Morning = 900;

    public static ReferenceViewpoint OpenValley { get; } = new(Seed, 96, 192, MathF.PI / 3, -.05f, Morning);
    public static ReferenceViewpoint RidgeLayers { get; } = new(Seed, 30, 104, MathF.PI / 15, -.05f, Morning);

    /// <summary>The world of all viewpoints on Summit Sea. Of 60 seeds it has the most different places.</summary>
    public const ulong SummitSeaSeed = 22;
    private const ulong Day = 36_000;

    /// <summary>Between two walls that rise by about 40 degrees on both sides.</summary>
    public static SummitSeaViewpoint Gorge { get; } = new(new(2613.3, 5587.5, -5469.8), 4.974, .12f, 2 * Day + 9_600);
    /// <summary>A trunk and a rock within three metres, and dense forest with more rocks up to 30 m away. High sun.</summary>
    public static SummitSeaViewpoint ForestFloor { get; } = new(new(4034, 5983.1, -3933.5), 2.793, -.12f, 2 * Day + 12_600);
    /// <summary>Above a mountain lake with a slope behind it, low evening sun.</summary>
    public static SummitSeaViewpoint Lake { get; } = new(new(3971.2, 6729, -2544.9), 3.403, -.08f, 3 * Day + 18_600);
    /// <summary>On a low beach. The look runs over the breaking water to the open horizon.</summary>
    public static SummitSeaViewpoint Coast { get; } = new(new(-685.1, 7986.3, -1700.5), 1.309, -.05f, 3 * Day + 16_200);
    /// <summary>Deep snow below a ridge while it snows at night.</summary>
    public static SummitSeaViewpoint SnowNight { get; } = new(new(5646.2, 5709.1, 1954.4), 1.309, 0, 17 * Day + 22_200);
    /// <summary>In front of <see cref="ViewpointBase"/> at night under a few clouds.</summary>
    public static SummitSeaViewpoint BaseNight { get; } = new(new(4720.8, 5805.8, 3406), -1.658, 0, Day + 27_900);
    /// <summary>The ground below the middle of the base in front of <see cref="BaseNight"/>.</summary>
    public static SummitSeaViewpoint BaseGround { get; } = new(new(4727.9, 5801.9, 3402.8), 0, 0, 0);
}
