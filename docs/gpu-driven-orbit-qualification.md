# GPU-driven planetary terrain qualification

Status: Proposed integration plan; no new renderer or performance result is implied.

Groundwork owns reusable GPU Scene, visibility, indirect submission, meshlet and LOD mechanisms. WYU owns planet data, edit revisions, flight fixtures and installed qualification. See Groundwork #210, #212, #226, #227, #218 and #214. Use exact immutable engine packages and the existing reference measurement policy and R09 limits.

## Stages

1. #114 / PR #117: qualify fixed-resolution 96-patch CPU reference against original two-mesh and grouped-only modes. Preserve canonical sampling and landing controls.
2. #121: compare compute culling and indexed indirect submission against that reference; optionally evaluate meshlets independently. Use the fastest qualified path and preserve CPU/indexed fallback.
3. #115: qualify adaptive cube-sphere LOD against the fastest fixed-resolution predecessor. Preserve parent coverage until children are resident, seam continuity, edit revisions and volumetric collision authority.

## Route and gates

Use identical preset, seed, camera, quality, resolution, hardware, driver and installer provenance. Cover surface, ascent, horizon, orbit, descent and landing, extreme relief, destructive edits, stale or invalid occluder proof, rebase, rapid turns and saturated uploads. Fail open for uncertain visibility. No false rejection, visual regression or additional movement holds.

Fixed orbit acceptance: >=20% fewer submitted triangles in declared views, CPU and GPU p95 no regression and p99 <= +2% separately per phase. Existing R09 and feature limits remain binding. Use applicable five paired 2,000-frame runs and distinguish Present from physical display endpoints. Report draws, primitives, visibility/submission/compute/barrier costs, CPU/GPU p95/p99, uploads, resident/retired memory and package hashes. Stress 96/1536/24576 groups, and optionally 100k/1M instances for WP16 only within approved budgets; record break-even and go/no-go, not mandatory product capacity.

Adaptive target remains proposed: <=2 px settled geometric error at 1080p and >=10% improvement in GPU p95 or uploads, subject to existing gates. Verify revision-consistent distant edits, cube-face and tile-level seams, hysteresis, parent coverage, landing and collision. No-go retains the qualified predecessor.

PR #117 is merged. Its historical preview evidence remains attached to its original package; it does not qualify subsequent pins. Keep compute, meshlets and adaptive LOD separate from the fixed-resolution reference.

## Qualified rendering path selection

Owner-approved Option B: Groundwork selects a path based on supported capabilities and qualified workload profiles; WYU supplies scene data and quality settings. Use measured break-even thresholds, bounded hysteresis and safe authorized frame boundaries; never switch on instantaneous frame timings or block protected work. Retain the qualified CPU/indexed fallback for unsupported or unqualified workloads. Diagnostic overrides do not authorize production use. Record path and selection reason, and verify threshold crossings, capability denial, rebase, pressure and recovery without additional movement holds. Mesh shaders remain separately qualified. See [Groundwork ADR-0012](https://github.com/DaveBeusing/Groundwork/blob/master/docs/adr/ADR-0012-gpu-driven-planetary-terrain.md) and Groundwork PR #230.

## Opt-in package integration · 3 December 2026

The preview consumes all ten modules from immutable Groundwork
`0.1.0-dev.47207145122.1`, source `251b6173084ce2155b9daa782904749657930fc2`.
The [package handover](../eng/README.md) records the approved producer and hashes.
Client, gameplay, tests, Windows-x64 installer locks and the OrbitGroupProbe lock
are regenerated from the verified external feed; package hashes are not edited
by hand. The consumer checks the exact successful workflow-dispatch producer,
immutable tag and 13 assets, manifest/record/license digests and each package.
The archive record must explicitly retain opt-in, unqualified activation.
No expiring artifact ZIP is needed for this durable individual-asset archive.

Groundwork #274 adds geometric closure admission before horizon rejection.
Unproven, open, duplicated or reversed shells retain grouped coverage without
horizon rejection. The package-backed production probe checks actual reference
and extreme-relief geometry in both material paths; geometric admission remains
independent of the caller's opacity/current-revision obligation.

The existing two-mesh baseline remains the default. Select grouping only with
`WYU_ORBIT_MESHES=grouped`, or conservative horizon with
`WYU_ORBIT_MESHES=horizon`. Twilight remains process opt-in through
`--twilight-atlas-preview` / `--twilight-preview`. This pin is an unqualified
preview, not default or production activation. Installed route/visual, startup
cost/pressure, CPU/GPU phase timings, display, memory and R09 qualification on the
exact new payload remain open. Preview integration does not qualify Groundwork
#226 / WYU #121 runtime implementation.

## Completed installer lifecycle

The [published e996052 installer lifecycle](dawn-twilight/installer-lifecycle-e996052/README.md)
is **PASSED** as a standalone, exact-binary qualification: install, repair,
uninstall and verified restoration of the previous installation/data. It does
not close the rendering gates above. A full lifecycle repetition is reserved
for relevant installer/payload/lifecycle changes or qualification of the registry
correction path recorded there. Further development targets the Direct
handoff/retention blocker without relaxing existing resource or fence guards.
