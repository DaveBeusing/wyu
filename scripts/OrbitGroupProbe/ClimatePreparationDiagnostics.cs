using System.Diagnostics;
using System.Diagnostics.Tracing;

// Explicit running-attach diagnostic only. No singleton: the ordinary gate never creates an EventSource.
[EventSource(Name = "WorldsYetUnseen-ClimatePreparation")]
internal sealed class ClimatePreparationDiagnostics : EventSource
{
    private readonly int ownerThread = Environment.CurrentManagedThreadId;

    internal ClimatePreparationDiagnostics() : base(EventSourceSettings.ThrowOnEventWriteErrors) { }

    [NonEvent]
    internal static void RequireRunningAttachEnvironment()
    {
        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DOTNET_DiagnosticPorts")) ||
            !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DOTNET_DefaultDiagnosticPortSuspend")))
            throw new InvalidOperationException("INVALID: phase diagnostics require running attach without inherited diagnostic suspension.");
    }

    [NonEvent]
    internal void WaitForCollector()
    {
        RequireOwnerThread();
        var started = Stopwatch.GetTimestamp();
        while (true)
        {
            if (Stopwatch.GetElapsedTime(started).TotalSeconds >= 10)
                throw new InvalidOperationException("INVALID: phase collector was not enabled within ten seconds.");
            if (IsEnabled(EventLevel.Informational, EventKeywords.None)) break;
            Thread.Sleep(10);
        }
        Clock(Stopwatch.Frequency, Stopwatch.GetTimestamp(), 1);
    }

    // Both events are emitted after the existing end timestamp and allocation/GC counters.
    // Payload times describe earlier work; event emission time does not describe the phase boundary.
    [Event(1, Level = EventLevel.Informational)]
    public void WindowStart(long windowId, long executeStartQpc, long executeEndQpc)
    {
        RequireOwnerThread();
        WriteEvent(1, windowId, executeStartQpc, executeEndQpc);
    }

    [Event(2, Level = EventLevel.Informational)]
    public void WindowEnd(long windowId, long packingStartQpc, long packingEndQpc)
    {
        RequireOwnerThread();
        WriteEvent(2, windowId, packingStartQpc, packingEndQpc);
    }

    [Event(3, Level = EventLevel.Informational)]
    public void Clock(long frequency, long observedQpc, long schema)
    {
        RequireOwnerThread();
        WriteEvent(3, frequency, observedQpc, schema);
    }

    [NonEvent]
    private void RequireOwnerThread()
    {
        if (Environment.CurrentManagedThreadId != ownerThread)
            throw new InvalidOperationException("INVALID: phase markers must be emitted on the owning main thread.");
    }
}
