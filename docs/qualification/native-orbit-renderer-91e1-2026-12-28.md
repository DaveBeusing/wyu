# Restricted ordinary terrain successor with cloud layers

Refs #114 and #81. Engine source `91e13e9cbac2fef8962d209f4d1bf0cf0c5f8019` adds
opt-in cloud layers, opt-in reduced clouds and diagnostic packed prop selection.
The [regular producer](https://github.com/DaveBeusing/Groundwork/actions/runs/52408558779)
built exact package `0.1.0-dev.52408558779.1`. Manifest SHA256:
`BE0AB410F5AE4E62B7138A10A192E18A910EA1655981126820D92D2B2F11252A`.
The [immutable archive](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.52408558779.1-immutable-complete)
contains the twelve original packages, manifest, exact-source license and archive
record.

The selected-source review compares it with the admitted
`9371ff52f463b1552508ae802f8cef86044af89b`:

| Source | Git blob in both commits |
| --- | --- |
| Cube.hlsl | `14e3753d59b87abadb63a14d74bd55ae1b2507dd` |
| GpuMeshGeometry.cs | `580e24a97f3b4ff915714fe0e380d240448d0927` |
| GpuOrbitalCapture.cs | `eb44af756022e968992cdc23127bef53e7e2e418` |

- `Build-D3D12Shaders.ps1` adds five pixel shader jobs from `Optical.hlsl`. The
  vertex jobs and common compiler flags are unchanged.
- `GpuPipeline.cs` only selects the names of these new pixel shaders. The WVP and
  root-constant upload, POSITION layout and input stride are unchanged.
- `GpuDevice.cs` and `D3D12Renderer.cs` admit the orbital globe for cloud layers.
  That needs the volume foreground preview and a sky with cloud layers.

The exact successor identity receives the existing `ReviewedFrameTerrain` profile
and its negative controls. Admission remains restricted to ordinary nonfused,
untextured, unshadowed terrain with the material pipeline disabled and zero
geometry translation. Work bounds, uncertainty handling and the
SceneColor/optical exclusion remain in force. Legacy eligibility is unchanged and
unknown identities remain unsupported.

This source review grants no installed, performance, optical, physical-display or
default-activation qualification. Earlier timings keep their original binary scope.
