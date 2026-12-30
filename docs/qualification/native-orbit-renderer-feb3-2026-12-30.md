# Restricted ordinary terrain successor with rain and shared flight pipelines

Refs #81. Engine source `feb324cbf07e3303d0ee9ef270f5a69b774c9ef3`
can draw rain, shares cloud and sky pipelines between renderers, draws the sky in
the first frame of new terrain and frees walking players beside walls. The
[regular producer](https://github.com/DaveBeusing/Groundwork/actions/runs/52841082302)
built exact package `0.1.0-dev.52841082302.1`. Manifest SHA256:
`076CA898D1929FFB08106D62BBDC05CA778CFC1B7182A5BF9EACD36D09FE5A05`.
The [immutable archive](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.52841082302.1-immutable-complete)
contains the twelve original packages, manifest, exact-source license and archive
record.

The selected-source review compares it with the admitted
`955a0f03bc775fc79b7ab62d34c8093ac472bbf0`. `GpuOrbitalCapture.cs`
(`eb44af756022e968992cdc23127bef53e7e2e418`), `GpuMeshGeometry.cs`
(`f0e461f4529ae6465c806f0f841abd295c324796`) and `Cube.hlsl`
(`ebba3be3493a676928751ff1a1523b2cd51e387e`) are unchanged. These files changed:

| Source | Git blob before | Git blob after |
| --- | --- | --- |
| GpuPipeline.cs | `23bf4a2c53e444ebc7a5fa2682339c9d59a8cf04` | `fcab7833ffb6a504d82062c73c0767f1a0a7c6e1` |
| GpuDevice.cs | `16b4f5b01c10b4a7bd4e43e57f07fde7d29be1f4` | `badeb0ef41bfb19cac7ad72ae61aefae07f291e7` |
| Build-D3D12Shaders.ps1 | `eecc132f3bbc092b768fe3fcf01f6abf9943081f` | `6f9b5c116a944efa5046afb9ae4c29652214f95a` |

- `GpuPipeline.cs` records one new pass for rain. The terrain passes, their state
  and depth are the same.
- `GpuDevice.cs` plans that pass and releases its resources. The pass needs scene
  color output, which the orbital capture does not use.
- `Build-D3D12Shaders.ps1` adds two rain shaders and reuses compiled shaders only
  if every input and output has the same hash. No existing shader changes its
  entry point, profile or defines.
- `Optical.hlsl` changes only code for reduced and layered clouds.

The exact successor identity receives the existing `ReviewedFrameTerrain` profile
and its negative controls. Admission remains restricted to ordinary nonfused,
untextured, unshadowed terrain with the material pipeline disabled and zero
geometry translation. Work bounds, uncertainty handling and the
SceneColor/optical exclusion remain in force. Legacy eligibility is unchanged and
unknown identities remain unsupported.

This source review grants no installed, performance, optical, physical-display or
default-activation qualification. Earlier timings keep their original binary scope.
