using System.Diagnostics;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Client;

/// <summary>Opt-in WP18 frame samples for the scripted loose-rock route. Storage is preallocated; output follows the run.</summary>
internal sealed class LooseBodyMeasurement
{
    internal const int WarmupFrames = 256, Frames = 2000, RespawnFrames = 90;
    internal static bool Enabled { get; } = Environment.GetEnvironmentVariable("WYU_WP18_MEASURE") == "1";
    private readonly Sample[] _samples = new Sample[Frames];
    private int _frame;
    private long _frameStarted, _allocated;
    private double _physicsMicroseconds;

    private readonly record struct Sample(double Physics, double Frame, long Allocated, int Active, int Sweeps, int Held, bool Committed);

    internal bool Complete => _frame == WarmupFrames + Frames;
    /// <summary>Rocks settle, so the full set is dropped again at a fixed cadence in both arms.</summary>
    internal bool RespawnDue => _frame % RespawnFrames == 0;
    internal void BeginFrame()
    {
        _physicsMicroseconds = 0;
        _allocated = 0;
        _frameStarted = Stopwatch.GetTimestamp();
    }
    internal LooseBodyFleetStep Prepare(LooseBodyFleetOwner owner, Groundwork.Core.BarrierStamp stamp)
    {
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        long started = Stopwatch.GetTimestamp();
        var step = owner.Prepare(stamp);
        _physicsMicroseconds = Stopwatch.GetElapsedTime(started).TotalMicroseconds;
        _allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        return step;
    }
    internal void EndFrame(LooseBodyFleetStatistics statistics, bool committed)
    {
        double frame = Stopwatch.GetElapsedTime(_frameStarted).TotalMicroseconds;
        int index = _frame++ - WarmupFrames;
        if (index >= 0)
            _samples[index] = new(_physicsMicroseconds, frame, _allocated, statistics.Active, statistics.Sweeps, statistics.HeldBodies, committed);
    }
    internal void Write(TextWriter output, bool projectedContact)
    {
        if (!Complete) throw new InvalidOperationException("Loose-body measurement is incomplete.");
        output.WriteLine(FormattableString.Invariant(
            $"WP18 ROUTE projected={(projectedContact ? 1 : 0)} rocks={LooseBodyCheckpoint.MaximumBodies} warmup={WarmupFrames} frames={Frames} respawn={RespawnFrames}"));
        for (int i = 0; i < _samples.Length; i++)
        {
            var s = _samples[i];
            output.WriteLine(FormattableString.Invariant(
                $"WP18 FRAME {i} {s.Physics:F3} {s.Frame:F3} {s.Allocated} {s.Active} {s.Sweeps} {s.Held} {(s.Committed ? 1 : 0)}"));
        }
    }
}
