# Restricted ordinary terrain successor with stable water glint and faster meshes

Refs #81. Engine source `376242bc3114511d55a70f1328cbb999f780d5b3`
keeps the glint of water finite in twilight, rejects a scene whose projection is not
finite and builds the meshes of landscapes with fewer field evaluations. The
[regular producer](https://github.com/DaveBeusing/Groundwork/actions/runs/53127076611)
built exact package `0.1.0-dev.53127076611.1`. Manifest SHA256:
`502CB7E28F0412DC27218D2F593AB4E3D0BA2168ACA6196E3938404E9E6030B8`.
The [immutable archive](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.53127076611.1-immutable-complete)
contains the twelve original packages, manifest, exact-source license and archive
record.

The selected-source review compares it with the admitted
`1b8e5d280ef539e640aa29643f022ab0851e7ccf`. In the two rendering packages these files
changed:

| Source | Git blob before | Git blob after |
| --- | --- | --- |
| Water.hlsl | `8e526d6647d2242193a8bc5c7ea1dca6a0541b69` | `d77570ab40a6caf8a8e8902432516ae4d7fc31a8` |
| RenderFrame.cs | `8ac14240f40490381053a61a3b6eb82893d74ef6` | `8c2aed5813efd7afb2a9bf967122e57259e69403` |
| WaterSurface.cs | `e206228648faf35d04a080591e4b1d9a7f5422d4` | `358cf7c64b261c50cb45b514acfe268712533690` |

The capture rejects frames with water, so the water files cannot reach it. `RenderFrame.cs`
only rejects a scene with an infinite projection, and every admitted scene draws the same.
`Cube.hlsl`, `GpuOrbitalCapture.cs`, `GpuMeshGeometry.cs`, `GpuPipeline.cs` and
`GpuDevice.cs` are unchanged.

The exact successor identity receives the existing `ReviewedFrameTerrain` profile
and its negative controls. Admission remains restricted to ordinary nonfused,
untextured, unshadowed terrain with the material pipeline disabled and zero
geometry translation. Work bounds, uncertainty handling and the
SceneColor/optical exclusion remain in force. Legacy eligibility is unchanged and
unknown identities remain unsupported.

This source review grants no installed, performance, optical, physical-display or
default-activation qualification. Earlier timings keep their original binary scope.
