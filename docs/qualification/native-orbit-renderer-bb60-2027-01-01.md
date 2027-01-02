# Restricted ordinary terrain successor with a user interface pass, sea waves, cloud shadows and a lamp

Refs #81. Engine source `bb609e714191dace99af72eba3d483c0829b8076`
adds a user interface pass with fonts, waves and foam on the sea, shade of clouds on ground
and water, a lamp at the eye, rock structure, blending of prop meshes, ground to the horizon
and stars that come out later at dusk. The
[regular producer](https://github.com/DaveBeusing/Groundwork/actions/runs/53213892804)
built exact package `0.1.0-dev.53213892804.1`. Manifest SHA256:
`E6575F6FC96C1C528FE828698C43F7BAC8613984442DDC87C767B793D92445BB`.
The [immutable archive](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.53213892804.1-immutable-complete)
contains the twelve original packages, manifest, exact-source license and archive
record.

The selected-source review compares it with the admitted
`3b08b3b483dea206667b654fb1532f34736ecfaf`. In the two rendering packages these files
changed:

| Source | Git blob before | Git blob after |
| --- | --- | --- |
| CloudShadowConstants.cs | new | `ee7265cdef65d81837c592c9fea05abad84fa509` |
| D3D12DeviceSession.cs | `3afa56124d33eb2b607cf155e89ed45897fd12ac` | `70aeb4c797cf12c885588b3ef3ee672919039304` |
| D3D12MaterialReadback.cs | `b41febfa00b08b20b0a316236560a9eb84c56c25` | `ed3dc67079f52c547e849a062b568aa6f496cef3` |
| D3D12PropCells.cs | `183df7cc63309b57440339d11e9f0cc46be3e9ef` | `cf70595f6e7fd839ad033ee17ce1ad4312d848c9` |
| D3D12RenderOwner.cs | `2ffb03e4ba6f6099f6dadf276b98133c79d4b216` | `ce33f0c3f4f6abf46def07259cce8d92d2578189` |
| D3D12Renderer.cs | `8a136372b2952c714410544ba511e4db028372fa` | `8da284ca20ac2257dc899e57e12bdf633523b0c8` |
| D3D12ResourceDiagnostics.cs | `750cc4321e31624ed377704ba0279fe9590350ff` | `ce5a2a5d14f66b7f4c0e5cd871dabf6cc90438d9` |
| D3D12UserInterface.cs | new | `e9b6c2c2d07faf57c1bb52cd23578a364a607348` |
| D3D12VolumeTerrain.cs | `e2fc1cf5d6c68893096698ef1b064913f23412a5` | `90d510e91dc0e48af7bad0623142d59b75c82a47` |
| GpuCloudShadow.cs | new | `ec8885314d44594373c9e8bf8c9693028c88fd99` |
| GpuDevice.cs | `fc9f5b62189667854bc87b3f20d8d0032810e5d7` | `9fa014ab2f3d015d8adf139e6d368c2ece8b6e66` |
| GpuOpticalCloudNoise.cs | `9651d0c402245033682eb243725355beccf86f9a` | `b44897cbf09e01e2be8d54a66af8762f7f6a409e` |
| GpuOpticalVolume.cs | `dd2bc089e43049f36c7d77f6d30cbb6502b31f53` | `f248760f9aff8cf083d2be60012b25271408c60a` |
| GpuOpticalVolumeForegroundExtras.cs | `df0bb01fb43ce8df16bee20fa903259978cf2c82` | `a3368be63560e4838ba65abc2ded68d1fe2974a3` |
| GpuPassPlan.cs | `326eef25cc376382ff4f35fc98b43582f42c5c66` | `005ee2c6ff6410b11a62504b7b4c574dfc1e97e5` |
| GpuPipeline.cs | `5ac505cf3026a2bc86e65dbd0b3472a2a0108d24` | `4f04c6b583e606b92b951e56543dfe1867667fd4` |
| GpuPropFade.cs | `99643cbe653f2f5cf287d09c1065a23bba980851` | `e1cb8d173000883e90afac8fba979503bd8e044a` |
| GpuPropMaterialPipeline.cs | `4352a5e52b8b0018c744e5bbfb03c5a5fe55ebd0` | `8023ef61df0c6658ee3be503d33695c0c6b98946` |
| GpuPropShadows.cs | `bafa35168dee4a499559818496c7e49e4fb1f000` | `b89a72492629e133fb4f3f1cfbdb9df9d2c5c47f` |
| GpuProps.cs | `b8b5953356428581802fa4100bdea922b22ce602` | `db419065aecf2dfd53ae48f821bd918ce7b6d08f` |
| GpuReadback.cs | `ffa8ffb8d8dfaee09b7724653ca644381eb52ac0` | `5fe57bacb3218be896aaf0ed4356c62af5e9074a` |
| GpuSceneOutput.cs | `d13055d686a7e1b74ad3ecebedad6597c4de4e4b` | `1a221935ba21a83079b3c7f65f2d76a0d2038ab3` |
| GpuSnowGround.cs | `6baf65ffad19a40b71e67056e65e46ee02ed5a16` | `5f6554f7726d425fabdaad51ac26791b03b81719` |
| GpuTerrainAtlasSky.cs | `d17458812c4c446a51fd6250339b00c68c7b3634` | `a98521668bdc9dbf53693c7548716d4b29fad52f` |
| GpuTerrainTiming.cs | `701698bdf458f545f5042f52d48b9ac9b9b76eb1` | `ddbff9ec5cd4465e34ce650cc7e176ce0956cced` |
| GpuUserInterface.cs | new | `d1e3355fee1e51e3d552ad12aa8c1fb5e5f1eb6c` |
| GpuWater.cs | `55065bda81c2d19bee81a66bd1ed55e629a2d82f` | `0a1eab1cc9cb4978c17514f1079e45a239518aff` |
| Groundwork.Rendering.D3D12.csproj | `c4794f4e274a2ac7dbb6b119f595f9e7d05aeca0` | `3c20d2ca4294d7b4513fec4040d4e39710e122d4` |
| InterfaceSchedule.cs | new | `df415a0df47b4a43a759715c91e5f26136544ab6` |
| CloudShadow.hlsl | new | `157ab1f5d47e8f4ae34dc13a47540d3c8c6e44c5` |
| CloudShadow.hlsli | new | `692564c64cde149e51ed157db8272358f8a2f71f` |
| Cube.hlsl | `5b2977cb8901483bcd0f3957b0b0ed2934ebb7ad` | `e5b39a09987976fa6fbd8c8a5826828e1b7daaae` |
| GroundFog.hlsli | `1aa197e1d3d690db2578c7a8bc4a8b284dfd6b0e` | `ac9a9a38f9a7dd2aad0e05f5259c9fb1388f1b88` |
| Interface.hlsl | new | `0882f7e9201a038e991c4ead046da007f41f0b90` |
| Optical.hlsl | `8c30a15180ae87199e1b75a77a2fcacb932fd256` | `48bec1e5715622ead15b3d8e35b68e61cf70e68b` |
| PropFade.hlsli | `95727672424f6df3b26cff2874d0fc4a8fae0fc3` | `c6df192645e654d88d06aa9e5cba02737a75b983` |
| PropShadow.hlsl | `16a1a963f7132b3212d2fc36018dbbdc7d3dea64` | `edf957e2a4c7c55626a81170d5415c3d18c9bb8f` |
| PropsMaterial.hlsli | `7d9a68551b2a9ebc11321881291d61edc4d17bef` | `8e92017ed4d060906d4f5692c7538ee5e7cc173b` |
| Sky.hlsl | `16201245ec341a37d391cb9f3a1e8118af3f4c79` | `cf141e1e29d0186ebe84ddfa64bab64c60b1219c` |
| SkyScatteringAtlas.hlsl | `1fb8234a5ccaea463aa975d43255c94c7b162e6c` | `083ccb1e32a5cb52b37401c08e79e2918a364d68` |
| TerrainGrain.hlsli | `3037192c9d030d56802fb752fac1cfcd4009cf4c` | `b9329cb35ea80bc8830a5f0cdbc8fa5d070b0981` |
| TerrainRock.hlsli | new | `5c8fe9e7fa6b95b377874d8e304e8990c4e873ec` |
| VolumeForeground.hlsli | `11b1b18858c080613646117c6c267da12da5bafc` | `bc8bd6b1f2cabb3e6778dc77740d3d786de60961` |
| Water.hlsl | `8155a39d5b6f0943af26e4392baf9ec5c5fed7af` | `86cec59b8355b0380b096567c0ba2a4556769e9a` |
| Groundwork.Rendering.csproj | `7963feeccb6a16208afa0685ab7865c6d0a68148` | `3bbf434b035841a8351dd948cab7bfc8c9216b06` |
| CloudLayerField.cs | `ae4ad20acaf24b4e40dd0552627c8f51e3aaccb2` | `ef7e42f89d604bdf5538a790fd69d05d18d0ad19` |
| PropCellAdmission.Blend.cs | new | `b84e136272541f3b630651357733f95622530ba6` |
| PropCellAdmission.Fade.cs | `3ce2b0752dfce88d81a1b7cbbbbcb51a7e7b8b7a` | `16facb281a8ebecd057b8da82e9a48bc52134c7c` |
| PropCellAdmission.Packed.cs | `a545d2c0574512c613bbc29bbcc6977f474a7610` | `8da2982c88daf734758ab023b627bcf44042bc57` |
| PropCellAdmission.Shadow.cs | `008e09b6589495b95ad9d0a6f5d6086f01031988` | `5c1c4eb7958d7d97cb5414dd5b6351dbef2b2039` |
| PropCellAdmission.ShadowTable.cs | `ebe64e7d217b954874091cf678176319f5c7d37b` | `17870241ae7028931895e722435a3a56d54a30ab` |
| PropCellAdmission.cs | `dbfa6e9523eff98ed6cf81d353326617d8e3f400` | `c725bf7243cc720aa8ece2ec63c462f4f2728c62` |
| PropSelectionOrder.cs | `3ccc32bb7f22a3f2f973dbb0201381503971a7d3` | `4e695899013eb16b475abda2914dea6c5208cac1` |
| RenderCloudShadows.cs | new | `fdaebbb5546d4e216a69b4a215852e007c7f6c07` |
| RenderFrame.cs | `8c2aed5813efd7afb2a9bf967122e57259e69403` | `13b098d6988331f9ec655ce64fe72d7479c8a2bd` |
| RenderSunlight.cs | `a41ac2a290dcc82b690e78107c663100127ec973` | `440ec666f4646e08dba7fb347e072976f915b368` |
| RenderWater.cs | `3827df8473c56c0d2c05b57f5d24575a5ce79b64` | `19af16f9a7e3fa4ca182fd1895a4bb1e44e51bd7` |
| InterfaceArt.cs | new | `d634048dca2aeac375f205865859fdccb332a9f2` |
| InterfaceAtlas.cs | new | `4a8c5a802429fe562f334e56d9360303d43a6f7c` |
| InterfaceFont.cs | new | `e4d5850a41753e05456dfd109633971ae70908ce` |
| InterfaceList.cs | new | `4af33c3932f38e2423659d7f0844e5a13be9b1bf` |
| InterfaceQuad.cs | new | `584a1f733fe8a7d9272c5f37dd1f046d13e6a15f` |
| InterfaceRasterizer.cs | new | `9b1ffa021bd68a8058238959de478c2321e2ed21` |
| InterfaceText.cs | new | `cae19edba78739ee599f612bf8278254112407a8` |
| WaterSurface.cs | `358cf7c64b261c50cb45b514acfe268712533690` | `6fcb80cc9afe96a9b71a78e8ef9e9a515fc1aa3b` |

`GpuOrbitalCapture.cs` and `GpuMeshGeometry.cs` are unchanged. The other files of the
terrain path changed as follows:

- `Cube.hlsl`: the vertex shaders for terrain are unchanged, so positions and depth are too.
  The pixel shaders multiply the sunlight with the shade of clouds. Without `CloudShadows`
  its constants read as zero and the factor is exactly one. The light lane also carries the
  range of a lamp and the rock structure. Without them it holds the value of before, so
  terrain without grain keeps its light. Terrain grain has a new pattern.
- `GpuPipeline.cs` and `GpuSnowGround.cs`: the ground table gains two descriptors for the
  cloud shadow, which are null without a request. A cloud shadow map and a user interface
  are recorded only on request.
- `GpuDevice.cs` and `GpuPassPlan.cs`: a frame with a user interface is marked as an
  unsupported composition for orbital capture and its image is not reused. A frame without
  one keeps its passes.
- `D3D12VolumeTerrain.cs`: it hands the cloud shadow, the lamp and the rock structure on. With
  ground to the horizon the optical composite reads the stored depth. Camera and vertices
  stay the same.

The exact successor identity receives the existing `ReviewedFrameTerrain` profile
and its negative controls. Admission remains restricted to ordinary nonfused,
untextured, unshadowed terrain with the material pipeline disabled and zero
geometry translation. Work bounds, uncertainty handling and the
SceneColor/optical exclusion remain in force. Legacy eligibility is unchanged and
unknown identities remain unsupported.

This source review grants no installed, performance, optical, physical-display or
default-activation qualification. Earlier timings keep their original binary scope.
