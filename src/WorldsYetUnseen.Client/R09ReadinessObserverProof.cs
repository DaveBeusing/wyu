namespace WorldsYetUnseen.Client;

// Synthetic contract controls only: no timers, renderer, native calls or scheduling claims.
internal static class R09ReadinessObserverProof
{
    internal static int Run()
    {
        Require(!R09ReadinessObserver.Enabled(null) && !R09ReadinessObserver.Enabled("") &&
            !R09ReadinessObserver.Enabled("0") && R09ReadinessObserver.Enabled("1"), "opt-in");
        foreach (var setting in new[] { "true", "2", " 1", "1 " })
        {
            try { R09ReadinessObserver.Enabled(setting); }
            catch (InvalidOperationException) { continue; }
            throw new InvalidOperationException("Malformed observer opt-in was accepted.");
        }

        R09ReadinessObserver.Row[] rows =
        [
            new(R09ObserverPhase.PollEntered, 101, 2, 20, 1),
            new(R09ObserverPhase.PollFalse, 102, 2, 20, 1),
            new(R09ObserverPhase.DelayRequested, 103, 2, 20, 1),
            new(R09ObserverPhase.DelayResumed, 180, 3, 30, 1),
            new(R09ObserverPhase.PollEntered, 181, 3, 30, 2),
            new(R09ObserverPhase.PollTrue, 182, 3, 30, 2)
        ];
        Require(Valid(rows), "ordered poll/delay with continuation migration");
        var notificationRows = rows.ToArray();
        notificationRows[2] = notificationRows[2] with { Phase = R09ObserverPhase.ReadinessWaitRequested };
        notificationRows[3] = notificationRows[3] with { Phase = R09ObserverPhase.ReadinessNotificationResumed };
        Require(Valid(notificationRows), "notification wake followed by fresh predicate");
        var healthRows = notificationRows.ToArray();
        healthRows[3] = healthRows[3] with { Phase = R09ObserverPhase.ReadinessTickResumed };
        Require(Valid(healthRows), "health tick wake is distinct from readiness notification");
        RejectMutation(notificationRows, 2, notificationRows[2] with { Phase = R09ObserverPhase.DelayRequested }, "notification wake without notification request");
        RejectMutation(notificationRows, 3, notificationRows[3] with { Phase = R09ObserverPhase.DelayResumed }, "timer wake after notification request");
        RejectMutation(notificationRows, 4, notificationRows[4] with { Phase = R09ObserverPhase.PollTrue }, "notification cannot replace fresh predicate entry");
        var mixedRows = notificationRows.ToArray();
        mixedRows[5] = mixedRows[5] with { Phase = R09ObserverPhase.PollFalse };
        Require(!Valid([.. mixedRows, new(R09ObserverPhase.DelayRequested, 183, 3, 30, 2),
            new(R09ObserverPhase.DelayResumed, 184, 3, 30, 2), new(R09ObserverPhase.PollEntered, 185, 3, 30, 3),
            new(R09ObserverPhase.PollTrue, 186, 3, 30, 3)], polls: 3), "mixed timer and notification histories");
        Require(Valid([new(R09ObserverPhase.PollEntered, 101, 2, 20, 1),
            new(R09ObserverPhase.PollTrue, 101, 2, 20, 1)], polls: 1), "immediate ready with equal QPC");
        Require(!Valid([]), "empty");
        Require(!Valid(rows, overflow: true) && !Valid(rows, captureFailed: true), "incomplete storage");
        Require(!Valid(rows, polls: 3), "poll count");
        Require(!Valid(rows, epoch: 0) && !Valid(rows, generation: 0) && !Valid(rows, frequency: 0) &&
            !Valid(rows, path: "Other"), "malformed identity/clock");
        Require(!Valid(rows, release: 102) && !Valid(rows, observed: 181), "original endpoint bracket");
        RejectMutation(rows, 1, rows[1] with { Phase = R09ObserverPhase.DelayResumed }, "missing predicate exit");
        RejectMutation(rows, 3, rows[3] with { Qpc = 102 }, "reversed QPC");
        RejectMutation(rows, 4, rows[4] with { ManagedThreadId = 0 }, "managed thread identity");
        RejectMutation(rows, 5, rows[5] with { OsThreadId = 0 }, "OS thread identity");
        RejectMutation(rows, 5, rows[5] with { OsThreadId = 31 }, "synchronous predicate thread mismatch");
        RejectMutation(rows, 5, rows[5] with { Poll = 1 }, "poll identity");
        RejectMutation(rows, 3, rows[3] with { Phase = R09ObserverPhase.Cancelled }, "cancelled delay cannot become ready");
        Require(!Valid(rows.AsSpan(0, 3).ToArray().Append(
            new(R09ObserverPhase.Cancelled, 104, 2, 20, 1)).ToArray(), polls: 1), "cancelled capture");
        Require(!Valid([new(R09ObserverPhase.PollEntered, 101, 2, 20, 1),
            new(R09ObserverPhase.PollFault, 102, 2, 20, 1),
            new(R09ObserverPhase.Faulted, 103, 2, 20, 1)], polls: 1), "predicate failure");

        // The original timeout check may evaluate ready and then the loop evaluates it again.
        var timeoutRows = rows.ToArray();
        timeoutRows[4] = timeoutRows[4] with { TimeoutCheck = true };
        timeoutRows[5] = timeoutRows[5] with { TimeoutCheck = true };
        Require(!Valid(timeoutRows), "timeout check alone is not the final loop observation");
        Require(Valid([.. timeoutRows, new(R09ObserverPhase.PollEntered, 183, 3, 30, 3),
            new(R09ObserverPhase.PollTrue, 184, 3, 30, 3)], polls: 3), "timeout boundary preserves extra predicate");
        Require(!Valid([.. rows, new(R09ObserverPhase.PollEntered, 183, 3, 30, 3),
            new(R09ObserverPhase.PollTrue, 184, 3, 30, 3)], polls: 3), "normal success must end polling");
        var stored = new R09ReadinessObserver("Movement", 1, 5);
        foreach (var row in rows)
            stored.Record(row);
        Require(stored.IsAttributable(100, 200), "bounded recorder positive");
        // Fill exactly Capacity records with a valid completed history, then prove overflow fails closed.
        var full = new R09ReadinessObserver("Recovery", 2, 8);
        for (var poll = 1; poll <= 63; poll++)
        {
            full.Record(new(R09ObserverPhase.PollEntered, 100 + poll * 4, 2, 20, poll));
            full.Record(new(R09ObserverPhase.PollFalse, 101 + poll * 4, 2, 20, poll));
            full.Record(new(R09ObserverPhase.DelayRequested, 102 + poll * 4, 2, 20, poll));
            full.Record(new(R09ObserverPhase.DelayResumed, 103 + poll * 4, 2, 20, poll));
        }
        full.Record(new(R09ObserverPhase.PollEntered, 356, 2, 20, 64, true));
        full.Record(new(R09ObserverPhase.PollTrue, 357, 2, 20, 64, true));
        full.Record(new(R09ObserverPhase.PollEntered, 358, 2, 20, 65));
        full.Record(new(R09ObserverPhase.PollTrue, 359, 2, 20, 65));
        Require(full.IsAttributable(100, 1000), "exact capacity");
        full.Record(new(R09ObserverPhase.PollEntered, 500, 2, 20, 66));
        Require(!full.IsAttributable(100, 1000), "overflow");
        Require(!R09ReadinessObserver.FlightEnabled(null) && !R09ReadinessObserver.FlightEnabled("0") &&
            R09ReadinessObserver.FlightEnabled("1"), "separate flight opt-in");
        Require(R09ReadinessObserver.CreateFlight(false, default) is null, "disabled flight allocates no recorder");
        var identity = new R09ReadinessObserver.FlightIdentity(3, 5, 0, 7);
        R09ReadinessObserver.Row[] flightRows =
        [
            new(R09ObserverPhase.SubmitEntered, 99, 2, 20, 0),
            new(R09ObserverPhase.SubmitReturned, 100, 2, 20, 0),
            .. rows
        ];
        Require(R09ReadinessObserver.ValidateFlight(identity, 10_000_000, 98, 200,
            flightRows, 2, false, false), "flight application submit then polling");
        Require(!Valid(rows, path: "FlightDiagnostic"), "flight cannot qualify R09");
        var flight = R09ReadinessObserver.CreateFlight(true, identity)!;
        foreach (var row in flightRows) flight.Record(row);
        Require(!flight.IsAttributable(98, 200), "flight recorder cannot certify R09");
        var misbound = new R09ReadinessObserver("Movement", 3, 5, identity);
        foreach (var row in rows) misbound.Record(row);
        Require(!misbound.IsAttributable(100, 200), "flight identity cannot credit a qualified path");
        var originalOutput = Console.Out;
        using (var output = new StringWriter())
        {
            try
            {
                Console.SetOut(output);
                misbound.TryWrite(100, 200);
            }
            finally { Console.SetOut(originalOutput); }
            const string prefix = "WYU R09 OBSERVER v1 ";
            var serialized = output.ToString().Trim();
            Require(serialized.StartsWith(prefix, StringComparison.Ordinal), "misbound output emitted");
            using var document = System.Text.Json.JsonDocument.Parse(serialized[prefix.Length..]);
            Require(!document.RootElement.GetProperty("Attributable").GetBoolean(),
                "serialized flight identity cannot certify R09");
        }
        var episodes = 0;
        Require(R09ReadinessObserver.SampleFlight(false, true, identity, ref episodes) is null && episodes == 0,
            "disabled sampling consumes no budget");
        Require(R09ReadinessObserver.SampleFlight(true, false, identity, ref episodes) is null && episodes == 0,
            "non Orbit or non waiting episode consumes no budget");
        for (var index = 0; index < R09ReadinessObserver.FlightEpisodeLimit; index++)
            Require(R09ReadinessObserver.SampleFlight(true, true, identity with { Sequence = (ulong)index + 1 },
                ref episodes) is not null, "admitted bounded episode");
        // Exhaustion must reject even a malformed identity without allocating/validating a new recorder.
        Require(R09ReadinessObserver.SampleFlight(true, true, default, ref episodes) is null &&
            episodes == R09ReadinessObserver.FlightEpisodeLimit, "exhausted flight sampling fails closed");
        var changedIdentity = identity with { TerrainRevision = 1, Sequence = 8 };
        Require(identity.TerrainRevision == 0 && identity.Sequence == 7 && changedIdentity.Sequence == 8,
            "revision and sequence identity immutable, revision zero allowed");
        foreach (var invalid in new[] { identity with { RendererEpoch = 0 }, identity with { Generation = 0 },
            identity with { Sequence = 0 } })
            Require(!R09ReadinessObserver.ValidateFlight(invalid, 10_000_000, 98, 200,
                flightRows, 2, false, false), "flight invalid identity");
        Require(!R09ReadinessObserver.ValidateFlight(identity, 10_000_000, 98, 200,
            flightRows, 2, true, false), "flight overflow fails closed");
        var reversed = flightRows.ToArray();
        reversed[1] = reversed[1] with { Qpc = 97 };
        Require(!R09ReadinessObserver.ValidateFlight(identity, 10_000_000, 98, 200,
            reversed, 2, false, false), "flight submit monotonic QPC");
        Require(!R09ReadinessObserver.ValidateFlight(identity, 10_000_000, 98, 200,
            flightRows, 2, false, true), "flight capture failure");
        for (var index = flightRows.Length; index <= R09ReadinessObserver.Capacity; index++)
            flight.Record(new(R09ObserverPhase.PollEntered, 201 + index, 2, 20, index));
        Require(!flight.IsAttributable(98, 1000), "overflow flight remains nonqualifying");
        Console.WriteLine("R09 readiness observer contract PASSED (synthetic; no runtime attribution).");
        return 0;
    }

    private static bool Valid(R09ReadinessObserver.Row[] rows, int polls = 2, bool overflow = false,
        bool captureFailed = false, string path = "Movement", ulong epoch = 1, ulong generation = 5,
        long frequency = 10_000_000, long release = 100, long observed = 200) =>
        R09ReadinessObserver.Validate(path, epoch, generation, frequency, release, observed,
            rows, polls, overflow, captureFailed);

    private static void RejectMutation(R09ReadinessObserver.Row[] rows, int index,
        R09ReadinessObserver.Row replacement, string label)
    {
        var copy = rows.ToArray();
        copy[index] = replacement;
        Require(!Valid(copy), label);
    }

    private static void Require(bool condition, string label)
    {
        if (!condition)
            throw new InvalidOperationException("R09 observer contract failed: " + label);
    }
}
