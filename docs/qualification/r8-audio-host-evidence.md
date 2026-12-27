# R8 audio host observations

Refs: DaveBeusing/Groundwork#217 and DaveBeusing/wyu#113.

The existing material footsteps, positioned craft sound, cave gains, rebase and Save/Continue implementations are retained. The combined deterministic audio proof remains scoped to its separate terrain/machine fixtures. Existing mixer and Start/prefill recovery proofs are reused.

## Optional collection

Use the existing playable modes with separate isolated save roots:

```powershell
$env:WYU_AUDIO_ACCEPTANCE_OUTPUT = 'D:\R8\fresh-evidence-root'
WorldsYetUnseen.Client.exe --spatial-audio-preview D:\R8\walking-world
WorldsYetUnseen.Client.exe --preview-spatial-audio --modular-test-craft D:\R8\craft-world hardware
```

Create the absolute local evidence root beforehand. Each audio runtime claims a new `audio-<pid>-<session>` directory; existing paths and reparse ancestors are rejected. At most eight evidence sessions are admitted per process. The setting is process-local; do not persist it in user/system environment settings.

The collector is inactive unless explicitly requested. It records on the host producer, with no callback instrumentation, extra barriers, new awaits or mixer policy changes. It owns fixed arrays for 65,536 samples of each timing scope, 4,096 sampled producer commands and 64 host-observed output-state transitions. Overflow, invalid values and unavailable zero-sample timing are explicit.

`report.json` is published once after successful audio-owner shutdown. A stop timeout preserves the existing retry owner and produces no final timing report. Reporting errors are separate diagnostics; no existing report is overwritten. Loaded client/gameplay/audio/platform module identities bind the observation to its binaries. Verify installed payload and package/content receipts independently before an installed run.

## Interpretation

- `coreTick`: committed Core-tick attempt including its committed audio submission. It excludes cadence wait, render submission, menu/save/rebase host work and later optional prop warmup. This is not a renderer frame-gap measurement.
- `singleTickHostIteration`: iterations whose committed tick advanced exactly once, including ordinary host work. Menu/save/rebase/other iterations are counted separately. It is not a pure simulation budget.
- Terrain counts are **accepted terrain brick requests after evidence activation**, taken only after the existing sole staging callback accepts. They are not resource deltas, generation counts or requests initiated by audio. Concurrent admissions observed across an audio-owner call do not establish causal attribution.
- Producer commands record requested/admitted positions, levels, sounds and cave gains. Continuous listener/machine-position/ambience updates are sampled; counts retain all calls. These records are expected-command evidence, not rendered per-voice pan/gain or audible-playback evidence.
- Output-state changes are host observations. Final callback statistics belong to the latest negotiated device session, not a reconstruction of earlier sessions. Read them only after `Stopped`; the live mixer voice array is never scanned by this collector.
- A report or a zero process exit is not automatic feature, installed, device, timing or playback qualification. Preserve failures and raw data, and apply the original issue budgets to appropriately scoped observations.

## Shared acceptance disposition

Use one coordinated R8 packet for engine and game. Preserve the existing six physical MMCSS/device arms and the merged offline recovery evidence; do not rerun them without relevant change.

The Owner explicitly waived the S0 test on 27 December 2026. Record **WAIVED(owner) / NOT RUN**, not a measured S0 pass. No further S0 tests are part of this work. Physical unplug/replug remains blocked by the available hardware; a software disable is not a physical substitute.

Remaining installed evidence includes actual positioned playback/transition comparison, game operation across available device changes and real game/CPU load, exact candidate provenance, and honest Core-tick/callback observations. Producer logs alone do not close these gates. No engine package pins, lockfiles, CI or terrain/physics/save semantics change here.

