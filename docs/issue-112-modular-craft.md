# Manual modular craft prototype — WYU #112

This opt-in pilot exercises one connected rigid craft through Groundwork's
bounded solver at 60 Hz. Groundwork owns aggregate physics, terrain collision
and canonical coordinates; WYU owns the prescribed components, actuator input,
charge and presentation. It adds no Flight Computer, stabilization, vehicle
editor, damage/detachment, production fuel system or resource network.
Static construction keeps its existing no-collapse behavior.

## Run and control

After a verified Release build or from the installed payload, run:

```powershell
WorldsYetUnseen.Client.exe --modular-test-craft [save-directory [warp|hardware]]
```

The default pilot root is `%LOCALAPPDATA%/WorldsYetUnseen/ModularCraftPilot`.
Interactive slots live in `<save-directory>/v2`, with settings in the sibling
`<save-directory>/settings`. Use a separate directory for experiments. The
**Modular craft worlds** selector offers **New Test World / Far Horizon** and
Continue. Cave profiles are unsupported in this pilot; selecting one reports
the limitation and preserves its slot. The player stays parked while the craft
is controlled. The initial footprint is centered on the verified support under
the player; mouse look remains available. Continue through this opt-in route
to resume craft control. Fast key taps and held controls both request actuation.

The verified consumer's `-ModularCraftInstaller` option builds a separate
**WYU Modular Craft Prototype (Unqualified)** installation identity. It requires
the installer compiler and output-directory arguments from the
[verified consumer workflow](build-bootstrap.md). It does not activate the
prototype in the ordinary alpha or Twilight shortcuts.

| Input | Action in the pilot |
| --- | --- |
| W / S | Local forward / backward thrust |
| A / D | Local left / right thrust |
| Space / Ctrl | Local up / down thrust |
| Q / E | Yaw left / right |
| Up / Down arrows | Pitch up / down |
| Left / Right arrows | Roll left / right |
| P | Pause / resume craft stepping |
| F5 / F10 | Save / save and leave |
| Esc | Session menu |

Local +X is forward, +Y right and +Z up. Rotation changes the thrust directions.
Releasing input stops propulsion and charge consumption; momentum and gravity
continue. There is no automatic braking or rotation cancellation. Opposing
actuators still consume their individual charge even when their net force or
torque cancels. Insufficient charge disables propulsion while coasting and
gravity remain active. The overlay reports charge, accepted body tick and
paused or held state.

## Prescribed fixture and limits

Six connected 25 cm cubes form one aggregate: four 10 kg structure cells,
one 20 kg power cell and one 20 kg propulsion cell, totaling 80 kg. Cell origins
are `(0,0,0)`, `(1,0,0)`, `(0,1,0)`, `(1,1,0)`, `(0,0,1)`, `(1,0,1)` in grid units.
These engineering fixtures are independent of inventory ore and research.
Their fixed topology is not modified through static construction controls.

The fixture starts with 1,000,000 mJ. Each active translation command costs
100 mJ per accepted tick; each rotation command costs 200 mJ. Forward, backward,
strafe and down thrust are 16 N; up thrust is 800 N. Translation acts through
the mass center. Each rotation command applies an opposing pair of 0.25 N
jets at 0.25 m offsets, producing real torque with zero net force. These are
prototype fixture parameters, not approved gameplay balance or performance
budgets.

The client uses one dedicated serialized solver owner with a 16 MiB retained
pool ceiling. This checks retained capacity, not transient peak allocation.
Groundwork's bounded domain remains authoritative, including its body, collider,
terrain-query, contact and motion limits. Missing or stale collision coverage,
unsupported input, failed solves and rejected publication hold the last accepted
body and charge together. The complete result and propulsion debit publish in
one Core root; pause and rejected steps do not advance the body tick.
Terrain edits require current authoritative collision before stepping resumes.

## Persistence and validation

