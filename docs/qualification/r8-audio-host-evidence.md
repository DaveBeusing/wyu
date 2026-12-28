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


## Combined engine and game evidence map · 28 December 2026

This is the shared R8 acceptance packet for Groundwork #217 and WYU #113.
It reuses the following observations within their original boundaries; no new
physical run or installed-candidate qualification is asserted.

| Requirement | Reused evidence | Disposition and remaining boundary |
| --- | --- | --- |
| Callback and output priority | [Groundwork #415](https://github.com/DaveBeusing/Groundwork/pull/415), six physical timing arms, 10 ms device period, fill p99 at most 77 µs, no empty wakes | Scoped device timing passed; this is not installed gameplay under load or audible quality acceptance. |
| Endpoint recovery and ownership | [Groundwork #432](https://github.com/DaveBeusing/Groundwork/pull/432), [#437](https://github.com/DaveBeusing/Groundwork/pull/437), [#441](https://github.com/DaveBeusing/Groundwork/pull/441) | Start/prefill/default-notification negative cases and cleanup tests passed in their respective builds. Do not repeat unchanged offline cases. |
| Real default-output migration | Retained 27 December physical packet, package `0.1.0-dev.52150003095.1`, source `1b49504c41f6d3b96fc114c391ae811e51e35786` | Silent WASAPI migration Cirrus to NVIDIA to Cirrus was observed, with 5,266 successful fills and zero failed fills. The original helper exited 1 after restoration failed; eventual exact settings restoration and clean shutdown are separate later evidence. This does not establish positioned playback or game behavior. |
| Suspend/resume | Same physical packet and package; retained OS power events and process observations | Audio reopened in the same process after observed S4, with 11,492 total successful fills and zero failed fills. The original trial exited 1. Intended S0 was not observed, so this is not an S0 pass. S0 remains **WAIVED(owner) / NOT RUN**. |
| Actual physical disconnect/reconnect | Only built-in audio available | **BLOCKED**; no simulated or software-disabled endpoint substitutes for unplug/replug. |
| Gameplay trace and collection | Existing combined material/machine/cave and Save/Continue proofs; [WYU #284](https://github.com/DaveBeusing/wyu/pull/284) | Deterministic commands and bounded host observations are available. Separate terrain and craft modes remain separate fixtures; producer intent is not rendered pan/gain or audible playback. |
| Installed mute interaction | Retained 27 December continuation; [WYU #291](https://github.com/DaveBeusing/wyu/pull/291) corrects publication retry and conflicting accessibility evidence | **BLOCKED / NOT RUN**: the installed run stopped at world-menu input, with zero mute commands and no audio report. Exit 0 and successful cleanup do not establish mute. No live acceptance transfers to the corrected source binary. |

Raw observations, original failures, module/package hashes and exact restoration
records remain in the existing local packet
`artifacts/independent-gameplay-infrastructure-20261227/`: `r8-physical/status.json`,
`r8-physical/standby-case/identity.json` and
`r8-consumer-continuation/mute-final-result.json`, with their referenced records.
The physical helper's package identity is historical and does not qualify a
later installed WYU composition.

Restart installed acceptance only in a coordinated exclusive window with the
exact client, engine archive, installer and content receipts bound together.
Use the existing collection modes above to observe actual material footsteps,
positioned machinery, cave transitions, mute/reopen and game operation under
relevant load. Retain the original callback and queue budgets and distinguish
Core-tick timing from full-frame timing. Both issues remain open until all
applicable acceptance and approval gates are satisfied.
