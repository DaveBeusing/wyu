# Restricted ordinary terrain successor with declared sky and distant air

Refs #114 and #81. Engine source `03048a562dc97e4bf9de8125e251bf679d410893`
lets the game declare that clear pixels above the horizon are sky, shows air in front
of distant terrain, keeps clouds on rays that graze a layer base and frees steep
sunlit shapes from shadow ribs.
The [regular producer](https://github.com/DaveBeusing/Groundwork/actions/runs/52642230696)
built exact package `0.1.0-dev.52642230696.1`. Manifest SHA256:
`13D188D2DDBCA9A3AFC8A4C19084665991EB6C8CCD0B50B74CFD00871A1A5D29`.
The [immutable archive](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.52642230696.1-immutable-complete)
contains the twelve original packages, manifest, exact-source license and archive
record.

The selected-source review compares it with the admitted
`f015be68173d7958a733dcd5112c52956f0a4bf6`. These files are unchanged:

| Source | Git blob in both commits |
| --- | --- |
| GpuMeshGeometry.cs | `580e24a97f3b4ff915714fe0e380d240448d0927` |
| GpuOrbitalCapture.cs | `eb44af756022e968992cdc23127bef53e7e2e418` |
| GpuPipeline.cs | `db1ffc8286714efc893eb04240adf6cee85dbc8e` |
| Build-D3D12Shaders.ps1 | `a80c8e7ded3056cedd192df4fae3ca252fbf35f4` |

- `Cube.hlsl` changes from blob `51ce2ea2d8ac287f02ce454afeb1678df053cef6` to
  `8b92c4b7a2ead24c6de59aae7ab5c8c65ea0efdd`. The change is limited to the pixel
  shader functions `CompareShadow` and `ShadowVisibility`, which only shadowed
  terrain calls. `VSMain`, the other vertex shaders, the constants and the shadow
  maps are unchanged. The verifier admits unshadowed terrain only, so the reviewed
  vertex path stays the same.
- `Optical.hlsl`, `Sky.hlsl` and `LayeredClouds.hlsli` change sky pixel shading
  only.
- `D3D12VolumeTerrain.cs` packs the distant sheet beside the near window. The near
  meshes still come from the unchanged `PackVolumeTerrain`. Without a distant sheet
  its result is returned as it is.
- `GpuOpticalVolume.cs` and `GpuOpticalVolumeForegroundExtras.cs` change constants
  of the optical composite, which the verifier excludes.

The exact successor identity receives the existing `ReviewedFrameTerrain` profile
and its negative controls. Admission remains restricted to ordinary nonfused,
untextured, unshadowed terrain with the material pipeline disabled and zero
geometry translation. Work bounds, uncertainty handling and the
SceneColor/optical exclusion remain in force. Legacy eligibility is unchanged and
unknown identities remain unsupported.

This source review grants no installed, performance, optical, physical-display or
default-activation qualification. Earlier timings keep their original binary scope.
