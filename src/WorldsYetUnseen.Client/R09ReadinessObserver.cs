using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WorldsYetUnseen.Client;

[JsonConverter(typeof(JsonStringEnumConverter<R09ObserverPhase>))]
internal enum R09ObserverPhase
{
    PollEntered, PollFalse, PollTrue, PollFault, DelayRequested, DelayResumed, Cancelled, Faulted,
    SubmitEntered, SubmitReturned, ReadinessWaitRequested, ReadinessNotificationResumed, ReadinessTickResumed
}

// Diagnostic only. One async host operation writes sequentially, possibly on different threads.
// Storage is allocated before ReleaseRequested; overflow never grows it or changes readiness.
internal sealed partial class R09ReadinessObserver
{
    internal const int Capacity = 256;
    internal const int FlightEpisodeLimit = 8;

    internal static R09ReadinessObserver? SampleFlight(bool enabled, bool eligible,
        FlightIdentity identity, ref int episodes)
    {
        if (!enabled || !eligible || episodes >= FlightEpisodeLimit)
            return null;
        var observer = CreateFlight(true, identity);
        episodes++;
        return observer;
    }
    private readonly Row[] _rows = new Row[Capacity];
    private readonly string _path;
    private readonly ulong _epoch, _generation;
    private readonly long _frequency;
    private readonly FlightIdentity? _flight;

    // Application identity only: this is not a native submission receipt or R09 gate.
    internal readonly record struct FlightIdentity(ulong RendererEpoch, ulong Generation,
        ulong TerrainRevision, ulong Sequence);

    internal static bool FlightEnabled(string? setting) => setting switch
    {
        null or "" or "0" => false,
        "1" => true,
        _ => throw new InvalidOperationException("WYU_FLIGHT_OBSERVER_TRACE must be 0 or 1.")
    };

    internal static R09ReadinessObserver? CreateFlight(bool enabled, FlightIdentity identity)
    {
        if (!enabled)
            return null;
        if (!ValidFlightIdentity(identity))
            throw new InvalidOperationException("Invalid flight observer identity.");
        return new("FlightDiagnostic", identity.RendererEpoch, identity.Generation, identity);
    }

    internal static bool ValidFlightIdentity(FlightIdentity identity) =>
        identity.RendererEpoch != 0 && identity.Generation != 0 && identity.Sequence != 0;

    private int _count, _pollCount;
    private bool _overflow, _captureFailed, _timeoutCheck;

    internal R09ReadinessObserver(string path, ulong epoch, ulong generation, FlightIdentity? flight = null)
    {
        _flight = flight;
        _path = path;
        _epoch = epoch;
        _generation = generation;
        _frequency = Stopwatch.Frequency;
    }

    internal static bool Enabled(string? setting) => setting switch
    {
        null or "" or "0" => false,
        "1" => true,
        _ => throw new InvalidOperationException("WYU_R09_OBSERVER_TRACE must be 0 or 1.")
    };

    internal static R09ReadinessObserver? Create(string path, ulong epoch, ulong generation)
    {
        if (!Enabled(Environment.GetEnvironmentVariable("WYU_R09_OBSERVER_TRACE")))
            return null;
        if (!ValidIdentity(path, epoch, generation, Stopwatch.Frequency))
            throw new InvalidOperationException("Invalid R09 observer identity.");
        return new(path, epoch, generation);
    }

    internal bool Check(Func<bool> ready, bool timeoutCheck = false)
    {
        _timeoutCheck = timeoutCheck;
        RecordLive(R09ObserverPhase.PollEntered);
        try
        {
            var result = ready();
            RecordLive(result ? R09ObserverPhase.PollTrue : R09ObserverPhase.PollFalse);
            return result;
        }
        catch
        {
            RecordLive(R09ObserverPhase.PollFault);
            throw;
        }
    }

    internal void RecordLive(R09ObserverPhase phase)
    {
        try
        {
            Record(new(phase, Stopwatch.GetTimestamp(), Environment.CurrentManagedThreadId, GetCurrentThreadId(),
                phase == R09ObserverPhase.PollEntered ? _pollCount + 1 : _pollCount, _timeoutCheck));
        }
        catch (Exception)
        {
            // An optional diagnostic failure must not change the original wait/exception.
            _captureFailed = true;
        }
    }

