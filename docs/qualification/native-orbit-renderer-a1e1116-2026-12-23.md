# Restricted ordinary terrain Oracle successors

Refs #114. These exact renderer identities may use the existing
`ReviewedFrameTerrain` source-triangle alternative:

- `0.1.0+d74aae08c4d83840aebc87bc1b9578eb8ac0948c`
- `0.1.0+dd17b9083ed68344b7880bbf9bd2d6c45ddd6ba5` (the package pinned at the original checkpoint)
- `0.1.0+708714d041c0b5c329ce566767fe7de76edc6b1d` (27 December selected-source renewal)
- `0.1.0+1b49504c41f6d3b96fc114c391ae811e51e35786` (27 December audio-recovery package handoff)
- `0.1.0+89a05754f981a53978ad503581f185a28d6a855d` (28 December selected-source mesh-observation successor)

This renews a restricted source contract, not native visibility, a whole binary,
SceneColor, installed qualification or a default rendering decision.

## Mesh-observation successor source boundary

The exact 89a057 successor is compared with the already admitted 1b49504 source.
`Cube.hlsl` is byte-identical (blob `14e3753d59b87abadb63a14d74bd55ae1b2507dd`),
as are `GpuDevice.cs` and `GpuOrbitalCapture.cs`. Shader compiler declarations
remain blob `6a6df091a32a199241cb368deab9b515c7661613`: DXC 1.9.2609.5,
`VSMain`/`VSNormals`, `vs_6_0` and `-HV 2021 -O3 -WX -Zpr` are unchanged.

The changed `GpuMeshGeometry.cs` (`913d33f1cb76f319fe8e3244595d978c52b3d907`
to `580e24a97f3b4ff915714fe0e380d240448d0927`) adds only the optional cumulative
Create/Map observations. Removing those three diagnostic calls recovers the old
complete file. `PackMesh` positions, translation, packing, bounds and capture
inputs are unchanged. Its LF/UTF-8 method SHA256 is
`6F3C63E7A9191E2504F1B284902C088AD872B580A6C25F01B418F7CC6639A8C4`.
`GpuPipeline.cs` (`8c3449420af43d671bce6a1dd2f4081fef811263` to
`a547e907b29bca8d004a4f673d8bb1d19bdd8b8c`) adds the same diagnostics and names
the unchanged cube-buffer Width expression. Ordinary WVP/root-constant upload,
POSITION layout and input stride remain unchanged. The remaining production
delta adds snapshot counters and saturating publication, not vertex data or uniforms.

Only the existing `ReviewedFrameTerrain` profile is extended. Legacy eligibility,
ordinary nonfused/untextured/unshadowed/material-false requirements, zero-translation,
uncertainty, original tolerance and work budgets remain unchanged. This source
review does not establish DXIL-byte identity, native timing, current-world authority,
SceneColor/optical behavior, physical display or new full-reference qualification.
The five historical captures and their 19,245 Known frames are not replayed here.

## Checked source boundary

The predecessor is renderer `35ef5e8f90dc97e04108117b0225d25844d73c58`.
At d74, the complete Cube shader, Pipeline/WVP/input/root definitions, mesh
packing and compiler declarations are identical to that predecessor:

| Source | Git blob at 35ef and d74 |
| --- | --- |
| Cube.hlsl | `24c6b914b2d67c3be9b05aa2b91bcffd52e89d73` |
| GpuPipeline.cs | `8debda3a160dc79a8f775783d8b78b2049d17b5a` |
| GpuMeshGeometry.cs | `913d33f1cb76f319fe8e3244595d978c52b3d907` |
| Shader compiler declarations | `2724244a529785ae5f70250e2f7416bbea014c43` |

