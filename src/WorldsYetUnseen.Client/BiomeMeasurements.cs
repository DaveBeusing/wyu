using System.Diagnostics;
using System.Runtime;
using System.Runtime.InteropServices;

namespace WorldsYetUnseen.Client;

// Opt-in output for repeatable Windows smoke replays.
internal static partial class BiomeMeasurements
{
    private static readonly string? Mode = Environment.GetEnvironmentVariable("WYU_WP13_MEASURE");
    internal static bool Enabled => Mode is "on" or "off";
    internal static bool UseBiomes => Mode != "off";
    internal static long Start() => Enabled ? Stopwatch.GetTimestamp() : 0;

    internal readonly record struct BuildSample(long Started, long Allocated, ulong Cycles, int Collections);

    internal static BuildSample StartBuild() => !Enabled ? default :
        new(Stopwatch.GetTimestamp(), GC.GetAllocatedBytesForCurrentThread(), ThreadCycles(), Collections());

    internal static void WriteBuild(string phase, BuildSample sample)
    {
        if (sample.Started == 0)
            return;
        var end = Stopwatch.GetTimestamp();
        var cycles = ThreadCycles() - sample.Cycles;
        var collections = Collections() - sample.Collections;
        var bytes = GC.GetAllocatedBytesForCurrentThread() - sample.Allocated;
        WriteInterval(phase, sample.Started, end);
        Console.WriteLine(FormattableString.Invariant($"WP13 ALLOC {phase} {bytes}"));
        Console.WriteLine(FormattableString.Invariant($"WP13 CPU {phase} {cycles} {collections}"));
    }

    internal readonly record struct StopSample(long Started, long Methods, TimeSpan Compilation);

    internal static StopSample StartStop() => !Enabled ? default :
        new(Stopwatch.GetTimestamp(), JitInfo.GetCompiledMethodCount(), JitInfo.GetCompilationTime());

    /// <summary>Also counts compiled methods, because the first stop of a process runs code that was never compiled. The counts
    /// include every thread, so they are an upper bound.</summary>
    internal static void WriteStop(string phase, StopSample sample)
    {
        if (sample.Started == 0)
            return;
        var end = Stopwatch.GetTimestamp();
        var methods = JitInfo.GetCompiledMethodCount() - sample.Methods;
        var compilation = JitInfo.GetCompilationTime() - sample.Compilation;
        WriteInterval(phase, sample.Started, end);
        Console.WriteLine(FormattableString.Invariant($"WP13 JIT {phase} {methods} {compilation.TotalMilliseconds:F6}"));
    }

    private static int Collections() => GC.CollectionCount(0);
    private static ulong ThreadCycles() => QueryThreadCycleTime((nint)(-2), out var cycles) != 0 ? cycles : 0;

    [LibraryImport("kernel32.dll")]
    private static partial int QueryThreadCycleTime(nint thread, out ulong cycles);

    internal static void WritePipelines(Groundwork.Rendering.D3D12.D3D12PipelineTrace? trace)
    {
        if (trace is null)
            return;
        var records = trace.Read(out var dropped);
        Console.WriteLine(FormattableString.Invariant($"WP13 PIPELINES {records.Length} dropped {dropped}"));
        foreach (var record in records)
            WriteInterval("pipeline:" + record.Shader, record.StartedQpc, record.FinishedQpc);
    }

    /// <summary>Splits every renderer stop at the boundaries of the engine. Written after the last renderer has stopped.</summary>
    internal static void WriteTeardowns(Groundwork.Rendering.D3D12.D3D12NativePresentTrace? trace)
    {
        if (trace is null)
            return;
        var records = trace.ReadTeardowns(out var dropped);
        Console.WriteLine(FormattableString.Invariant($"WP13 TEARDOWNS {records.Length} dropped {dropped}"));
        foreach (var record in records)
        {
            WriteInterval("teardown:queue", record.StartedQpc, record.QueueSettledQpc);
            WriteInterval("teardown:watchdog", record.QueueSettledQpc, record.WatchdogStoppedQpc);
            WriteInterval("teardown:swap-chain", record.WatchdogStoppedQpc, record.SwapChainReleasedQpc);
            WriteInterval("teardown:target", record.SwapChainReleasedQpc, record.TargetReleasedQpc);
            WriteInterval("teardown:resources", record.TargetReleasedQpc, record.GpuReleasedQpc);
            WriteInterval("teardown:finish", record.GpuReleasedQpc, record.ReadyToSettleQpc);
        }
    }

    internal static void Write(string phase, long start)
    {
        if (start != 0)
            WriteInterval(phase, start, Stopwatch.GetTimestamp());
    }

    private static void WriteInterval(string phase, long start, long end)
    {
        Console.WriteLine(FormattableString.Invariant($"WP13 METRIC {phase} {Stopwatch.GetElapsedTime(start, end).TotalMilliseconds:F6}"));
        Console.WriteLine(FormattableString.Invariant($"WP13 QPC {Environment.ProcessId} {phase} {start} {end}"));
    }
}