    internal void Record(Row row)
    {
        if (row.Phase == R09ObserverPhase.PollEntered)
            _pollCount++;
        if (_count == _rows.Length)
        {
            _overflow = true;
            return;
        }
        _rows[_count++] = row;
    }

    internal readonly record struct Row(R09ObserverPhase Phase, long Qpc, int ManagedThreadId, uint OsThreadId,
        int Poll, bool TimeoutCheck = false);

    internal bool IsAttributable(long releaseRequested, long observedReady) =>
        _flight is null && Validate(_path, _epoch, _generation, _frequency, releaseRequested, observedReady,
            _rows.AsSpan(0, _count), _pollCount, _overflow, _captureFailed);

    internal static bool ValidIdentity(string path, ulong epoch, ulong generation, long frequency) =>
        path is "Movement" or "FirstEdit" or "Recovery" && epoch != 0 && generation != 0 && frequency > 0;

    // Pure validation also serves synthetic contract controls; it never queries native thread identity.
    internal static bool Validate(string path, ulong epoch, ulong generation, long frequency,
        long releaseRequested, long observedReady, ReadOnlySpan<Row> rows, int pollCount, bool overflow, bool captureFailed)
    {
        if (!ValidIdentity(path, epoch, generation, frequency) || releaseRequested <= 0 ||
            observedReady < releaseRequested || rows.IsEmpty || rows.Length > Capacity || overflow || captureFailed)
            return false;
        var polls = 0;
        var previousQpc = releaseRequested;
        R09ObserverPhase? previous = null;
        var timeoutCheck = false;
        var pollManagedThread = 0;
        uint pollOsThread = 0;
        bool? notificationWait = null;
        foreach (var row in rows)
        {
            if (row.Qpc < previousQpc || row.Qpc > observedReady || row.ManagedThreadId <= 0 || row.OsThreadId == 0)
                return false;
            var allowed = previous switch
            {
                null => row.Phase == R09ObserverPhase.PollEntered && !row.TimeoutCheck,
                R09ObserverPhase.PollEntered => row.Phase is R09ObserverPhase.PollFalse or R09ObserverPhase.PollTrue or R09ObserverPhase.PollFault,
                R09ObserverPhase.PollFalse => timeoutCheck ? row.Phase == R09ObserverPhase.Faulted
                    : row.Phase is R09ObserverPhase.DelayRequested or R09ObserverPhase.ReadinessWaitRequested or R09ObserverPhase.Faulted,
                R09ObserverPhase.PollTrue => timeoutCheck && row.Phase == R09ObserverPhase.PollEntered && !row.TimeoutCheck,
                R09ObserverPhase.DelayRequested => row.Phase is R09ObserverPhase.DelayResumed or R09ObserverPhase.Cancelled or R09ObserverPhase.Faulted,
                R09ObserverPhase.DelayResumed => row.Phase is R09ObserverPhase.PollEntered or R09ObserverPhase.Faulted,
                R09ObserverPhase.ReadinessWaitRequested => row.Phase is R09ObserverPhase.ReadinessNotificationResumed or
                    R09ObserverPhase.ReadinessTickResumed or R09ObserverPhase.Cancelled or R09ObserverPhase.Faulted,
                R09ObserverPhase.ReadinessNotificationResumed or R09ObserverPhase.ReadinessTickResumed =>
                    row.Phase is R09ObserverPhase.PollEntered or R09ObserverPhase.Faulted,
                R09ObserverPhase.PollFault => row.Phase == R09ObserverPhase.Faulted,
                _ => false
            };
            if (!allowed)
                return false;
            if (row.Phase is R09ObserverPhase.DelayRequested or R09ObserverPhase.ReadinessWaitRequested)
            {
                var notification = row.Phase == R09ObserverPhase.ReadinessWaitRequested;
                if (notificationWait is { } previousKind && previousKind != notification)
                    return false;
                notificationWait = notification;
            }
            if (row.Phase == R09ObserverPhase.PollEntered)
            {
                polls++;
                timeoutCheck = row.TimeoutCheck;
                pollManagedThread = row.ManagedThreadId;
                pollOsThread = row.OsThreadId;
            }
            else if (row.TimeoutCheck != timeoutCheck)
                return false;
            if (row.Phase is R09ObserverPhase.PollFalse or R09ObserverPhase.PollTrue or R09ObserverPhase.PollFault &&
                (row.ManagedThreadId != pollManagedThread || row.OsThreadId != pollOsThread))
                return false;
            if (row.Poll != polls)
                return false;
            previous = row.Phase;
            previousQpc = row.Qpc;
        }
        return previous == R09ObserverPhase.PollTrue && !timeoutCheck && polls == pollCount;
    }