At current master a1, Cube and Pipeline have other changes. Its Rendering and
Rendering.D3D12 subtrees are unchanged from the pinned dd17 source. The selected ordinary `VSMain` /
`VSNormals` source, vertex selection, frame-terrain preparation and WVP/root
constant upload remain identical. POSITION is float3 at offset 0; color and
normal fields, input stride, root b0 and 40 constants are unchanged. Mesh packing
retains the same blob. The selected vs_6_0 compiler jobs and common flags are
unchanged. This is selected-source equivalence, not complete shader or DXIL
identity. The changed filtered material helpers do not participate in this path.

At 708714, relative to dd17, the complete `Cube.hlsl` is identical (blob
`14e3753d59b87abadb63a14d74bd55ae1b2507dd`), as is `GpuMeshGeometry.cs`
(`913d33f1cb76f319fe8e3244595d978c52b3d907`). The selected VSMain/VSNormals,
POSITION layout, root b0/40 constants, WVP upload and zero-translation packing
remain unchanged. Shader compilation adds only three SceneColor optical pixel
jobs; the selected `vs_6_0` jobs and `-HV 2021 -O3 -WX -Zpr` flags are unchanged.
Pipeline differences concern optical/SceneColor output and blend/target/clear
behavior, outside this restricted transform. This does not claim DXIL-byte
identity or qualify those changed composition paths. The existing native-capture
host explicitly sets SceneColorOutput to null; the engine's independent
unsupported-composition guard remains intact.

The verified `0.1.0-dev.52009197782.1` Rendering.D3D12 package binds source 708714:
NUPKG SHA256 `EED27A14DD27E17451C3C34583FEC18018DEBC4F85DEB3E471DC7AE6621D69A4`,
DLL SHA256 `712B3CFE3C56B0F14315B266D5BEAEE9DC77C83007E8515093FE9AADCF65DE0C`,
MVID `30eedd1a-3e2f-4210-90e8-ba96ea89b67f`. These identify the reviewed payload;
the version string alone is not authenticity. Existing exact-identity, altered
identity, path-flag, fused/translated, uncertainty and bounded-work probe cases
also cover this successor. No retained capture replay is needed for this
unchanged transform/Oracle arithmetic contract.

At 1b49504 the complete Rendering, Rendering.D3D12, Voxels, Core, Physics.Bepu
and Simulation source trees are identical to 708714, as are the SDK/build and
shader compiler inputs. Production changes are restricted to WindowsAudio
device notifications/reopening/callback lifetime. This permits the same exact,
restricted transform source profile; it does not transfer timing, resource,
Audio lifecycle, installed or whole-binary qualification to the new package.
The verified producer is master run 52150003095 attempt 1, package
`0.1.0-dev.52150003095.1`, manifest SHA256
`84DA3C519D08E0F0ACFBBEE4498EF2861A8643AFB0D04E52B67162B0F709EF4D`.
All twelve package/DLL identities are bound to source 1b49504; preserve the
immutable-archive handoff gate before downstream integration. The retained
57-seed and triangle-transform proofs need no unchanged-input repetition.

## Unchanged restrictions

The Oracle still requires explicit false textured/shadowed/material flags,
nonfused rendering, zero geometry translation, valid finite captured matrices,
complete native recording and the existing arithmetic uncertainty/work limits.
The legacy profile and all unknown-identity handling remain unchanged.

SceneColor is excluded. Its HDR intermediate and fullscreen output processing
are separate from the ordinary path, and the renderer's existing
`MarkUnsupportedComposition` guard remains authoritative. Adding an exact
version never makes an incomplete, optical or SceneColor capture complete.

## Evidence use

The retained d74 C-Horizon captures contain 72 Unknown frames per run. These
aliases permit an independently checked offline replay; they do not assert that
the frames become Known. Preserve original reports, raw bytes and all other
verification fields. A replay may receive only retained-certificate credit.
New dd17 captures need their own provenance and checks. Full phase, timing,
memory, uploads, movement, quality and display gates remain separate; #226 stays
NO-GO and the approved numeric limits are unchanged.
