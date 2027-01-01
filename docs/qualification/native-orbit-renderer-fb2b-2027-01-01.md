# Restricted ordinary terrain successor with steady shadow edges and a held terrain image

Refs #81. Engine source `fb2bfa4db6ef3bbc569c4da7c52f4edd84835920`
keeps shadow edges steady while the sun moves, can hold the last terrain image across a
view change, keeps dry beaches above the water around the near window and makes reduced
clouds, water under closed ice and the staging of props cheaper. The
[regular producer](https://github.com/DaveBeusing/Groundwork/actions/runs/53152335545)
built exact package `0.1.0-dev.53152335545.1`. Manifest SHA256:
`076CE4BF6E727AECB58AE2AD6AB18A3925A03C9B563A23FE2E850232D831465B`.
The [immutable archive](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.53152335545.1-immutable-complete)
contains the twelve original packages, manifest, exact-source license and archive
record.

The selected-source review compares it with the admitted
`376242bc3114511d55a70f1328cbb999f780d5b3`. In the two rendering packages these files
changed:

| Source | Git blob before | Git blob after |
| --- | --- | --- |
| D3D12PropCells.cs | `58357f3dc0b6661b1f99ca2280deab403cf7cf29` | `dc8c0be978f217d2ab6ef5b2c606d151a3b1e024` |
| D3D12TextureOwner.cs | `577f2acbb87b8d158a145746546fe5455ff03157` | `a6af703223161efe2d584979f5f8cc819da85ac9` |
| D3D12VolumeTerrain.cs | `6fe160b4e5e28cd2c8ebbb8f545c4f7518979cce` | `e2fc1cf5d6c68893096698ef1b064913f23412a5` |
| ShadowCascade.cs | `b3818109d378c745ded52227dc319b8986d327c9` | `e8574510492ea81abf780c4e691e445ece2c70f4` |
| Optical.hlsl | `1af07d3ccfb6a5a2b026997615224c4672398ae5` | `8c30a15180ae87199e1b75a77a2fcacb932fd256` |
| ReducedClouds.hlsli | `043b19a9ed1dff79c0108111cf1f4750d86035db` | `265c4d7b927f8ce36bdef04b4f4dd1b0ddb53243` |
| Water.hlsl | `d77570ab40a6caf8a8e8902432516ae4d7fc31a8` | `8155a39d5b6f0943af26e4392baf9ec5c5fed7af` |
| PropCellAdmission.cs | `5c63d3e761245551e3f020d6fee116be1993117a` | `64daace0a5e4f68ec4a26cd8deb2a6511418dd05` |

The capture admits no water, no optical composition and no shadowed draw path, so the
changed shaders and `ShadowCascade.cs` cannot reach it. The prop files only find a free
slot with fewer comparisons and do not touch the terrain mesh. `D3D12VolumeTerrain.cs` and
`D3D12TextureOwner.cs` change a frame only after the host requests a held terrain image,
and WYU does not request one yet. `Cube.hlsl`, `GpuOrbitalCapture.cs`,
`GpuMeshGeometry.cs`, `GpuPipeline.cs` and `GpuDevice.cs` are unchanged.

The exact successor identity receives the existing `ReviewedFrameTerrain` profile
and its negative controls. Admission remains restricted to ordinary nonfused,
untextured, unshadowed terrain with the material pipeline disabled and zero
geometry translation. Work bounds, uncertainty handling and the
SceneColor/optical exclusion remain in force. Legacy eligibility is unchanged and
unknown identities remain unsupported.

This source review grants no installed, performance, optical, physical-display or
default-activation qualification. Earlier timings keep their original binary scope.
