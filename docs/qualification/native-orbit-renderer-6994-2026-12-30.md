# Restricted ordinary terrain successor with far cloud detail

Refs #114 and #81. Engine source `69943b7129c9d6c04965031c9a1897290e499305`
drops stale detail from far thin clouds and adds a night sky catalogue with nebulae
and galaxies, which the game does not select yet.
The [regular producer](https://github.com/DaveBeusing/Groundwork/actions/runs/52720354029)
built exact package `0.1.0-dev.52720354029.1`. Manifest SHA256:
`AAC25D8A9EDA3E5D29376D289279A3BF5AB38A579AFFCED8DFF65595B0993168`.
The [immutable archive](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.52720354029.1-immutable-complete)
contains the twelve original packages, manifest, exact-source license and archive
record.

The selected-source review compares it with the admitted
`03048a562dc97e4bf9de8125e251bf679d410893`. These files are unchanged:

| Source | Git blob in both commits |
| --- | --- |
| GpuMeshGeometry.cs | `580e24a97f3b4ff915714fe0e380d240448d0927` |
| GpuOrbitalCapture.cs | `eb44af756022e968992cdc23127bef53e7e2e418` |
| GpuPipeline.cs | `db1ffc8286714efc893eb04240adf6cee85dbc8e` |
| Cube.hlsl | `8b92c4b7a2ead24c6de59aae7ab5c8c65ea0efdd` |
| Build-D3D12Shaders.ps1 | `a80c8e7ded3056cedd192df4fae3ca252fbf35f4` |

- `TemporalClouds.hlsli`, `NightSkyV2.hlsli`, `Sky.hlsl` and the two new nebula
  includes change sky pixel shading only.
- No renderer C# source changes. `RenderCelestialSky.cs` accepts the new catalogue
  version.

The exact successor identity receives the existing `ReviewedFrameTerrain` profile
and its negative controls. Admission remains restricted to ordinary nonfused,
untextured, unshadowed terrain with the material pipeline disabled and zero
geometry translation. Work bounds, uncertainty handling and the
SceneColor/optical exclusion remain in force. Legacy eligibility is unchanged and
unknown identities remain unsupported.

This source review grants no installed, performance, optical, physical-display or
default-activation qualification. Earlier timings keep their original binary scope.
