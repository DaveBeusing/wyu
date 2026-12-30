namespace WorldsYetUnseen.Gameplay;

/// <summary>A verified place on Far Horizon with a camera. X and Z are metres on the positive-Y face, yaw zero looks along +X.</summary>
public readonly record struct ReferenceViewpoint(ulong Seed, int X, int Z, float Yaw, float Pitch, ulong Tick);

/// <summary>Two places in one world, found by a search over 80 seeds. Both look over lower ground to several ridges
/// behind each other. A player can walk from one to the other and take off beside each.</summary>
public static class ReferenceViewpoints
{
    private const ulong Seed = 18;
    // The sun rises at +Z. At this time it stands about eleven degrees high.
    private const ulong Morning = 900;

    public static ReferenceViewpoint OpenValley { get; } = new(Seed, 96, 192, MathF.PI / 3, -.05f, Morning);
    public static ReferenceViewpoint RidgeLayers { get; } = new(Seed, 30, 104, MathF.PI / 15, -.05f, Morning);
}
