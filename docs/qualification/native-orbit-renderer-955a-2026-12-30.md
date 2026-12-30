# Restricted ordinary terrain successor with prop fading and a limited scene extent

Refs #81 and #44. Engine source `955a0f03bc775fc79b7ab62d34c8093ac472bbf0`
fades props in and out, limits the scene extent of large windows, keeps the sky
while prop materials load and uploads only changed terrain. The
[regular producer](https://github.com/DaveBeusing/Groundwork/actions/runs/52796137520)
built exact package `0.1.0-dev.52796137520.1`. Manifest SHA256:
`0BEEFF030671D7EDD6DB07FD680ABA19B4B37DDD07ED320422CE45937C987CE2`.
The [immutable archive](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.52796137520.1-immutable-complete)
contains the twelve original packages, manifest, exact-source license and archive
record.

The selected-source review compares it with the admitted
`ae59ebea5839e0156029128ab76f5da78dd68a62`. `GpuOrbitalCapture.cs` is unchanged
(`eb44af756022e968992cdc23127bef53e7e2e418`). These files changed:

| Source | Git blob before | Git blob after |
| --- | --- | --- |
| GpuMeshGeometry.cs | `580e24a97f3b4ff915714fe0e380d240448d0927` | `f0e461f4529ae6465c806f0f841abd295c324796` |
| Cube.hlsl | `8b92c4b7a2ead24c6de59aae7ab5c8c65ea0efdd` | `ebba3be3493a676928751ff1a1523b2cd51e387e` |
| GpuPipeline.cs | `b15aec35f09b0f8170be1d5e5e64790262219182` | `23bf4a2c53e444ebc7a5fa2682339c9d59a8cf04` |
| Build-D3D12Shaders.ps1 | `18eaf4b73765429a220e763f12c71c0a2c5774c4` | `eecc132f3bbc092b768fe3fcf01f6abf9943081f` |

- `GpuMeshGeometry.cs` lets volume terrain draw from several buffers. Orbital
  terrain still has one buffer. Its vertices, indices, bounds, clip error, culling
  and draw arguments come from the same expressions.
- `Cube.hlsl` adds code only inside `PROP_FADE`. No terrain shader defines it.
- `GpuPipeline.cs` selects the pixel shader of fading props and can record the
  creation time of a pipeline. Terrain state and depth are the same.
- `Build-D3D12Shaders.ps1` adds three prop shaders and compiles in parallel. No
  existing shader changes its entry point, profile or defines.
- `GpuDevice.cs` can use a smaller scene extent. It needs scene color output, which
  the orbital capture does not use.
- `CloudLayers.hlsli`, `Optical.hlsl` and `SceneOutput.hlsl` change clouds and the
  output pass only.

The exact successor identity receives the existing `ReviewedFrameTerrain` profile
and its negative controls. Admission remains restricted to ordinary nonfused,
untextured, unshadowed terrain with the material pipeline disabled and zero
geometry translation. Work bounds, uncertainty handling and the
SceneColor/optical exclusion remain in force. Legacy eligibility is unchanged and
unknown identities remain unsupported.

This source review grants no installed, performance, optical, physical-display or
default-activation qualification. Earlier timings keep their original binary scope.
