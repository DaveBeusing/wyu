# WP11-W04 procedural flight

Open a writable planet world and press **F6** from a verified ground pose.
The flight controller checks a landing footprint about five metres ahead.
For the curated route, use seed 42 and the initial heading. Takeoff may be
blocked by unsafe slope, missing coverage or an obstructed corridor. The
flight is automatic. **Esc** exits during flight and the last confirmed save
remains available. After touchdown, **F5** saves the landed state and
**Continue** revalidates the local contact against rebuilt collision.

The craft starts and lands at the same approved site. The controller
integrates bounded thrust at 60 Hz for ascent, injection, braking and
descent. The unpowered leg uses inverse-square gravity and velocity Verlet
integration at the generated planet's radius. The route completes at least
one unpowered revolution at roughly 160 m reference altitude before
returning to the departure azimuth. The desktop demo accelerates simulation
time. Flight does not move the ground avatar while it runs.

Takeoff loads the wider terrain window of the landing pad. The client builds
it privately while the walking view keeps presenting, and the load then takes
over the finished bricks and meshes. The build uses the speculative share of
the streaming budget. Without admission or with a changed base, the load
builds everything itself as before. With `WYU_WP13_MEASURE=on`, the log
separates `takeoff-prebuild` from `takeoff-hold`, the time without a walking
view. `WYU_TAKEOFF_PREBUILD=off` selects the full load for comparison.

The near renderer uses the committed volumetric generation and its local
origin. At the flight clearance boundary, the renderer retires the near
resources and a separate graphics owner presents a coarse globe sampled
from the same recipe. The far marker uses the measured pad position. On
return, the near renderer binds a newer epoch and rebuilds the same terrain
revision and edit overlay before admitting the descent. The capsule sweep
sets contact position and rejects unsafe speed, slope or missing coverage.

Every camera frame near the ground adds an event to the terrain journal of
256 records, and a full journal stops the terrain. The flight therefore reads
these events before each near frame, so it can stay near the ground for any
time. `--walking-preview-proof` checks this without a renderer.

The current recipe and flight envelope are deliberately bounded. The far
globe is a visual approximation of the baseline surface. Landing support,
including edits, is taken from the committed volume. Flight refuses edited
vertices outside the clearance envelope. Postflight saves keep the landed
record while the player remains near it and its terrain revision still
matches. Ordinary WP11 saves continue to load.

## Windows verification

Build in Release with the [verified package workflow](build-bootstrap.md).
From an interactive Windows desktop with Graphics Tools and NVIDIA, run
`./scripts/Test-ProceduralFlight.ps1`. The script launches fresh WARP and NVIDIA
processes, edits a pad, compares semantic flight traces, saves at touchdown
and restarts with local coverage that omits the upper flight corridor.
It also aborts a WARP mission after the first far frame and
checks the preflight save in a fresh process.

