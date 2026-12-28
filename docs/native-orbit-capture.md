# Native fixed-orbit capture

This opt-in diagnostic connects actual native draw decisions to a host proof/context
sidecar and independently replays rejected source triangles. It does not grant
world authority or reference qualification. Groundwork #301 supplies the native
API; the exact verified package and consumer pin are recorded in build-bootstrap.md.

## Use

Build the client and scripts/OrbitGroupProbe with the committed exact package pin
and SDK-generated locks. Do not substitute project references or a local engine
build for package-backed consumer evidence. Then run the bounded diagnostic:

```powershell
pwsh -File scripts/Capture-NativeOrbitSmoke.ps1 `
  -Assembly artifacts/bin/WorldsYetUnseen.Client/release/WorldsYetUnseen.Client.dll `
  -VerifierAssembly artifacts/bin/OrbitGroupProbe/release/OrbitGroupProbe.dll `
  -OutputDirectory D:/evidence/fresh-orbit-capture -Adapter hardware -Material vertex
```

Use a new absolute local evidence directory for each attempt. Coordinate the
exclusive native window first. The runner executes reduced-count baseline A,
uncullable B, repeated A and current-world C flights with the same seed and Sky
profile. `grouped` is only a frustum diagnostic and is not A or B. Repeat the
separate PBR smoke only when needed for material-path validation. This is not the
five-pair, 2,000-frame reference campaign and cannot satisfy its timing limits.

The collector can also be explicitly enabled through
`WYU_ORBIT_NATIVE_CAPTURE=1` and `WYU_ORBIT_NATIVE_CAPTURE_DIRECTORY=<fresh path>`.
It rejects composition with the original R09 collector. Without the flag it is
absent from frame submission. Its binding digest never authorizes visibility;
the existing current-world charged-lease admission still guards submission.

Replay retained files without starting a renderer:

```powershell
dotnet artifacts/bin/OrbitGroupProbe/release/OrbitGroupProbe.dll `
  --native-capture D:/evidence/fresh-orbit-capture/04-horizon-capture
```

Exit zero means diagnostic parsing/replay completed without a confirmed mismatch;
inspect explicit unknown, missing and Present counts. It never means qualification.
The default probe separately exercises synthetic oracle/verifier controls.

## Evidence and bounds

The host caches source geometry identities outside frame submission. Each accepted
frame binds its public submitted fields, sequence and exact serialized current-world
context to the native record. Geometry sidecars preserve ordered groups, indexed
positions and translations. Canonical oriented-triangle identity permits index
sharing/PBR expansion without permitting winding, group or triangle-order changes.
Raw geometry identities remain recorded; this is not material equivalence.

Native records are published after actual command execution submission and a
successful queue signal. They distinguish actual frustum/horizon/submitted masks,
fused sky, retained color, unknown paths and source-color lineage. Retained color
receives no invented fresh rejection decisions. Source-triangle frustum clipping
and conservative core-ray reasoning are independent of native culling predicates.
Boundary/unsupported cases stay unknown. Both collector and replay cap oracle
work at 500 million source triangles, retaining positive mismatches on exhaustion.

The native masks cover at most 128 groups, including the current 97-group reference.
The 1,536/24,576-group stress captures remain unsupported, not qualified.
Storage is bounded to 32,768 records, 64 contexts and 64 pages of at most 4 MiB;
geometry artifacts have a 4 MiB limit. Capture files are created after owner
settlement. Empty capture, ring/storage loss, missing accepted records and unknown
oracle results do not become zero-error qualification. Hashes establish internal
binding, not authenticity or the authority of edited JSON declarations.

Present linkage uses the actual render owner, frame sequence, render queue fence,
swap-chain lifetime, PID/thread and QPC brackets. The distinct Present fence is
not equated with the render fence. A successful native Present call is separate
from compositor completion or physical scanout. CPU/GPU full-phase and physical
display fields remain null until corresponding measured sources are connected.

## Optional raw GPU timing transport

