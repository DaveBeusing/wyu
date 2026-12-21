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
budget and positive-mismatch controls. Source `97a8f7e432a1175a93ea20e8df66cdd3e8b5a524`
passed the affected Client/Probe Release builds with zero warnings/errors and the
focused synthetic proof, using the private verified package from Groundwork
`b149c79263b881882e5654e985a39fa16a6a27f2`. Its required consumer CI passed on the
same source tree.

A bounded offline replay then checked the two original horizon and normal-cone C
captures, without regenerating native frames. Each original 1,605-frame capture
now reports VERIFIED integrity, 1,605 Known, zero Unknown, 17 additional
FP32-certified groups and zero total/observed mismatches (the aggregate total was
previously unavailable). Every other legacy Verification property is unchanged.
This result is scoped to those retained certificates. Independent raw-result
audit PASSED; outer-result SHA256:
`3D96E802414866F6FA01DAA1C77BFFED7764E0329CC1E17EC8E6883B488A584C`.
Historical capture provenance remains unchanged.

The current combined target consumes a newer verified package; the executed
source/package evidence above is not qualification of that new binary. Required
combined CI must cover delivery. No new native, timing, installed/reference or
runtime/default activation acceptance follows; their existing gates remain
BLOCKED/NO-GO.

## Source-ready renewal for the frame-measurement successor

A separate exact profile is prepared for renderer
`0.1.0+3a61e59846fa55a598e09c95e4ba4ac0e96b61cb`. Groundwork #403 delivered that
commit with tree `7e9ece4fa60a2e038fc0913d67a742ae272dd31b`, identical to reviewed
candidate `af2c08caf1d22c078be4a1a1ecf0c9d5fa8d310b`. Independent
25f93-to-candidate source review retained the selected ordinary `Cube.hlsl`
`VSMain`/`VSNormals`, `GpuPipeline` matrix preparation/upload and root/input ABI,
`GpuMeshGeometry.PackMesh`, and shader compiler declarations. This is selected
path evidence; it does not assert whole-renderer or generated-DXIL identity.
The distinct byte profile requires the same three explicitly false path flags,
nonfused recording and unchanged zero-translation/arithmetic/work-budget rules.
The legacy version-only helper remains restricted to c037/4580; 25f93 behavior
and the primary oracle arithmetic are unchanged.

Delivery of this renewal requires the regular producer `50745919371`, verified
package handoff, affected new-package Client build/probes and required consumer CI.
No new renderer admission or execution result follows from the older retained
25f93 replay. Independent final reviews and exact package-backed validation must
cover the delivered snapshot; their results belong to the associated pull request.
All runtime/installed/production gates remain separate.

## Native-readiness successor

The exact renderer `0.1.0+35ef5e8f90dc97e04108117b0225d25844d73c58`
(Groundwork #405, tree `454cf6cb57354a8df122e8c0a839d7486e4817ab`) maps to the
same restricted `ReviewedFrameTerrain` transform profile. Relative to `3a61e598`,
its six changed files cover volume-native readiness notification, portable/native
controls and two additive CI selectors. The selected ordinary terrain vertex,
matrix/upload/root/input/position packing paths and shader compiler declarations
remain unchanged. This source comparison provides no generated-DXIL or
whole-renderer identity, timing or qualification transfer.

The new identity still requires all three path flags explicitly false, nonfused
recording, zero translation, and the unchanged arithmetic/tolerance/work limits.
Unknown revisions and the legacy version-only helper remain unchanged. The new
exact string is covered by the same positive and negative restricted-path controls.
Regular verified packages, affected Client/probe builds, independent final reviews
and required consumer CI remain delivery gates; native and production qualification
remain separate.
