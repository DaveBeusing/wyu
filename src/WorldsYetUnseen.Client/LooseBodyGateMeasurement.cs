using System.Diagnostics;
using System.Runtime.InteropServices;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Client;

/// <summary>Preallocated WP18 gate samples. Host work and frame interval are separate; output follows the run.</summary>
internal sealed partial class LooseBodyGateMeasurement(int ticks)
{
    private readonly Sample[] _samples = new Sample[ticks];
    private int _count, _gen0, _gen1, _gen2;
    private long _started, _previous, _allocated;
    private double _physics, _interval, _paused;
    private int _collections;
    private uint _processor;
    private int _thread;
    private ulong _probe = 1;

    private readonly record struct Sample(double Physics, double Work, double Interval, long Allocated, double Paused, int Collections, int Active, int Sleeping,
        int Sweeps, int Held, bool Committed, int Rechecks, int Debt, uint Processor, int Thread, double Probe);

    internal void BeginFrame()
    {
        _started = Stopwatch.GetTimestamp();
        _interval = _previous == 0 ? 0 : Stopwatch.GetElapsedTime(_previous, _started).TotalMicroseconds;
        _previous = _started;
        _physics = 0;
        _allocated = 0;
        _paused = 0;
        _collections = 0;
        // Performance and efficiency cores differ in speed, so the timings need the processor that ran them.
        _processor = GetCurrentProcessorNumber();
        _thread = Environment.CurrentManagedThreadId;
    }
    /// <summary>Start of the latest tick, and the physics time of its step.</summary>
    internal long TickStarted => _started;
    internal double TickPhysics => _physics;
    /// <summary>Keeps work between two ticks, such as a terrain edit, out of the next frame interval.</summary>
    internal void ResumeInterval() => _previous = Stopwatch.GetTimestamp();
    internal LooseBodyFleetStep Prepare(LooseBodyFleetOwner owner, Groundwork.Core.BarrierStamp stamp)
    {
        // The thread's allocation counter also moves when a background collection pauses the process for the second time.
        // Neither of these reads allocates, and both stay outside the timed interval.
        int collections = GC.CollectionCount(0);
        var paused = GC.GetTotalPauseDuration();
        long allocated = GC.GetAllocatedBytesForCurrentThread(), started = Stopwatch.GetTimestamp();
        var step = owner.Prepare(stamp);
        _physics = Stopwatch.GetElapsedTime(started).TotalMicroseconds;
        _allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        _paused = (GC.GetTotalPauseDuration() - paused).TotalMicroseconds;
        _collections = GC.CollectionCount(0) - collections;
        return step;
    }
    internal double EndFrame() => Stopwatch.GetElapsedTime(_started).TotalMicroseconds;
    internal void Record(double work, LooseBodyFleetStatistics statistics, bool committed)
    {
        if (_count == 0) (_gen0, _gen1, _gen2) = (GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2));
        _samples[_count++] = new(_physics, work, _interval, _allocated, _paused, _collections, statistics.Active, statistics.Sleeping,
            statistics.Sweeps, statistics.HeldBodies, committed, statistics.WakeRechecks, statistics.WakeDebt, _processor, _thread, Probe());
    }
    /// <summary>A fixed chain of dependent multiplications outside the timed interval. Its duration follows the core clock,
    /// because it touches no memory.</summary>
    private double Probe()
    {
        ulong value = _probe;
        long started = Stopwatch.GetTimestamp();
        for (int i = 0; i < 8000; i++) value = value * 6364136223846793005UL + 1442695040888963407UL;
        double elapsed = Stopwatch.GetElapsedTime(started).TotalMicroseconds;
        _probe = value;
        return elapsed;
    }
    // Thread.GetCurrentProcessorId may return a cached, older processor.
    [LibraryImport("kernel32.dll")] private static partial uint GetCurrentProcessorNumber();
    internal void Write(TextWriter output)
    {
        if (_count != _samples.Length) throw new InvalidOperationException("Loose-body gate measurement is incomplete.");
        output.WriteLine($"WP18 GATE GC {GC.CollectionCount(0) - _gen0} {GC.CollectionCount(1) - _gen1} {GC.CollectionCount(2) - _gen2}");
        for (int i = 0; i < _samples.Length; i++)
        {
            var s = _samples[i];
            output.WriteLine(FormattableString.Invariant(
                $"WP18 GATE FRAME {i} {s.Physics:F3} {s.Work:F3} {s.Interval:F3} {s.Allocated} {s.Active} {s.Sleeping} {s.Sweeps} {s.Held} {(s.Committed ? 1 : 0)} {s.Rechecks} {s.Debt} {s.Processor} {s.Thread} {s.Probe:F3} {s.Paused:F3} {s.Collections}"));
        }
    }
}
