# GPU-driven planetary terrain qualification

Status on 5 December 2026: CPU reference corrections and deterministic qualification preparation; installed acceptance remains BLOCKED. No new GPU renderer or performance result is implied.

Groundwork owns reusable GPU Scene, visibility, indirect submission, meshlet and LOD mechanisms. WYU owns planet data, edit revisions, flight fixtures and installed qualification. See Groundwork #210, #212, #226, #227, #218 and #214. Use exact immutable engine packages and the existing reference measurement policy and R09 limits.

## Stages

1. #114 / PR #117: qualify fixed-resolution 96-patch CPU reference against original two-mesh and grouped-only modes. Preserve canonical sampling and landing controls.
2. #121: compare compute culling and indexed indirect submission against that reference; optionally evaluate meshlets independently. Use the fastest qualified path and preserve CPU/indexed fallback.
3. #115: qualify adaptive cube-sphere LOD against the fastest fixed-resolution predecessor. Preserve parent coverage until children are resident, seam continuity, edit revisions and volumetric collision authority.

## Route and gates

Use identical preset, seed, camera, quality, resolution, hardware, driver and installer provenance. Cover surface, ascent, horizon, orbit, descent and landing, extreme relief, destructive edits, stale or invalid occluder proof, rebase, rapid turns and saturated uploads. Fail open for uncertain visibility. No false rejection, visual regression or additional movement holds.

Fixed orbit acceptance: >=20% fewer submitted triangles in declared views, CPU and GPU p95 no regression (median of the five pair ratios) and p99 <= +2% in every pair, separately per phase. Existing R09 and feature limits remain binding. Use applicable five paired 2,000-frame runs and distinguish Present from physical display endpoints. Report draws, primitives, visibility/submission/compute/barrier costs, CPU/GPU p95/p99, uploads, resident/retired memory and package hashes. Stress 96/1536/24576 groups, and optionally 100k/1M instances for WP16 only within approved budgets; record break-even and go/no-go, not mandatory product capacity.

Adaptive target remains proposed: <=2 px settled geometric error at 1080p and >=10% improvement in GPU p95 or uploads, subject to existing gates. Verify revision-consistent distant edits, cube-face and tile-level seams, hysteresis, parent coverage, landing and collision. No-go retains the qualified predecessor.

PR #117 is merged. Its historical preview evidence remains attached to its original package; it does not qualify subsequent pins. Keep compute, meshlets and adaptive LOD separate from the fixed-resolution reference.

## Qualified rendering path selection

