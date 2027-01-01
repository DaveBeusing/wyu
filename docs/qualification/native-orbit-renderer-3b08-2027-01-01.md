# Restricted ordinary terrain successor with 64 prop models and a faster shadow caster table

Refs #81. Engine source `3b08b3b483dea206667b654fb1532f34736ecfaf`
lets a landscape recipe carve channels and ledges into mountains, lets one prop stream hold
64 models and finds the props that cast shadows in less time. The
[regular producer](https://github.com/DaveBeusing/Groundwork/actions/runs/53176899773)
built exact package `0.1.0-dev.53176899773.1`. Manifest SHA256:
`D332B305D6D27482E72F88195696F569967A78A6DB8860DF861DA570A79C0AB9`.
The [immutable archive](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.53176899773.1-immutable-complete)
contains the twelve original packages, manifest, exact-source license and archive
record.

The selected-source review compares it with the admitted
`fb2bfa4db6ef3bbc569c4da7c52f4edd84835920`. In the two rendering packages these files
changed:

| Source | Git blob before | Git blob after |
| --- | --- | --- |
| D3D12PropCells.cs | `dc8c0be978f217d2ab6ef5b2c606d151a3b1e024` | `183df7cc63309b57440339d11e9f0cc46be3e9ef` |
| PropCellAdmission.Optical.cs | `d3c76771141d1553e15edef453a6510236fcd8f4` | `aa8233ef6c8cfca2880c54b1e26761ab18593320` |
| PropCellAdmission.Packed.cs | `c0b790e753174ce47b9e6d8969a8d3609e6e13b8` | `a545d2c0574512c613bbc29bbcc6977f474a7610` |
| PropCellAdmission.Shadow.cs | `986006204ba0f7d552a7ca54f88f4c0e68d845cb` | `008e09b6589495b95ad9d0a6f5d6086f01031988` |
| PropCellAdmission.ShadowTable.cs | new | `ebe64e7d217b954874091cf678176319f5c7d37b` |
| PropCellAdmission.cs | `64daace0a5e4f68ec4a26cd8deb2a6511418dd05` | `dbfa6e9523eff98ed6cf81d353326617d8e3f400` |
| PropSelectionOrder.cs | `cc816f47f4b8a1ce81348ceacdc2e32435f71491` | `3ccc32bb7f22a3f2f973dbb0201381503971a7d3` |

All of them select props and do not touch the terrain mesh. No shader changed. `Cube.hlsl`,
`GpuOrbitalCapture.cs`, `GpuMeshGeometry.cs`, `GpuPipeline.cs`, `GpuDevice.cs` and
`D3D12VolumeTerrain.cs` are unchanged.

The exact successor identity receives the existing `ReviewedFrameTerrain` profile
and its negative controls. Admission remains restricted to ordinary nonfused,
untextured, unshadowed terrain with the material pipeline disabled and zero
geometry translation. Work bounds, uncertainty handling and the
SceneColor/optical exclusion remain in force. Legacy eligibility is unchanged and
unknown identities remain unsupported.

This source review grants no installed, performance, optical, physical-display or
default-activation qualification. Earlier timings keep their original binary scope.
