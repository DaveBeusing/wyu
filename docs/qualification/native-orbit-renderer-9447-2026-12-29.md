# Restricted ordinary terrain successor with corrected cloud layers

Refs #114 and #81. Engine source `9447ca831f3436fc1e2498694da67621b1de879c`
corrects the last gaps, the dot grid and the level steps of the opt-in cloud
layers, prepares ground fog coverage faster, generates cave and relief bricks
faster with unchanged content, and makes the packed prop selection the default.
The [regular producer](https://github.com/DaveBeusing/Groundwork/actions/runs/52559597012)
built exact package `0.1.0-dev.52559597012.1`. Manifest SHA256:
`DB3D2E417EA009D4DA3E564775D0E82EEE0E73D656A3108FE8AC00976D690355`.
The [immutable archive](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.52559597012.1-immutable-complete)
contains the twelve original packages, manifest, exact-source license and archive
record.

The selected-source review compares it with the admitted
`4105926b8a80ecbed5ed6482068f42327ece22ba`. These files are unchanged:

| Source | Git blob in both commits |
| --- | --- |
| Cube.hlsl | `14e3753d59b87abadb63a14d74bd55ae1b2507dd` |
| GpuMeshGeometry.cs | `580e24a97f3b4ff915714fe0e380d240448d0927` |
| GpuOrbitalCapture.cs | `eb44af756022e968992cdc23127bef53e7e2e418` |
| Build-D3D12Shaders.ps1 | `a80c8e7ded3056cedd192df4fae3ca252fbf35f4` |

- `GpuPipeline.cs` (`650946d2` to `db1ffc82`), `GpuDevice.cs` and `GpuShadows.cs`
  gain CPU clocks around shadow recording. Only a test hook enables them. Commands,
  root signatures and pipelines are unchanged.
- The changed shaders are sky pixel shader includes: `CloudLayers.hlsli`,
  `LayeredClouds.hlsli` and `TemporalClouds.hlsli`.
- `D3D12PropCells.cs`, `GpuProps.cs` and `PropCellAdmission.Packed.cs` make the packed
  prop selection the default. `GROUNDWORK_WP16_PACKED_SELECTION=0` turns it off.
  Terrain meshes do not use this path.
- The `Groundwork.Voxels` changes keep densities, materials and meshes. Groundwork
  compared the hashes of 432 V2 and 432 V3 bricks with the source before.

The exact successor identity receives the existing `ReviewedFrameTerrain` profile
and its negative controls. Admission remains restricted to ordinary nonfused,
untextured, unshadowed terrain with the material pipeline disabled and zero
geometry translation. Work bounds, uncertainty handling and the
SceneColor/optical exclusion remain in force. Legacy eligibility is unchanged and
unknown identities remain unsupported.

This source review grants no installed, performance, optical, physical-display or
default-activation qualification. Earlier timings keep their original binary scope.