Owner-approved Option B: Groundwork selects a path based on supported capabilities and qualified workload profiles; WYU supplies scene data and quality settings. Use measured break-even thresholds, bounded hysteresis and safe authorized frame boundaries; never switch on instantaneous frame timings or block protected work. Retain the qualified CPU/indexed fallback for unsupported or unqualified workloads. Diagnostic overrides do not authorize production use. Record path and selection reason, and verify threshold crossings, capability denial, rebase, pressure and recovery without additional movement holds. Mesh shaders remain separately qualified. See [Groundwork ADR-0012](https://github.com/DaveBeusing/Groundwork/blob/master/docs/adr/ADR-0012-gpu-driven-planetary-terrain.md) and Groundwork PR #230.

## Historical opt-in package integration · 3 December 2026

The dated preview consumed all ten modules from immutable Groundwork
`0.1.0-dev.47207145122.1`, source `251b6173084ce2155b9daa782904749657930fc2`.
The [package handover](../scripts/README.md) records the approved producer and hashes.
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

## Current reference preparation · 5 December 2026

Both repositories retain `master` as default and PR target. The preparation bases
are Groundwork `915cdde64c62f0c9349320851f7fece8c27ee853` and WYU
`b830ce4bec2c8e9a09bacdbccc9ddeabdb59255c`. Existing #117/#220/#274 grouping,
closure, index packing and visibility caches are reused, not reimplemented.
The current client, gameplay, tests, installer and OrbitGroupProbe locks consume
all eleven modules from exact immutable `0.1.0-dev.47511523128.1`, engine
`915cdde`; its producer is push run 47511523128 attempt 1, with fourteen
archive assets and manifest SHA-256
`910C42ACBC2F27E2B7D82A91D4BA3948990412013609090ED57A625E0ADB466C`.
Pins, source mapping, license/signature verification and locks remain unchanged.

### Explicit A/B/C semantics

| Path | Meaning | Current availability |
| --- | --- | --- |
| A | Existing two-mesh renderer and existing coarse-frustum behavior | Default, unchanged |
| B | Fixed 96 terrain groups plus marker, with no CPU group frustum/horizon rejection | Explicit `WYU_ORBIT_MESHES=grouped-unculled`, verified package `0.1.0-dev.47511523128.1` |
| C | Same fixed groups with conservative frustum plus horizon admitted by trusted current-world proof | Requested `horizon` fails open without authority; actual-world proof producer is absent |

Legacy `WYU_ORBIT_MESHES=grouped` still means **frustum-only**, not B. The old
factory horizon boolean never disabled frustum checks. This consumer does not
use reflection or a project reference to reach the engine API. No new package
coordinate, installer or current A/B/C equivalence is fabricated.

`ProceduralGlobe.Build` now defaults to unavailable occluder authority. Every
actual flight caller therefore retains grouped/frustum coverage when horizon is
requested, with bounded `NoAuthoritativeProof` reason metadata. A nominal radius
or immutable mesh closure cannot authorize destructive-world occlusion. The
separate pure admission policy checks world/planet, revision, view epoch,
complete bounds/coverage, opacity, destructive changes and openings. Positive
admission exists only in explicitly synthetic immutable offline probe fixtures;
it is not installed-world evidence or a production proof producer.

The package-backed offline probe preserves all 49,154 indexed triangles and
checks reference/extreme-relief geometry in both material paths. It now compares
indexed-corner PBR attributes/texel float bits, mapping/material values and packed
normals exactly, in addition to geometry/color parity. Fourteen admission cases
cover missing/stale identities/revisions/epochs, bounds/coverage, opacity and
destructive/opened terrain. Client/probe Release builds pass on SDK 10.0.403 with
zero warnings/errors. These tests run without native devices or timing claims.

### Reproducible preparation and remaining implementation

The [prepared fixture matrix](qualification/fixed-orbit-reference/README.md)
separates fourteen requested route/adversarial controls and A–B/A–C comparisons,
with two seeds, five alternating pairs and 2,000 measured frames per arm. Unknown
metrics retain null plus an unavailability reason; Present and physical-display
endpoints are distinct. These are deterministic requested descriptors, not
implemented camera injection/capture adapters. The nominal horizon descriptor
must request a limb orientation; the later collector still has to resolve and
freeze authoritative relief-aware world poses and actual rendering flags.

Existing held-flight sampling is bounded to 400–1000 frames in three views and
cannot satisfy this protocol. Actual group/triangle/draw/visibility/submission
collectors, full phase-frame GPU timing, physical display linkage and visual
comparison still require implementation and exact-candidate validation. The
preparation tools cannot execute native work or turn edited JSON prerequisites
into qualification. No existing R09 measurement/controller script is modified.

**R09 remains CHANGES REQUIRED.** The complete comparison integrated by #138 at
`a721183` preserves 134.6177 ms and 72.4709 ms observations against its unchanged
50 ms limit. The parallel latency-correction work owns that blocker. No complete
installed Orbit campaign is authorized before it passes on the exact candidate.
Historical one-time +1% Horizon p95 permission and grouped-only +3.584% p99
remain attached to their old payloads; neither relaxes current requirements.

After the dependency passes, freeze the corrected engine master archive,
consumer/lock/installer/payload identities, safe world/camera/material bindings,
hardware/driver/settings, current-world proof, capture identities and endpoints.
Run five paired 2,000-frame comparisons, retaining failures/exclusions and separate
phase/seed/pair/variant denominators. C versus A needs at least 20% fewer submitted
triangles in declared Orbit views; uncullable B is a grouping-cost control, not a
triangle-reduction claim. Require no CPU/GPU p95 regression (median of the five
pair ratios), p99 at most +2% in every pair, each per phase, zero false rejection, visual regression or new normal-route holds,
and unchanged protected-work/landform/landing limits. Stretch goals remain
nonbinding and separate. Native hardware tests require a coordinated exclusive
window; none was used for this preparation.

**GO:** portable correction, deterministic fixture/protocol and offline analysis
preparation. **NO-GO:** Groundwork #226 / WYU #121 runtime implementation and
installed acceptance. The fixed reference is not qualified;
actual C's opacity authority is missing, R09 is not accepted, and capture adapters
are incomplete. #214 retains its own independent WP16 gates. No GPU Scene,
compute, ExecuteIndirect, meshlets, adaptive LOD, default activation, physics or
gameplay change is introduced. Package integration requires independent review and required CI; installed production/default activation remains unapproved.

### Exact package integration and B usage

Groundwork #287 and WYU #140 are merged. This integration consumes the new master archive described in [package handover](../scripts/README.md); both portable and win-x64 installer locks are regenerated from original verified package bytes. Use WYU_ORBIT_MESHES=grouped-unculled before starting the existing client for reference B. Leave the variable unset for A; grouped remains legacy frustum-only, and horizon still fails open without authoritative opacity proof. No default changes.

The production probe checks twelve reference/extreme-relief, textured/untextured and grouped/grouped-unculled/horizon combinations, actual flags, selection validation and exact geometry/PBR parity. B disables both visibility predicates even if a synthetic positive proof is supplied. This is portable correctness evidence, not native visual/performance qualification.

The protected legacy VolumeExplorationFlight R09 receipt maps non-horizon modes to grouped and cannot certify B identity. Use the actual geometry/probe policy metadata for portable checks; a separately reviewed capture adapter must record actual flags before any installed B measurement can receive qualification credit. No R09 collector or lifecycle implementation is changed. Full installed qualification remains prohibited until R09 passes. No proof producer, GPU path or production activation is added.

Later manual use on a coordinated desktop (not executed for this integration):

```powershell
$env:WYU_ORBIT_MESHES = 'grouped-unculled'
dotnet run --project src/WorldsYetUnseen.Client -c Release -- --flight C:/Temp/wyu-reference-b-slot
Remove-Item Env:WYU_ORBIT_MESHES
```

## Lean development and qualification

Apply [RBLD](../AGENTS.md) and the [reference measurement policy](reference-measurement-policy.md). Use one coordinated producer/consumer validation scope, targeted portable or authorized experimental checks for ordinary integration and the complete installed/reference campaign at the applicable qualification decision. Reuse compatible scoped results and the standalone installer-lifecycle evidence for unchanged installer/lifecycle behavior; retain exact new payload integrity checks. Existing runtime admission, R09 failure, evidence binding, coverage, performance, memory, physical display and default activation requirements remain unchanged.
