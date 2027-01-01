# Restricted ordinary terrain successor with water, snow, prop light and terrain grain

Refs #81. Engine source `1b8e5d280ef539e640aa29643f022ab0851e7ccf`
adds a sea, lakes, rivers and ice, falling and lying snow, prop shadows and
sunlight and terrain grain. The
[regular producer](https://github.com/DaveBeusing/Groundwork/actions/runs/53053929751)
built exact package `0.1.0-dev.53053929751.1`. Manifest SHA256:
`CEA8C4C398504C46F134240BAC3260A397AAD1D22845788DEBA4C05D18FBE3EF`.
The [immutable archive](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.53053929751.1-immutable-complete)
contains the twelve original packages, manifest, exact-source license and archive
record.

The selected-source review compares it with the admitted
`7fc6c52c383a3a638c4d0917c3ac7467442c98ae`. Files on the path of the orbital
capture that changed:

| Source | Git blob before | Git blob after |
| --- | --- | --- |
| Cube.hlsl | `ebba3be3493a676928751ff1a1523b2cd51e387e` | `5b2977cb8901483bcd0f3957b0b0ed2934ebb7ad` |
| GpuPipeline.cs | `fcab7833ffb6a504d82062c73c0767f1a0a7c6e1` | `5ac505cf3026a2bc86e65dbd0b3472a2a0108d24` |
| GpuDevice.cs | `badeb0ef41bfb19cac7ad72ae61aefae07f291e7` | `fc9f5b62189667854bc87b3f20d8d0032810e5d7` |
| Build-D3D12Shaders.ps1 | `6f9b5c116a944efa5046afb9ae4c29652214f95a` | `06baa266859c397e754dc7ea841aa00114ddc6b4` |

`SnowGround.hlsli` and `GpuSnowGround.cs` are new.

- `Cube.hlsl` changes the color and opacity of sunlit terrain only when `SunDirection.w` is
  above one. `GpuPipeline.cs` writes 2 there only for a frame with terrain grain. Props
  without a material get 3 when the frame asks for prop sunlight. Positions, depth and
  vertex layout are unchanged.
- The ordinary terrain pass now binds a descriptor table for snow on the ground. It holds
  data only for a frame with scene color output and falling snow, and never for generated
  orbital normals. Otherwise the constants read as zero and the shader returns the color
  unchanged.
- `GpuPipeline.cs` and `GpuDevice.cs` add passes for water and prop shadows. A frame records
  them only when it asks for them. The depth texture becomes typeless only for the scene
  color output, which the orbital capture excludes.
- The build script adds shaders and keeps the terrain entries. The shaders for props without
  a material are built without the snow on the ground.

`GpuOrbitalCapture.cs` and `GpuMeshGeometry.cs` are unchanged. The capture rejects a
frame with rain, snow or water, since their content would be missing from the hash.

The exact successor identity receives the existing `ReviewedFrameTerrain` profile
and its negative controls. Admission remains restricted to ordinary nonfused,
untextured, unshadowed terrain with the material pipeline disabled and zero
geometry translation. Work bounds, uncertainty handling and the
SceneColor/optical exclusion remain in force. Legacy eligibility is unchanged and
unknown identities remain unsupported.

This source review grants no installed, performance, optical, physical-display or
default-activation qualification. Earlier timings keep their original binary scope.
