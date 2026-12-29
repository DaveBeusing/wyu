# Restricted ordinary terrain successor with natural clouds

Refs #114 and #81. Engine source `2389193bbc98de824a7c5f14a10689707fe74b9f`
changes the shape and light of the opt-in cloud layers, skips empty aurora steps
and halves fog steps with them, and keeps the opt-in foreground sky among props
and while they load.
The [regular producer](https://github.com/DaveBeusing/Groundwork/actions/runs/52481456686)
built exact package `0.1.0-dev.52481456686.1`. Manifest SHA256:
`B59DAC15B55B6BABBB34A712DF6AE6B41D14CCAF828AE4ECD5543B8A49B9F1E4`.
The [immutable archive](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.52481456686.1-immutable-complete)
contains the twelve original packages, manifest, exact-source license and archive
record.

The selected-source review compares it with the admitted
`91e13e9cbac2fef8962d209f4d1bf0cf0c5f8019`:

| Source | Git blob in both commits |
| --- | --- |
| Cube.hlsl | `14e3753d59b87abadb63a14d74bd55ae1b2507dd` |
| GpuMeshGeometry.cs | `580e24a97f3b4ff915714fe0e380d240448d0927` |
| GpuOrbitalCapture.cs | `eb44af756022e968992cdc23127bef53e7e2e418` |
| GpuPipeline.cs | `7650e73d45e2c52998f2d994532ba9f18fa8bc04` |
| Build-D3D12Shaders.ps1 | `baf9cb22a06ba9be04f41dbf769b1218c61a07a9` |

- The changed shaders are sky pixel shader includes: `CloudLayers.hlsli`,
  `ReducedClouds.hlsli` and `GroundFog.hlsli`. `Optical.hlsl` gains a comment.
- `GpuOpticalVolumeAdmission.cs`, `GpuOpticalVolumeForeground.cs` and the prop
  bounds change when the opt-in foreground composite is admitted. It may record a
  frame a second time when props change. The complete-scene proof is unchanged.
- `GpuReadback.cs` waits longer for software adapters only.

The exact successor identity receives the existing `ReviewedFrameTerrain` profile
and its negative controls. Admission remains restricted to ordinary nonfused,
untextured, unshadowed terrain with the material pipeline disabled and zero
geometry translation. Work bounds, uncertainty handling and the
SceneColor/optical exclusion remain in force. Legacy eligibility is unchanged and
unknown identities remain unsupported.

This source review grants no installed, performance, optical, physical-display or
default-activation qualification. Earlier timings keep their original binary scope.