For a new diagnostic capture, set `WYU_ORBIT_NATIVE_TIMING=1` alongside
`WYU_ORBIT_NATIVE_CAPTURE=1`, its fresh output directory, and the existing sky
measurement settings (`WYU_PACKAGE_G_MEASURE=off` or `on` and
`WYU_SKY_DIAGNOSTICS=1`). All existing preview, composition and package prerequisites
still apply. This option adds `timing-inventory.json` and hash-bound timing pages
after settlement. Without the option, no timing receipt buffers are allocated.
For the bounded source runner above, pass `-RawGpuTiming`; its existing arm and
child limits remain in force. Replay the timing sidecar separately with the command
below; the runner's ordinary capture result does not verify timing. The option is
unavailable for the frozen installed entry point.

The sidecar retains every available raw GPU callback independently of the short
sky sampling window. Numeric receipts contain observer owner, sequence, draw fence,
raw frame/sky ticks, timestamp frequency and receipt QPC. Successful Present
callbacks retain a separate numeric bridge. Replay requires exact native Present
and draw identities; observer owner numbers and presentation fences are never
substituted for native owner numbers or draw fences. Duplicate, unmatched, missing
or overflowed observations remain explicit and cannot establish complete coverage.

```powershell
dotnet artifacts/bin/OrbitGroupProbe/release/OrbitGroupProbe.dll `
  --native-timing D:/evidence/fresh-orbit-capture/04-horizon-capture
