using System.Diagnostics;
using System.Globalization;
using Groundwork.Rendering.D3D12;

namespace WorldsYetUnseen.Client;

/// <summary>WYU_DIAG_GPU=&lt;file&gt; writes the GPU and CPU time of every drawn frame to a table when the game ends. Without it
/// the renderer takes no time stamps. The table holds the first 65,536 frames, and its first line counts those left out.</summary>
internal static class GpuFrameTimes
{
    private static readonly string? File = Environment.GetEnvironmentVariable("WYU_DIAG_GPU") is { Length: > 0 } file ? file : null;
    internal static D3D12FrameMeasurementTrace? Trace { get; } = File is null ? null : new(65_536);

    internal static void Write()
    {
        if (Trace is null)
            return;
        using var process = Process.GetCurrentProcess();
        var start = Stopwatch.GetTimestamp() - (long)((DateTime.Now - process.StartTime).TotalSeconds * Stopwatch.Frequency);
        using var output = new StreamWriter(File!, append: false);
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"seconds;gpu_ms;sequence;status;cpu_ms;dropped={Trace.DroppedCount}"));
        while (Trace.TryRead(out var row))
        {
            // A frame that was replaced or has no time stamps counts as -1.
            var gpu = row.GpuFrequency == 0 || row.FrameEnd <= row.FrameStart ? -1 : (row.FrameEnd - row.FrameStart) * 1000d / row.GpuFrequency;
            output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{(row.RecordBeginQpc - start) / (double)Stopwatch.Frequency:F4};{gpu:F4};{row.Sequence};{row.Status};{(row.SubmitEndQpc - row.RecordBeginQpc) * 1000d / Stopwatch.Frequency:F4}"));
        }
    }
}
