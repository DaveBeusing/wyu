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

PR #117 remains stacked until the reference dependency and immutable package provenance are reconciled. Do not mix compute, meshlets or adaptive LOD into the fixed-resolution reference PR.

## Qualified rendering path selection

Owner-approved Option B: Groundwork selects a path based on supported capabilities and qualified workload profiles; WYU supplies scene data and quality settings. Use measured break-even thresholds, bounded hysteresis and safe authorized frame boundaries; never switch on instantaneous frame timings or block protected work. Retain the qualified CPU/indexed fallback for unsupported or unqualified workloads. Diagnostic overrides do not authorize production use. Record path and selection reason, and verify threshold crossings, capability denial, rebase, pressure and recovery without additional movement holds. Mesh shaders remain separately qualified. See [Groundwork ADR-0012](https://github.com/DaveBeusing/Groundwork/blob/master/docs/adr/ADR-0012-gpu-driven-planetary-terrain.md) and Groundwork PR #230.
