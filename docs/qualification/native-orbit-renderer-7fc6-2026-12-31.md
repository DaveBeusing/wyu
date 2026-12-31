# Restricted ordinary terrain successor with one more prepared flight pipeline

Refs #81. Engine source `7fc6c52c383a3a638c4d0917c3ac7467442c98ae`
prepares the cloud pipeline of the flight under reduced clouds too and relocates a
player to any place on the planet. The
[regular producer](https://github.com/DaveBeusing/Groundwork/actions/runs/52860800757)
built exact package `0.1.0-dev.52860800757.1`. Manifest SHA256:
`E779374E5181FC5278E9A414DCFB2064E23D51A15C47497E44BA3E4A788665A6`.
The [immutable archive](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.52860800757.1-immutable-complete)
contains the twelve original packages, manifest, exact-source license and archive
record.

The selected-source review compares it with the admitted
`feb324cbf07e3303d0ee9ef270f5a69b774c9ef3`. One renderer file changed:

| Source | Git blob before | Git blob after |
| --- | --- | --- |
| GpuOpticalVolume.cs | `69ba7f1c19605cfd295bce22b05634e7b33aaa0a` | `dd2bc089e43049f36c7d77f6d30cbb6502b31f53` |

It creates an existing pipeline earlier when a volume sky has reduced clouds. The
orbital capture has no volume sky. Every shader, `GpuOrbitalCapture.cs`,
`GpuMeshGeometry.cs`, `GpuPipeline.cs` and `GpuDevice.cs` are unchanged.

The exact successor identity receives the existing `ReviewedFrameTerrain` profile
and its negative controls. Admission remains restricted to ordinary nonfused,
untextured, unshadowed terrain with the material pipeline disabled and zero
geometry translation. Work bounds, uncertainty handling and the
SceneColor/optical exclusion remain in force. Legacy eligibility is unchanged and
unknown identities remain unsupported.

This source review grants no installed, performance, optical, physical-display or
default-activation qualification. Earlier timings keep their original binary scope.
