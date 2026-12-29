# Restricted ordinary terrain successor with distributed cloud layers

Refs #114 and #81. Engine source `4105926b8a80ecbed5ed6482068f42327ece22ba`
removes the noise grid and straight walls from the opt-in cloud layers, adds an
opt-in level that spreads their march over four frames, and skips unchanged cells
in the opt-in packed prop selection.
The [regular producer](https://github.com/DaveBeusing/Groundwork/actions/runs/52510515456)
built exact package `0.1.0-dev.52510515456.1`. Manifest SHA256:
`B17F623EE0E3462DB218C74B0211E2FCDDC21E01D6CBEEEDB691CE247C276F43`.
The [immutable archive](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.52510515456.1-immutable-complete)
contains the twelve original packages, manifest, exact-source license and archive
record.

The selected-source review compares it with the admitted
`2389193bbc98de824a7c5f14a10689707fe74b9f`. These files are unchanged:

| Source | Git blob in both commits |
| --- | --- |
| Cube.hlsl | `14e3753d59b87abadb63a14d74bd55ae1b2507dd` |
| GpuMeshGeometry.cs | `580e24a97f3b4ff915714fe0e380d240448d0927` |
| GpuOrbitalCapture.cs | `eb44af756022e968992cdc23127bef53e7e2e418` |

Two files that were unchanged in earlier reviews differ here:

- `GpuPipeline.cs` (`7650e73d` to `650946d2`) gains one optional parameter, false by
  default. It selects the pixel shader of the new cloud level. Vertex shaders, root
  signatures and terrain pipelines are unchanged.
- `Build-D3D12Shaders.ps1` (`baf9cb22` to `a80c8e7d`) gains four pixel shaders of
  that level. The entries of all other shaders are unchanged.

Other changes in the renderer:

- `GpuOpticalTemporalClouds.cs`, `TemporalCloudHistory.cs` and `TemporalClouds.hlsli`
  are new. They run only with `RenderSky.CloudLayers` and
  `RenderOpticalQuality.TemporalCloudLayers`. `Optical.hlsl` includes them behind defines.
- `GpuDevice.cs` publishes the cloud history after the draw fence is signalled.
  `GpuTextures.cs` adds descriptors when optical composition is enabled.
- `GpuProps.cs` and `PropCellAdmission.Packed.cs` track the last written prop
  references. Terrain meshes do not use this path.

The exact successor identity receives the existing `ReviewedFrameTerrain` profile
and its negative controls. Admission remains restricted to ordinary nonfused,
untextured, unshadowed terrain with the material pipeline disabled and zero
geometry translation. Work bounds, uncertainty handling and the
SceneColor/optical exclusion remain in force. Legacy eligibility is unchanged and
unknown identities remain unsupported.

This source review grants no installed, performance, optical, physical-display or
default-activation qualification. Earlier timings keep their original binary scope.
