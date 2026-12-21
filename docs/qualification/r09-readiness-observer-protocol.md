# Explicit R09 readiness observation

## Native preparation notifications

The normal terrain-upload path and the R09 held-upload path use the renderer's
generation-bound native-preparation notification. A notification wakes the operation;
the existing current-candidate readiness predicate still determines success. The shared
event-assisted wait retains the 8 ms health fallback, the 30-second budget, caller
cancellation and cleanup of its losing waiter/tick. Readiness can complete before that
health tick. Coordinator-only invalidation still requires this bounded fallback.

The optional observer distinguishes `ReadinessWaitRequested`,
`ReadinessNotificationResumed` and `ReadinessTickResumed`. Every wake is followed by a
fresh predicate check; none of those phases certifies readiness itself. The decoder
keeps old `DelayRequested`/`DelayResumed` histories and their existing fields unchanged,
reports notification and health-tick wakes separately, and rejects mixed wait protocols
or a wake that bypasses the predicate. Original release, native-ready and observed-ready
stamps remain in their original positions; both 50 ms endpoints are unchanged.

The motivating retained installed cohort has 180 measured observations at engine
`25f93b5` / client `7c1081f5`. Across its separate mode/path cells, median observation lag
is 5.88–6.77 ms versus 1.15–2.05 ms native preparation. This supports removing the
readiness polling quantum; it does not attribute the historical 134.6177/72.4709 ms
failures or qualify a new binary. New-package builds, independent reviews and required
CI must pass before requesting a fresh targeted reference window.

## Retained observer protocol

This diagnostic closes the transport/parser gap exposed by the retained successful app run
whose wrapper rejected the additional WYU R09 OBSERVER v1 rows. That original wrapper failure
remains recorded; no app rerun or historical acceptance is inferred from this parser change.

Measure-WyuR09.ps1 accepts -ReadinessObserverTrace only with -UploadLatencyTrace.
-PreparationTrace remains independent and retains its existing upload-trace dependency.
The default parser still rejects observer rows. The explicit path validates all three records
before accepting that additional family; no other unknown family is admitted.

The native PowerShell decoder reads bounded strict UTF-8 bytes with physical LF/CRLF records,
rejects alternate separators and bare CR, and validates exact fields, JSON duplicates/types,
state transitions, poll/thread identities and original upload/held/identity endpoints.
Successful PollTrue records cannot precede NativeReadyWritten: the producer records the stamp
under the same volume lock used by the readiness predicate. No such ordering is imposed on
poll entry, false observations or delay stamps. Immediate success, equal QPCs and thread
migration across await boundaries remain valid.

Outputs are explicit instrumented diagnostics. NativeReadyWithinDelay and poll segments are
derived observations, not GPU completion, Present, physical display or historical causality.
The original twelve numeric limits, interval definitions, sample/warmup logic, retention,
recovery, installer checks and both 50 ms endpoints remain unchanged. No busy wait or new
readiness authority is introduced.

The byte-exact fixture scripts/fixtures/r09-readiness-observer-retry.stdout has SHA256
E8A8F09F0CBB20CBBB9F3A392C614D470E801813C69CD971A71FE4FDB0D5EB81. It is the existing
instrumented source-cohort sample from 10 December; it is not a new installed qualification.
The decoder and protocol controls compare the original fields and actual twelve decisions
against that same log with only its three validated observer rows removed. They also cover
legacy rejection, unsupported/malformed records, contradictory successful polls, helper hash
mismatch, UTF-8/separators, bounds and output provenance.

Required focused checks:

- scripts/Test-R09ReadinessObserver.ps1
- scripts/Test-R09ReadinessObserverProtocol.ps1
- existing historical latency, preparation-protocol and comparison-protocol checks

Authored controls are not execution evidence. Final results belong to the exact tested commit
and required consumer CI. Full R09/reference qualification stays BLOCKED; historical
134.6177/72.4709 ms failures and #214/#226 runtime NO-GO remain unchanged.
## Targeted execution checkpoint · 11 December 2026

Against WYU master b79cb5c, the actual parser/protocol test passed 14 controls,
including exact original-field and twelve-decision parity. Existing historical-latency
controls still reject 134.6177/72.4709 ms against 50 ms; preparation protocol passed
14 controls with 85 original intervals, and comparison/upload controls passed 72/42.
The first complete-fixture test invocation failed because its preparation flag was
missing. The corrected test enables every declared family, separately proves that
observer does not require preparation, and checks intended rejection messages.
The failed attempt remains retained. No app or historical qualification was repeated.
