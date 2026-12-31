using Groundwork.Rendering.D3D12;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Client;

/// <summary>Opt-in counters for wyu #40: a frame that only moves the camera evaluates no biome color and uploads no terrain.</summary>
/// <remarks>Counting changes the packing time. Never enable it together with timed replays.</remarks>
internal sealed class BiomeQueryCounters
{
    internal static BiomeQueryCounters? Current { get; } =
        Environment.GetEnvironmentVariable("WYU_BIOME_COUNTERS") == "1" ? new() : null;

    private readonly SortedDictionary<string, Phase> _phases = new(StringComparer.Ordinal);
    private long _colors, _globe, _uploads;
    private Sample _last;
    private bool _colored;

    /// <summary>Counts every color that the renderer requests while it packs terrain.</summary>
    internal VolumeTerrainSurfaceEvaluator Count(VolumeTerrainSurfaceEvaluator evaluator)
    {
        _colored = true;
        return (position, normal, material) =>
        {
            Interlocked.Increment(ref _colors);
            return evaluator(position, normal, material);
        };
    }

    internal void AddGlobe(int samples) => Interlocked.Add(ref _globe, samples);
    internal void AddUpload() => Interlocked.Increment(ref _uploads);

    /// <summary>Records a submitted frame. It is camera-only if the previous one drew the same content.</summary>
    /// <remarks>The globe is built in the background during ascent, so near flight frames only report its queries.</remarks>
    internal void Frame(string phase, ulong epoch, ulong generation, bool globeIdle)
    {
        var next = new Sample(phase, epoch, generation, Interlocked.Read(ref _colors), Interlocked.Read(ref _globe), Interlocked.Read(ref _uploads));
        var cameraOnly = _last.Phase == phase && _last.Epoch == epoch && _last.Generation == generation;
        var total = _phases.GetValueOrDefault(phase);
        _phases[phase] = !cameraOnly ? total with { Frames = total.Frames + 1 } : new(total.Frames + 1, total.CameraOnly + 1,
            total.Queries + next.Colors - _last.Colors + (globeIdle ? next.Globe - _last.Globe : 0),
            total.Uploads + next.Uploads - _last.Uploads,
            total.BackgroundGlobe + (globeIdle ? 0 : next.Globe - _last.Globe));
        _last = next;
    }

    /// <summary>Prints the totals and verifies them.</summary>
    internal void Write(params ReadOnlySpan<string> required)
    {
        Console.WriteLine(FormattableString.Invariant($"WP13 COUNT total colors={_colors} globe={_globe} uploads={_uploads}"));
        foreach (var (name, phase) in _phases)
            Console.WriteLine(FormattableString.Invariant(
                $"WP13 COUNT {name} frames={phase.Frames} cameraOnly={phase.CameraOnly} queries={phase.Queries} uploads={phase.Uploads} backgroundGlobe={phase.BackgroundGlobe}"));
        Verify(required);
    }

    /// <summary>Fails if the counters saw no work or a camera-only frame caused some.</summary>
    internal void Verify(params ReadOnlySpan<string> required)
    {
        if (_uploads == 0 || _colored && _colors == 0)
            throw new InvalidOperationException("Biome counters observed no terrain packing.");
        foreach (var name in required)
            if (_phases.GetValueOrDefault(name).CameraOnly == 0)
                throw new InvalidOperationException($"Biome counters observed no camera-only frame in {name}.");
        if (_phases.Values.Any(static phase => phase.Queries != 0 || phase.Uploads != 0))
            throw new InvalidOperationException("A camera-only frame evaluated biomes or uploaded terrain.");
    }

    private readonly record struct Phase(int Frames, int CameraOnly, long Queries, long Uploads, long BackgroundGlobe);
    private readonly record struct Sample(string? Phase, ulong Epoch, ulong Generation, long Colors, long Globe, long Uploads);
}
