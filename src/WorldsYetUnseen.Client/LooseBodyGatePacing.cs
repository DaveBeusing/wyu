using System.Diagnostics;

namespace WorldsYetUnseen.Client;

/// <summary>Diagnostic wait between two WP18 gate ticks. <c>timer</c> resumes on any pool thread and is the measured default.
/// <c>thread</c> blocks, so consecutive ticks stay on one thread. <c>spin</c> also stays busy for a moment before each tick.</summary>
internal sealed class LooseBodyGatePacing
{
    private static readonly long SpinTicks = Stopwatch.Frequency / 1000;
    private readonly bool _block, _spin;

    internal LooseBodyGatePacing()
    {
        (_block, _spin) = Environment.GetEnvironmentVariable("WYU_WP18_GATE_PACING") switch
        {
            null or "" or "timer" => (false, false),
            "thread" => (true, false),
            "spin" => (true, true),
            _ => throw new ArgumentException("WYU_WP18_GATE_PACING must be timer, thread or spin.")
        };
    }

    internal ValueTask<bool> WaitAsync(PeriodicTimer cadence, CancellationToken token)
    {
        if (!_block) return cadence.WaitForNextTickAsync(token);
        bool running = cadence.WaitForNextTickAsync(token).AsTask().GetAwaiter().GetResult();
        if (_spin)
            for (long end = Stopwatch.GetTimestamp() + SpinTicks; Stopwatch.GetTimestamp() < end;) Thread.SpinWait(8);
        return new(running);
    }
}