The flight tests verify successful near/far/near presentation and renderer
retirement. The pinned
[Groundwork Windows CI run](https://github.com/DaveBeusing/Groundwork/actions/runs/43032545158)
provides the provider's WARP color and depth readback evidence, including the
volumetric transition and rebase. The WYU route checks Present and recovery
on the actual generated planet.

## Focused WARP readback

The diagnostic starts seed 42 with a fresh fixture, crosses both renderer
handoffs, and ends at the edited final approach. It reads RGBA8 and D32 from
the same retired WARP Present at each boundary, on orbit, and from the actual
approach eye aimed at the measured pad. The return probe captures the first
published Near content frame after the loading mask. The samples compare
projected globe geometry and colors, and check the edited pad against its
published mesh palette and collision hit. Each renderer uses its own
projection for depth verification.

Use `scripts/Build-Wp11WarpReadbackProvider.ps1` to build the diagnostic provider
from Groundwork `49497e4`. Supply the Groundwork Git directory, verified
release package directory, pinned DXC and TerraFX archives, and a fresh
output directory. The build verifies stock shader provenance. Use a WYU clone
that contains the reviewed diagnostic commit `769a202` and its parent `24c6c14`.
Run `scripts/Test-Wp11WarpPresentReadback.ps1` on an interactive Windows desktop
with Graphics Tools. Pass the provider output as `-ProviderBuild` and a local
NuGet cache containing the verified archives as `-PackageCache`.

The runner builds in a fresh directory from the pinned diagnostic commit.
It preserves the original package cache and records the source archive and
SHA-256 hashes for the diagnostic sources and stock and loaded providers.
The output contains the raw GPU attachments, per-Present JSON, assembly
provenance, and a checksummed `evidence.json` after all six probes and native
shutdown pass.

Pass `-LandingMarkerOnly` to take one additional probe on the first Far
renderer and exit after it retires. The view keeps the ascent eye and aims
inside a marker triangle. Its GPU color and depth are checked against the
marker mesh, with the globe terrain behind it as a control on the same ray.

## Fixed-group Orbit preview acceptance

Grouped and Horizon modes split the fixed-resolution globe into 96 terrain
groups and an independent landing marker. Horizon culling reduced submitted triangles by 37.5% to 41.7% across
the fixed comparison views. The production geometry fixtures exercise both
material paths, conservative visibility at extreme relief and near clipping,
camera cuts, translated origins and rebase, and fail-open cases.

Six paired runs compared baseline, grouped and Horizon on the RTX PRO 5000
Blackwell Laptop GPU at 1920 × 1080 with seed 42. Each run held the same ascent,
return and landing views for 440 exact Present acknowledgments per view. After
stabilization and journal-boundary exclusions, each arm contributed 2,544
samples at each far view and 2,526 near landing. The measured installer used
WYU commit `101e864ab03c2176bd3a7d90b60e3e5e8d23b980` and Groundwork commit
`314054031f4be058b4ca0cfd2db46268a4331eee`.
[Verified producer package](https://github.com/DaveBeusing/Groundwork/actions/runs/46527957927)

| Held view | Horizon CPU p95 / p99 | Horizon GPU p95 / p99 |
| --- | ---: | ---: |
| Far ascent | −0.246% / −0.892% | −0.019% / +0.549% |
| Far return | −0.596% / −0.581% | −1.002% / −1.531% |
| Near landing | +0.028% / −0.906% | +0.875% / −1.268% |

Values are percentage changes in PresentMon frame time against baseline. On
2026-12-01, the owner approved a one-time allowance of up to +1% CPU and GPU
p95 for Horizon at these measured fixed views. The existing +2% p99 limit
applied. The separate grouped control reached +3.584% near-landing CPU p99 and
falls outside the approval. The two-mesh baseline stays the default.
Horizon remains an opt-in preview. The earlier polling-based return run
recorded 18.5889 ms Horizon CPU p95 against 18.3660 ms baseline and remains
in the retained evidence. [WYU #114](https://github.com/DaveBeusing/wyu/issues/114)

Five WARP and three RTX visual parity fixtures passed on Groundwork
`3140540`. The owner separately approved the physical display gate on
2026-12-01. The automated trace identified display intervals at 35 of 42
handoffs. The Windows UI tool could not bind the interactive hardware window,
so this report claims only the fixture coverage and the owner's manual
approval. The stationary results apply to the three fixed views. Dynamic flight
frame-time and general visual parity require separate evidence.

## GPU-driven Orbit follow-up

See the [GPU-driven Orbit qualification plan](gpu-driven-orbit-qualification.md) for the fixed-group reference, compute/indirect and optional meshlet comparisons, and adaptive LOD. Existing flight and collision authority and the verification evidence above remain unchanged. Track integration in #114, #121 and #115.

## Engine sound

`ProceduralFlight.Thrust` and `Throttle` give the thrust of the last accepted step. They are read only and do not change the flight.
`CraftExhaust` (`wyu.craft-exhaust.v1`) turns them into sound, and later into flames.

- The air pressure falls from 1 at the sea to 0 in orbit. It follows the squeezed heights of the clouds, where 148 m on Far
  Horizon stand for 11.5 km.
- The crew hears a rumble through the hull at any height and a roar from outside that needs air. Hovering takes about a third
  of the thrust. In orbit and on the ground the engine is silent.
- The cabin keeps out air, rain and wind. They return with the first step after the landing.
- The sound needs the audio preview (`--preview-spatial-audio`).

## Entry glow

The flight loses its orbital speed above the air and then sinks with about 12 m/s on Far Horizon. A glow from speed and air density
would never show. `CraftEntry` (`wyu.craft-entry.v1`) therefore follows the energy that the engines take from the orbit: none in the
climb, in orbit and in the descent, the most in the middle of braking. It reads the accepted steps and changes neither flight nor saves.

Seven streams of hot gas start on an arc below the bow and join to one layer below the cabin. The upper third of the picture stays
free, and the layer hides less than half of the ground below it. The engine draws them as plumes (`RenderScene.Plumes`), which need the scene color output. Their time follows the flight, so they
stand still in a pause. `--night-sky-contract-proof` checks the glow over whole flights on both sizes of planets.
