# Restricted ordinary terrain successor with cloud light and step fixes

Refs #114 and #81. Engine source `d3fa75713da55fd993f8f135f0cdc1807a9563a9`
softens the light beside gaps of a cloud deck, shares the march budget between
cloud layers, speeds up terrain rays with unchanged hits, lets a private build
hand its validated mesh plan to the matching published build, and adds an opt-in
coarse sheet of distant terrain.
The [regular producer](https://github.com/DaveBeusing/Groundwork/actions/runs/52601864291)
built exact package `0.1.0-dev.52601864291.1`. Manifest SHA256:
`5B7B8A9A80CC841F804D65CC1977E8BA7DD2F905EA549183DEFE67F166304575`.
The [immutable archive](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.52601864291.1-immutable-complete)
contains the twelve original packages, manifest, exact-source license and archive
record.

The selected-source review compares it with the admitted
`9447ca831f3436fc1e2498694da67621b1de879c`. These files are unchanged:

| Source | Git blob in both commits |
| --- | --- |
| Cube.hlsl | `14e3753d59b87abadb63a14d74bd55ae1b2507dd` |
| GpuMeshGeometry.cs | `580e24a97f3b4ff915714fe0e380d240448d0927` |
| GpuOrbitalCapture.cs | `eb44af756022e968992cdc23127bef53e7e2e418` |
| GpuPipeline.cs | `db1ffc8286714efc893eb04240adf6cee85dbc8e` |
| Build-D3D12Shaders.ps1 | `a80c8e7ded3056cedd192df4fae3ca252fbf35f4` |

- The changed shaders are sky pixel shader includes: `CloudLayers.hlsli`,
  `LayeredClouds.hlsli` and `TemporalClouds.hlsli`.
- `D3D12VolumeTerrain.cs`, `D3D12VolumeOpticalCoverage.cs` and
  `GpuOpticalVolumeAdmission.cs` gain the distant sheet. It is appended after the
  near meshes only through a new staging overload that WYU does not call. The
  existing overloads pass no sheet, so their meshes, order and bounds stay the same.
  Texture mapping changes only for positions outside the neighborhood of a near mesh.
- `VolumeCollision.cs` skips triangle ranges that a ray cannot reach. Groundwork
  tests compare hits, order and budgets with a scan of every triangle.
- `VolumeStreamingContracts.cs` reuses the mesh plan of a private build only for
  identical ordered requests, complete brick hits and no edit.

The exact successor identity receives the existing `ReviewedFrameTerrain` profile
and its negative controls. Admission remains restricted to ordinary nonfused,
untextured, unshadowed terrain with the material pipeline disabled and zero
geometry translation. Work bounds, uncertainty handling and the
SceneColor/optical exclusion remain in force. Legacy eligibility is unchanged and
unknown identities remain unsupported.

This source review grants no installed, performance, optical, physical-display or
default-activation qualification. Earlier timings keep their original binary scope.
