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
47934618076.1. All 12,843 frames have successful unique native Present joins. C has
2,476 known and 735 unknown oracle frames; zero observed contradictions does not turn
its null total into zero. Native targets were 944x501, Debug Layer disabled and DRED
enabled. CPU/GPU full-phase and physical-display fields remain unavailable.

The initial controller failure and first valid 1,605-frame capture remain retained.
Independent code/security review inspected actual raw artifacts and executable
hashes. The later Bootstrap-only pin correction does not change runtime code.
Current required CI, dependency and delivery status belong to PR #151; these reduced
smokes establish a usable diagnostic adapter, not reference or production acceptance.
