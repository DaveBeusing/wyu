using Groundwork.Voxels;

namespace WorldsYetUnseen.Client;

// Diagnostic selection is captured once per measurement process. It never wraps
// the canonical sampler or changes ordinary gameplay defaults.
internal static class R09DensityComparison
{
    internal static readonly DensityIntervalMode Mode;

    // Prevent beforefieldinit from reading diagnostic input on a gameplay-only path.
    static R09DensityComparison() => Mode = ReadMode();
    private static int _reported;

    private static DensityIntervalMode ReadMode() =>
        Environment.GetEnvironmentVariable("WYU_R09_DENSITY_INTERVAL_MODE") switch
        {
            null or "ConservativeProof" => DensityIntervalMode.ConservativeProof,
            "FullSignScan" => DensityIntervalMode.FullSignScan,
            _ => throw new InvalidOperationException("Invalid R09 density interval comparison mode."),
        };

    internal static void RequireAndReport(VolumeStreamingCoordinator terrain)
    {
        if (terrain.IntervalMode != Mode)
            throw new InvalidOperationException("R09 effective density interval mode differs from the requested comparison arm.");
        if (Interlocked.Exchange(ref _reported, 1) == 0)
            Console.WriteLine($"WYU R09 DENSITYMODE v1 {Mode}");
    }

    internal static void WriteClassification(VolumeWorkClass path, string role, VolumeStreamingWorkDetailedProfile profile)
    {
        var newlyGenerated = 0;
        foreach (var brick in profile.Bricks.Span)
            if (!brick.Reused)
                newlyGenerated++;
        var timing = profile.BrickTiming;
        if (timing.IntervalProvenBricks < 0 || timing.FullSignScanBricks < 0 || timing.SurfaceFreeBricks < 0 ||
            checked(timing.IntervalProvenBricks + timing.FullSignScanBricks) != newlyGenerated ||
            timing.SurfaceFreeBricks > newlyGenerated ||
            Mode == DensityIntervalMode.FullSignScan && timing.IntervalProvenBricks != 0)
            throw new InvalidOperationException("R09 density classification counters do not match newly generated bricks.");
        Console.WriteLine(FormattableString.Invariant(
            $"WYU R09 CLASSIFICATION v1 {path} {role} {timing.IntervalProvenBricks} {timing.FullSignScanBricks} {timing.SurfaceFreeBricks} {newlyGenerated}"));
    }
}