```

This command checks a separately versioned observation contract. Original v1
CPU/GPU/display fields stay null and historical files are unchanged. GPU scope is
the renderer command frame, excluding Present and optional readback. The existing
timer waits for prior queue work to retire, so this diagnostic serializes work;
its durations do not establish ordinary throughput. Source qualification remains
UNQUALIFIED, whole-host CPU and physical display remain UNAVAILABLE, and full-phase
qualification stays BLOCKED even if every native frame in a short capture joins.
The qualification plan's phase partitions and expected denominators remain separate.

## Acceptance still open

Qualification is always BLOCKED and Groundwork #226 / #214 remain NO-GO. Missing
or failed evidence includes historical R09 recovery, complete full-phase CPU/GPU
capture, destructive-edit/camera-cut/relief/rebase matrix, independent material and
resident-quality comparison, physical display and installed paired qualification.
The valid earlier installer lifecycle is reused; this tool does not repeat it.
Do not start a full installed Orbit acceptance campaign before R09 passes.

## Functional milestone · 8 December 2026

The [retained functional summary](qualification/native-orbit-capture-2026-12-08.json)
records eight completed native arms at client `74cdbc1` and exact engine package
47934618076.1. All 12,843 frames have successful unique native Present joins. The original C replay has
2,476 known and 735 unknown oracle frames; zero observed contradictions does not turn
its null total into zero. Native targets were 944x501, Debug Layer disabled and DRED
enabled. CPU/GPU full-phase and physical-display fields remain unavailable.

The initial controller failure and first valid 1,605-frame capture remain retained.
Independent code/security review inspected actual raw artifacts and executable
hashes. The later Bootstrap-only pin correction does not change runtime code.
CI, dependency and delivery evidence for that historical capture belongs to PR #151;
these reduced smokes establish a usable diagnostic adapter, not reference or
production acceptance.


## Oracle closure - 8 December 2026

The [separate closure report](qualification/native-orbit-oracle-closure-2026-12-08.json)
reuses only the existing 3,211 C records. The historical summary above remains
unchanged. All 735 unknown frames originated in the independent frustum clipper's
broad boundary tolerance: 851 group observations and 1,636 triangle checks, all at
the left or right clip plane. None originated in retained color, fused rendering,
missing matrix/proof authority, incomplete masks, partial damage, degeneracy or
work-budget exhaustion.

Two separately reported alternative invisibility certificates close this offline
proof gap. Strict current-world core authority, the actual native inner radius,
eye and conservative near-ray distance certify 817 groups across 703 formerly
unknown frames. Outward-rounded FP32 common-plane enclosures certify the remaining
34 groups across 32 frames. They bound the actual shader dot product under the
permitted fused/unfused worst serial ordering, one ULP per primitive and FTZ output
behavior. The existing relative tolerance of 8e-6 is unchanged. Every additional
proof pass is charged in full against the existing 500-million-triangle limit.
An original positive mismatch is preserved; a failed alternative proof cannot
create a mismatch or turn an unsupported result into Safe.

The FP32 proof is mechanically restricted to renderer informational version
`0.1.0+c037e10cc7813e9d309573dee4fb0dea8788df93`, zero group translation and the
verified nonfused vertex-shader path. The collector reads the actual renderer
assembly identity; replay checks the inventory declaration. A missing, different
or future revision cannot inherit this permission. Subnormal inputs, overflow and
unproved boundaries remain Unknown. The exact version label does not authenticate
edited capture JSON or replace the package/payload provenance guards.

The resulting C replay is **3,211 known, zero unknown and zero observed mismatches**.
No native frames were regenerated for this closure. Native rejection masks and all
3,211 successful unique Present joins are unchanged; alternative core and FP32
group counts are reported separately. This establishes a union of independent
invisibility certificates, not a claim that the native rejection used a different
predicate or that physical pixels were displayed.

All recorded C frames are Complete with available matrix and valid binding; none
uses retained color, partial damage or fused terrain. `TexturedDrawPath=false`
records the separate legacy pipeline-family argument and does not imply absence
of a custom PBR material PSO. `MaterialPipelineBound` is true in 1,605 of 1,606 PBR
C frames. That flag alone does not establish texture-map residency, non-flat
shading, VRS, fused or retained-path qualification.

Validation is recorded separately: the standalone exact-package Rendering-DLL
probe passes 62 arithmetic and 66 synthetic verifier controls with Recommended
analyzers and warnings as errors. The actual pinned-package client and probe also
build with zero warnings/errors; the production `--client` probe passes those
62/66 controls plus 584 actual lease/proof/admission/frame/mesh checks without
native execution. Exact source, receipt and log hashes are in the closure report.
Standalone compilation does not substitute for the actual consumer result.

Qualification remains **BLOCKED** and #226/#214 remain **NO-GO**. Historical R09
recovery, full-phase CPU/GPU p95/p99, physical display, installed 1920x1080 paired
acceptance, the complete edit/camera-cut/relief/rebase matrix and material/residency
acceptance remain open. Stress capture above 128 groups and non-flat PBR/VRS/fused/
retained qualification remain unsupported or unproven. Existing valid package and
installer lifecycle evidence is reused; no installer campaign was repeated.

## Mesh upload observations

`OrbitGroupProbe --read-mesh-upload-observation <path>` reads a dedicated new-family-only stream:
`WYU MESH OBSERVATION 1 {json}` or `PACKAGE G MEASURE {json}` with kind `mesh-upload-observation`.
It strictly rejects unrelated raw-log lines, including old Sky `resource` records. Existing RESOURCE/GPU
parsers and field counts are unchanged. Output is `DIAGNOSTIC_ONLY`: cumulative owner-lifetime counters,
not per-frame writes, copies, GPU completion, phase peaks or WDDM usage. R09 renderer epochs and Sky
measurement-observer IDs are separate domains; neither identifies a native GPU owner. The decoder
never merges owners or computes deltas. Unavailable reads have null values; overflow/custody/unknown
ledger flags make the record unusable. Producer integration requires the exact verified package handoff;
source preparation alone does not establish execution or qualification.

Sky emits `warmup-presented-boundary` before its first measured frame and the existing
`retired-resource-export` after the final retirement. The start requires a coherent snapshot
whose FrameSequence and PresentedSequence match the final warmup submission; this CPU-side
boundary does not claim GPU completion or physical display. It uses the same optional observer
domain/ID as the end row. No full resource snapshot is retained across the bounded pre-window wait.
Counts and original timing/quality gates are unchanged. A missing observer emits no row; it does
not establish a known zero. Only matching usable PID/domain/owner/phase records can describe an
interval; the decoder still makes no delta or qualification decision. Buffer Width/Create/Map
observations remain distinct from bytes written/copied and driver-backed phase-overlap peaks.
