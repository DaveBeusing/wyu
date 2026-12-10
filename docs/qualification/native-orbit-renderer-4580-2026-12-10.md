# Exact Orbit renderer contract: 4580 successor

This admits only renderer informational version
`0.1.0+4580b3dc700a95f2574326a352e9c7f3cd17a8b3` to the existing additional FP32
common-plane proof. Historical renderer
`0.1.0+c037e10cc7813e9d309573dee4fb0dea8788df93` remains supported for retained
captures. Matching is ordinal and exact: shortened, differently cased, suffixed,
other/future revisions and package-version labels are unsupported. Version
metadata does not authenticate capture files or replace package/payload guards.

The successor is the source of verified package `0.1.0-dev.48168695620.1`;
[bootstrap provenance](../build-bootstrap.md) owns the package/consumer pin. This
source-contract decision is not a new native capture, reference qualification,
shader-bytecode equivalence claim or production activation.

## Source proof

Git objects were compared from `c037e10cc7813e9d309573dee4fb0dea8788df93` to
`4580b3dc700a95f2574326a352e9c7f3cd17a8b3`. The latter merges #304 directly over
c037. Only `GpuPropAllocationTrace.cs`, `GpuPropTiming.cs` and `GpuProps.cs` change
inside the renderer: bounded optional prop diagnostics and typed reference-value
equality. Those changes do not replace terrain vertex packing, its VS, matrix
constants, capture policy or geometry identity. No new fence/opacity authority is
inferred from prop diagnostics.

These full files are byte-identical in both revisions; the shared Git blob IDs
provide a reproducible check under `src/`:

| Relative source path | Shared Git blob |
|---|---|
| `Groundwork.Rendering.D3D12/Shaders/Cube.hlsl` | `29075e542728ebbfb825948eefc7d6dc2550454b` |
| `Groundwork.Rendering.D3D12/GpuPipeline.cs` | `bd5936dc626a8d514502c648dd13994719496632` |
| `Groundwork.Rendering.D3D12/GpuMeshGeometry.cs` | `160e808179bade586646b24cc63a6421d8b8231a` |
| `Groundwork.Rendering.D3D12/GpuOrbitalCapture.cs` | `00ba8f03fee36fd39de90cea0b08c6b69e980630` |
| `Groundwork.Rendering.D3D12/GpuOrbitalCaptureTrace.cs` | `d1529cf2f0e1427c430d192b9be7b09bbb868598` |
| `Groundwork.Rendering.D3D12/GpuTerrainAtlasSky.cs` | `f84453a6f598b5571629a71b2066049b058f8c6e` |
| `Groundwork.Rendering.D3D12/Groundwork.Rendering.D3D12.csproj` | `a4a469bb7e7e09e914c372413606bf830c36bcc7` |
| `Groundwork.Rendering/OrbitalCaptureIdentity.cs` | `72ec24bfd57aba96bcdb9370c126a894a5fa9f75` |

`GpuPipeline.Draw` uploads the prepared `WorldViewProjection` through root
constants and passes that same field to `MeshGeometry.Draw`/`PrepareVisibility`;
`Policy` records it. PBR preparation changes other lanes while preserving this
matrix. `Cube.hlsl` retains its row-major `mul(float4(position,1),matrix)` VS;
CPU packing retains binary32 position-plus-group-translation order. The new
certificate still supports only zero group translation and the known nonfused
path. No HDR, deforming or fused vertex path inherits permission.

## Unchanged guards and validation boundary

The existing opaque/current-world core authority, world/projection/near-plane and
epoch checks, exact context/frame/geometry binding, loss handling, 500-million
source-triangle budget, 8e-6 original tolerance and conservative FP32 enclosure
remain unchanged. Extra proof passes remain fully charged; unknowns and original
positive mismatches cannot be converted into zero-error evidence by a new label.

Portable controls add a positive successor identity and full verifier certificate,
plus malformed/case/suffix/future/package-label rejections, fused-path rejection
for both supported revisions and a hash-bound translated-geometry rejection.
Source changes were prepared without running builds/tests/native work. Required
package-backed build/probe, independent review and CI evidence must cover the
actual delivery snapshot; no successful new execution is asserted here.

The historical 12,843-frame inventory and 3,211-C-frame offline closure remain
unchanged and keep their original consumer/renderer provenance. No old JSON or
capture was relabelled as successor evidence. Current-world live integration,
non-flat PBR/VRS/fused/retained paths, stress capture above 128 groups, full-phase
CPU/GPU and physical display, installed paired-reference acceptance, historical
R09 recovery and WP16 performance gates remain separate. Qualification is
**BLOCKED**; #226/#214 remain **NO-GO**.

## Executed successor checkpoint

The [10 December successor checkpoint](successor-recovery-481686-2026-12-10.md) records the package-backed 69 Oracle/75 verifier/584 admission checks and new actual 1920x1080 C-only vertex/PBR captures. Historical provenance and all remaining qualification gates above remain separate.