    internal static bool ValidateFlight(FlightIdentity identity, long frequency, long started, long ended,
        ReadOnlySpan<Row> rows, int pollCount, bool overflow, bool captureFailed)
    {
        if (!ValidFlightIdentity(identity) || started <= 0 || rows.Length < 4 || rows.Length > Capacity ||
            rows[0].Phase != R09ObserverPhase.SubmitEntered || rows[1].Phase != R09ObserverPhase.SubmitReturned ||
            rows[0].Poll != 0 || rows[1].Poll != 0 || rows[0].TimeoutCheck || rows[1].TimeoutCheck ||
            rows[0].Qpc < started || rows[1].Qpc < rows[0].Qpc ||
            rows[0].ManagedThreadId <= 0 || rows[0].OsThreadId == 0 ||
            rows[0].ManagedThreadId != rows[1].ManagedThreadId || rows[0].OsThreadId != rows[1].OsThreadId)
            return false;
        // Reuse only the existing poll/delay grammar. The actual identity stays FlightDiagnostic,
        // which Validate and IsAttributable reject; this result cannot admit any R09 gate.
        return Validate("Movement", identity.RendererEpoch, identity.Generation, frequency,
            rows[1].Qpc, ended, rows[2..], pollCount, overflow, captureFailed);
    }

    internal void TryWriteFlight(long started, long ended, ulong presentedSequence, string? applicationSubmission)
    {
        if (_flight is not { } identity)
            return;
        try
        {
            var rows = _rows.AsSpan(0, _count);
            Console.WriteLine("WYU FLIGHT OBSERVER v1 " + JsonSerializer.Serialize(new
            {
                Path = _path, Identity = identity, Frequency = _frequency,
                Started = started, Ended = ended, PresentedSequence = presentedSequence,
                ApplicationSubmission = applicationSubmission,
                PollCount = _pollCount, Overflow = _overflow, CaptureFailed = _captureFailed,
                DiagnosticOnly = true, Attributable = false,
                Phase = "Orbit", SamplingBudget = FlightEpisodeLimit,
                Complete = applicationSubmission is "Accepted" or "Replaced" && presentedSequence >= identity.Sequence &&
                    ValidateFlight(identity, _frequency, started, ended, rows, _pollCount, _overflow, _captureFailed),
                Instrumented = true, Rows = rows.ToArray()
            }));
        }
        catch (Exception) { /* Optional reporting must preserve the original outcome. */ }
    }

    internal void TryWrite(long releaseRequested, long observedReady)
    {
        // Called only after the ORIGINAL ObservedReady stamp. Serialization is outside its interval.
        try
        {
            if (observedReady <= 0)
                return;
            var rows = _rows.AsSpan(0, _count);
            var attributable = IsAttributable(releaseRequested, observedReady);
            Console.WriteLine("WYU R09 OBSERVER v1 " + JsonSerializer.Serialize(new
            {
                Path = _path, RendererEpoch = _epoch, Generation = _generation, Frequency = _frequency,
                ReleaseRequested = releaseRequested, ObservedReady = observedReady, PollCount = _pollCount,
                Overflow = _overflow, CaptureFailed = _captureFailed, Attributable = attributable,
                Instrumented = true, Rows = rows.ToArray()
            }));
        }
        catch (Exception)
        {
            // Logging must not mask route failures or turn a successful original wait into a failure.
        }
    }

    [LibraryImport("kernel32.dll")]
    private static partial uint GetCurrentThreadId();
}
