# Restricted ordinary terrain successor with admitted foreground props

Refs #114 and #81. Engine source `ae59ebea5839e0156029128ab76f5da78dd68a62`
admits foreground optics while props cannot draw yet, reads cloud noise from
textures, packs terrain on several threads and can hold the last orbital image.
The [regular producer](https://github.com/DaveBeusing/Groundwork/actions/runs/52753902547)
built exact package `0.1.0-dev.52753902547.1`. Manifest SHA256:
`B7654175352FC86CE1B17E6D18B1E9F765B61814C72323C5EE9FA238FBE70717`.
The [immutable archive](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.52753902547.1-immutable-complete)
contains the twelve original packages, manifest, exact-source license and archive
record.

The selected-source review compares it with the admitted
`69943b7129c9d6c04965031c9a1897290e499305`. These files are unchanged:

| Source | Git blob in both commits |
| --- | --- |
| GpuMeshGeometry.cs | `580e24a97f3b4ff915714fe0e380d240448d0927` |
| GpuOrbitalCapture.cs | `eb44af756022e968992cdc23127bef53e7e2e418` |
| Cube.hlsl | `8b92c4b7a2ead24c6de59aae7ab5c8c65ea0efdd` |

These files changed:

| Source | Git blob before | Git blob after |
| --- | --- | --- |
| GpuPipeline.cs | `db1ffc8286714efc893eb04240adf6cee85dbc8e` | `b15aec35f09b0f8170be1d5e5e64790262219182` |
| Build-D3D12Shaders.ps1 | `a80c8e7ded3056cedd192df4fae3ca252fbf35f4` | `18eaf4b73765429a220e763f12c71c0a2c5774c4` |

- `GpuPipeline.cs` changes two conditions of the foreground optics: a frame that
  omits its props no longer fails. Terrain state, draws and depth are the same.
- `Build-D3D12Shaders.ps1` adds two compute shaders for cloud noise. No existing
  shader changes its entry point, profile or defines.
- `CloudLayers.hlsli`, `LayeredClouds.hlsli` and `Sky.hlsl` change cloud shading only.
- `D3D12VolumeTerrain.cs` and `RenderMesh.cs` write the same vertices, indices,
  colors and normals into fixed places, now from several threads and without a
  second copy. The checks of the mesh are the same.
- `D3D12DeviceSession.cs`, `D3D12RenderOwner.cs` and `D3D12Renderer.cs` keep the last
  orbital image in the window until the first terrain is drawn. This is opt-in.

The exact successor identity receives the existing `ReviewedFrameTerrain` profile
and its negative controls. Admission remains restricted to ordinary nonfused,
untextured, unshadowed terrain with the material pipeline disabled and zero
geometry translation. Work bounds, uncertainty handling and the
SceneColor/optical exclusion remain in force. Legacy eligibility is unchanged and
unknown identities remain unsupported.

This source review grants no installed, performance, optical, physical-display or
default-activation qualification. Earlier timings keep their original binary scope.