[Checkpoint handling](wp11-volume-save.md#modular-craft-state) stores canonical
pose, momenta, accepted body tick, identity/revision and integer charge. The
versioned record identifies this fixed fixture; it does not serialize solver
caches. Saves without a craft retain their existing encoding.

Targeted gameplay checks and the executable proof are available after building:

```powershell
dotnet run --project tests/WorldsYetUnseen.Gameplay.Tests -c Release -- --craft-only
dotnet ./artifacts/bin/WorldsYetUnseen.Client/release/WorldsYetUnseen.Client.dll --modular-craft-proof --verify-only --output ./artifacts/craft-proof/report.json
```

The proof compares two 10,000-input-tick traces on the same build and architecture,
covering thrust, torque, coasting, pause, coverage loss, terrain edits, Core
publication rejection, presentation rebases and full-checkpoint recreation.
Its finite slab uses 1 m/s² proof gravity; the native pilot uses radial planetary
gravity. Omit `--verify-only` for five measured repetitions with raw samples,
CPU quantiles, separate caller/solver allocations and scoped process peaks.
These diagnostic measurements establish no new binding latency or memory budget.

The native `--modular-test-craft-smoke <directory> warp|hardware` route requires
an isolated directory marked with `wyu-volume-smoke.fixture`. It checks 230
accepted active steps and ten paused steps in a 240-attempt script. This
scripted check does not replace manual controls, save/Continue or visual review.

## Recorded verification and remaining evidence

The exact engine package is `0.1.0-dev.47330351087.1`, produced from Groundwork
master `dabddbbe35cb520e17c6e99902ad2dabd5c99331` after the angular-admission fix
in [PR #286](https://github.com/DaveBeusing/Groundwork/pull/286).
[Master CI 47330351087](https://github.com/DaveBeusing/Groundwork/actions/runs/47330351087)
passed. The [verified immutable archive](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.47330351087.1-immutable-complete)
has build-manifest SHA-256
`6A23814DBC5150C7395AC17EADFCA01603FE45D4F0AE184B5966C601A68A5326`.

On functional WYU commit `6c0599a25cb7f3383fce5d39354bbaf15d6c477c`, both
10,000-input-tick traces produced SHA-256
`0E0FE77831B03F6EA9F134F9EA5DBBB9383C8591D2EDFD128F6E4D0205CFD7A9`.
Each accepted 9,850 steps, paused 100, held 40 and rejected ten actual Core root
publications. The uninterrupted trace exercised 98 real terrain-view rebases;
the second restored a full `VolumeCheckpoint` containing `WYUGAME2` into a fresh
host at input tick 5,000. Both ended with 751,400 mJ and an accepted debit of
248,600 mJ. The observed maxima were four contacts, 2,032 scanned triangles,
one terrain sweep and 1,966,080 retained pool bytes, below the configured
16 MiB retention ceiling. These are scenario observations, not peak guarantees.

Local interactive checks observed a W tap debit 100 mJ, a Q tap debit 200 mJ,
free coasting and pause/resume. Save/Continue restored body tick 3,284 and
subsequently advanced to 3,308. F10 saved body tick 4,653 with 999,700 mJ.
These checks cover the source-build route; they do not establish installed
payload qualification. Packaging commit `f40e50ba76cfaa7374b0075b946768efd6092629`
adds the isolated installer route.

[Recorded evidence](qualification/modular-craft/checks.json) includes the
[replay report](qualification/modular-craft/replay.json),
[manual-control screenshot](qualification/modular-craft/manual-debit.png),
[manual save receipt](qualification/modular-craft/manual-save.json) and
[installer manifest](qualification/modular-craft/installer-manifest.json).
Independent code and separate security reviews passed source `f40e50b`;
UI/UX review used source, the screenshot and recorded coordinator interactions,
without claiming direct reviewer interaction or other viewport/DPI coverage.
[WYU CI 47333999067](https://github.com/DaveBeusing/wyu/actions/runs/47333999067)
passed the tested merge `bddfe2b` of that source against `6064e839`, including
both matching replay hashes. All 24 gameplay tests and 43 provenance cases pass.

The isolated installer was built with reviewed Inno Setup 6.7.3 and installed
as a separate current-user prototype. All 214 installed payload files match
its manifest. Installer SHA-256:
`912465D88CF9FD046DA1DF0FEFF6EBE62B4701B0A48AB094A912A57B615FDFD8`.
The ordinary Alpha installation was not replaced. A preliminary build exhausted
D: during compression; the successful final build and installation use C:.

## Installed completion qualification

The exclusive CPU/GPU/desktop window was coordinated with the R09 and WP16
campaigns after profiler session 219 was confirmed stopped. The installed
`f40e50b` executable used the same exact verified engine package. The window
was returned immediately after the captured measurement process ended at
12:55:24.597 UTC on 2026-12-04; subsequent work only inspected files and updated
Git/remote CI.

**PASSED:** installed WARP smoke accepted all 230 unpaused steps in 240
attempts, finished `Ready` at body tick 230 with 988,000 mJ, and performed native
close and Core/resource cleanup. Debug layer and DRED were enabled; warnings,
errors, corruption and live child objects were zero, with no retained session
queue. This is native functional validation, not hardware GPU performance.
See the [native log](qualification/modular-craft/installed-native.log) and
[qualification receipt](qualification/modular-craft/installed-qualification.json).

The installed x64/.NET 10.0.14 process on an Intel Core Ultra 9 285HX completed
two matching 10,000-tick verification traces, then five measured repetitions of
10,000 attempts after 256 warm-up ticks per repetition. Exit code 0 was captured
explicitly. [Performance JSON](qualification/modular-craft/performance.json) and
[50,000 raw samples](qualification/modular-craft/craft-samples.csv.gz) retain all
tails; their SHA-256 values are in the [index](qualification/modular-craft/sha256.json).
The raw-sample hash is
`F671E88FD476A1C6E3D8DA3A6AAAE6808C9930682B0E2DAF694F4B20EADACC54`.

| Observation | Result | Scope |
| --- | ---: | --- |
| p50 / p95 / p99 | 0.1103 / 0.2019 / 0.3009 ms | Elapsed complete host-attempt latency |
| Maximum | 53.1557 ms | Repetition 3, input tick 5000: full checkpoint recreation |
| Caller allocations | 134,445,744–134,453,720 bytes per 10,000 attempts | Caller GC counter; includes Core/terrain/checkpoint work |
| Solver-worker allocations | 474,848–483,048 bytes per 10,000 attempts | Read/solve/copy GC counter only |
| Observed retained solver pool | 1,966,080 bytes (1.875 MiB) in each repetition | Below configured 16 MiB retention ceiling |
| Sampled process peak working set / paged memory | 285,114,368 / 254,578,688 bytes | Whole proof campaign before final JSON serialization |

Timings include scheduling/wait, pauses, holds, edits and checkpoint IO; they are
not summed CPU execution time or 50,000 accepted solves. Measured-loop outcome
counts are not exported. The two verification traces independently assert
movement/debit atomicity, holds, pause, rebase and save continuation. Presentation
rebases occur in verification, not the five timed loops. Worker allocation counts
exclude worker startup/disposal and completion; neither thread counter represents
total process allocation. Equal observed pool maxima do not prove a per-call
memory plateau or hard transient quota. Process peaks include runtime/JIT,
terrain, verification, measurement arrays and raw output, not incremental physics
memory. The maximum exceeds the nominal 16.667 ms interval during synchronous
checkpoint recreation; uninterrupted real-time operation is not established.
These observations introduce no new binding time or memory budget.

The verified scene remains one body with six collider children versus solver
caps of 16/64, no constraints versus cap 16, and four observed verification
contacts versus cap 1024. Verification scanned at most 2,032 triangles and the
native final step scanned 38,822, versus scan cap 131,072; each reported one
terrain sweep. The adapter's 4096 admitted-terrain-triangle cap remains in force;
the report does not export its per-step admitted-triangle count.

Two launcher attempts are retained separately. A hidden native window passed
230 steps but could not satisfy the existing native-close check. A visible
repeat passed shutdown, but its first CPU invocation did not synchronously
capture the GUI executable's exit code. That report and its samples remain
[excluded](qualification/modular-craft/excluded-uncaptured-performance.json).
The accepted CPU run uses explicit process wait and captured exit code; selection
was based on process evidence, not faster timings. The hidden-close failure
[log](qualification/modular-craft/excluded-hidden-native.err) is also retained.

For PowerShell invocation of the installed GUI executable, use `Start-Process
-Wait -PassThru` and check `.ExitCode`; a bare `&` invocation may return before
the GUI process exits. Run native smoke visibly so its existing
`Process.MainWindowHandle` close check remains valid. The headless measurement
process can redirect stdout/stderr and run without a visible window.

Independent review recomputed sample order, count, hashes and quantiles,
verified all installed files, and checked reporting limits and excluded attempts.
Source code and installer implementation are unchanged from the approved
`f40e50b`; earlier code, security and scoped UI/UX conclusions remain applicable.
The supported prototype qualification is **PASSED**; production qualification,
GPU timing, broader viewport/DPI/accessibility coverage, and a Flight Computer
are outside this result. PR #139 remains unmerged; required CI must cover the
final documentation/evidence head before handoff.
