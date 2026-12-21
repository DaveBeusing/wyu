# Reviewed ordinary-terrain transform: exact 25f93 renderer

This extends only the existing additional offline/in-process FP32 common-plane
certificate to informational version
`0.1.0+25f93b594fd95331d38c835a6e975836ef2c82f7`, under a narrower recorded path
contract. It does not activate a renderer, approve native execution, qualify a
reference, authenticate capture bytes, or establish shader-bytecode equivalence.
The [4580 source contract](native-orbit-renderer-4580-2026-12-10.md) and original
c037 eligibility retain their exact historical behavior.

## Selected source evidence

Independent source review compared Groundwork
`4580b3dc700a95f2574326a352e9c7f3cd17a8b3` with
`25f93b594fd95331d38c835a6e975836ef2c82f7`. Relevant whole files changed; the
review establishes only the selected ordinary terrain position path:

- `src/Groundwork.Rendering.D3D12/Shaders/Cube.hlsl`: `VSMain` and `VSNormals`,
  whose position uses the row-major captured matrix and whose normal variant
  delegates position calculation to `VSMain`.
- `src/Groundwork.Rendering.D3D12/GpuMeshGeometry.cs`: `PackMesh` source-position
  packing and the matrix passed to visibility/capture and ordinary terrain draw.
- `src/Groundwork.Rendering.D3D12/GpuPipeline.cs`: ordinary terrain matrix
  preparation/upload from the same immutable scene and target extent.
- `eng/Build-D3D12Shaders.ps1`: both revisions declare DXC package `1.9.2609.5`,
  `VSMain`/`VSNormals`, target `vs_6_0`, no defines on these two entries, and
  common flags `-HV 2021 -O3 -WX -Zpr`. These source declarations do not prove
  identical generated DXIL or runtime compiler/module identity.

Material/appearance, textured/shadowed, fused, HDR/optical and deforming/other
vertex paths receive no new certificate from this review.

## Mechanical path boundary

One byte-backed profile is classified once from the actual renderer assembly
identity in the collector, or the inventory renderer declaration in replay. Both
callers use the same central predicate. Only exact 25f93 additionally requires
`TexturedDrawPath=false`, `ShadowedDrawPath=false`,
`MaterialPipelineBound=false` and `FusedTerrainStyle=null`. Missing or malformed
replay flags cannot establish eligibility. Ordinal exact matching rejects short,
case-changed, suffixed, future and package-only labels. No blanket version-only
25f93 support is added.

The native recorder already marks optical composition unsupported and emits
`Complete=false`; fresh evaluation rejects incomplete records. Recorded flags
still rely on exact source and payload provenance, not self-authenticating JSON.
Zero group translation, supported binary32 inputs/arithmetic, unchanged 8e-6
original tolerance, complete additional-pass charging under the 500-million
triangle limit, original positive mismatches and nullable unknown totals remain
unchanged. Retained-color lineage gains no fresh rejection authority.

## Verification and disposition

The existing `OrbitGroupProbe --native-reasons-proof` route includes focused
synthetic identity/path, legacy-parity, enclosure, translated, subnormal/overflow,
budget and positive-mismatch controls. Source was prepared without executing a
build, controls, replay or native workload. Independent final reviews, the affected
package-backed build/probe and required CI must cover the delivered snapshot.
No capture or historical result is relabelled; installed/reference qualification
and runtime/default activation remain BLOCKED/NO-GO under their existing gates.
