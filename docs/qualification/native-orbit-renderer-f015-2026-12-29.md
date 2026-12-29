# Restricted ordinary terrain successor with cloud edge and shadow fixes

Refs #114 and #81. Engine source `f015be68173d7958a733dcd5112c52956f0a4bf6`
corrects reused cloud pixels at hard edges and keeps sunlit terrain free of its own
shadow.
The [regular producer](https://github.com/DaveBeusing/Groundwork/actions/runs/52617988144)
built exact package `0.1.0-dev.52617988144.1`. Manifest SHA256:
`DC8C9A93F10BB026DDC64796B7BFDAFF6F594FAF430DCF4E317434A06659402A`.
The [immutable archive](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.52617988144.1-immutable-complete)
contains the twelve original packages, manifest, exact-source license and archive
record.

The selected-source review compares it with the admitted
`d3fa75713da55fd993f8f135f0cdc1807a9563a9`. These files are unchanged:

| Source | Git blob in both commits |
| --- | --- |
| GpuMeshGeometry.cs | `580e24a97f3b4ff915714fe0e380d240448d0927` |
| GpuOrbitalCapture.cs | `eb44af756022e968992cdc23127bef53e7e2e418` |
| GpuPipeline.cs | `db1ffc8286714efc893eb04240adf6cee85dbc8e` |
| Build-D3D12Shaders.ps1 | `a80c8e7ded3056cedd192df4fae3ca252fbf35f4` |

- `Cube.hlsl` changes from blob `14e3753d59b87abadb63a14d74bd55ae1b2507dd` to
  `51ce2ea2d8ac287f02ce454afeb1678df053cef6`. The change is limited to the pixel
  shader functions `CompareShadow`, the new `CompareShadowQuad` and
  `ShadowVisibility`, which only shadowed terrain calls. `VSMain`, the other
  vertex shaders, the constants and the shadow maps are unchanged. The verifier
  admits unshadowed terrain only, so the reviewed vertex path stays the same.
- `TemporalClouds.hlsli` is a sky pixel shader include.
- No engine C# source changes.

The exact successor identity receives the existing `ReviewedFrameTerrain` profile
and its negative controls. Admission remains restricted to ordinary nonfused,
untextured, unshadowed terrain with the material pipeline disabled and zero
geometry translation. Work bounds, uncertainty handling and the
SceneColor/optical exclusion remain in force. Legacy eligibility is unchanged and
unknown identities remain unsupported.

This source review grants no installed, performance, optical, physical-display or
default-activation qualification. Earlier timings keep their original binary scope.
