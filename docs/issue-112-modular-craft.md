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

**BLOCKED:** installed native smoke and five measured 10,000-tick repetitions
await an exclusive host window after a parallel profiler session is confirmed
stopped. Neither has been executed on the installed payload. No CPU quantiles,
measured allocation totals or performance acceptance are claimed. The prepared
smoke requires all 230 unpaused steps to succeed; the full replay command above
produces the measurement JSON and hashed raw samples. PR #139 remains draft and
issue #112 remains open until these checks cover the delivered state. No
production activation or new binding performance budget is implied.
