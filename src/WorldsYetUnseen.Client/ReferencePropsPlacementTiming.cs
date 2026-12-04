using System.Diagnostics;
using Groundwork.Rendering;

namespace WorldsYetUnseen.Client;

internal sealed partial class ReferenceProps
{
    private const int PlacementTimingLimit = 2048;
    private static int _processPlacementTimingCount;
    private PlacementTiming?[]? _placementTimings;
    private int _placementTimingCount;
    private long _omittedPlacementTimings;

    private PlacementTiming? BeginPlacementTiming(List<PropCellRequest> requests, bool hasGate)
    {
        if (!EnableQualificationReceipts) return null;
        // Bound all instances collectively, including cancelled and failed jobs.
        int reserved = Volatile.Read(ref _processPlacementTimingCount);
        while (true)
        {
            if (reserved >= PlacementTimingLimit)
            {
                if (_omittedPlacementTimings < long.MaxValue) _omittedPlacementTimings++;
                return null;
            }
            int observed = Interlocked.CompareExchange(ref _processPlacementTimingCount, reserved + 1, reserved);
            if (observed == reserved) break;
            reserved = observed;
        }
        _placementTimings ??= new PlacementTiming?[PlacementTimingLimit];
        var timing = new PlacementTiming(_placementTimingCount, requests.ToArray(), hasGate, Stopwatch.GetTimestamp());
        _placementTimings[_placementTimingCount++] = timing;
        return timing;
    }

    internal object PlacementTimingSnapshot()
    {
        if (!EnableQualificationReceipts || _running is not null || _pending is not null)
            throw new InvalidOperationException("Placement timing requires enabled qualification and drained workers.");
        return new
        {
            schemaVersion = 1,
            status = _omittedPlacementTimings != 0 ? "INCOMPLETE: bounded sample storage exhausted"
                : _placementTimingCount == 0 ? "UNAVAILABLE: no accepted placement jobs" : "AVAILABLE",
            clock = "Stopwatch monotonic QPC", frequency = Stopwatch.Frequency,
            sampleLimitPerProcess = PlacementTimingLimit, omittedJobs = _omittedPlacementTimings,
            scope = "accepted ReferenceProps request batches; queue ends at worker entry; gate wait is deliberate; sample interval is elapsed worker time, not thread CPU time",
            samples = _placementTimings?.Take(_placementTimingCount).ToArray() ?? [],
        };
    }

    // Owner-thread admission, then a single worker writer. Snapshot occurs only
    // after awaiting/draining the task, which publishes all worker timestamp writes.
    private sealed class PlacementTiming(int job, PropCellRequest[] requests, bool hasGate, long acceptedQpc)
    {
        public int Job { get; } = job;
        public PropCellRequest[] Requests { get; } = requests;
        public bool HasDeliberateGate { get; } = hasGate;
        public long AcceptedQpc { get; } = acceptedQpc;
        public long? WorkerStartQpc { get; private set; }
        public long? GateStartQpc { get; private set; }
        public long? GateEndQpc { get; private set; }
        public long? SampleStartQpc { get; private set; }
        public long? SampleEndQpc { get; private set; }
        public long? TerminalQpc { get; private set; }
        public string Outcome { get; private set; } = "Pending";

        internal void WorkerStarted() => WorkerStartQpc = Stopwatch.GetTimestamp();
        internal void GateStarted() => GateStartQpc = Stopwatch.GetTimestamp();
        internal void GateFinished() => GateEndQpc = Stopwatch.GetTimestamp();
        internal void SampleStarted() => SampleStartQpc = Stopwatch.GetTimestamp();
        internal void SampleFinished() => SampleEndQpc = Stopwatch.GetTimestamp();
        internal void SetOutcome(string value) => Outcome = value;
        internal void WorkerFinished()
        {
            long ended = Stopwatch.GetTimestamp();
            TerminalQpc = ended;
            if (Outcome == "Pending") Outcome = "Completed";
        }
        internal void FinishUnstarted(string outcome)
        {
            if (TerminalQpc.HasValue) return;
            // Task cancellation before delegate entry has no worker/gate/sample interval.
            TerminalQpc = Stopwatch.GetTimestamp();
            Outcome = outcome;
        }
    }
}
