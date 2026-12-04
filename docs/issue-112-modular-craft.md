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
Use a separate directory for experiments. The route opens the Free Test World
selector; create a world or Continue a supported pilot checkpoint. The player
stays parked while the craft is controlled. Mouse look remains available.
Continue through this opt-in route to resume craft control.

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

**Final qualification pending:** the final verified Groundwork master package
following the solver angular-admission correction in Groundwork PR #286, its
immutable archive, and final replay, installed-route and review evidence must
be recorded before this prototype is accepted. Earlier package or native
results are not automatically transferred to that final build.
