# Restricted ordinary terrain successor with wet ground, ambient occlusion and light on plants

Refs #81. Engine source `022b0388134b62b75c75cdfb2508cd762f25a5ee` adds wet ground in
rain, ribs and ledges on steep rock, ambient occlusion, light of sky and ground on
plants, shadows on plants and rocks, and distant ground with its own colors. The
[regular producer](https://github.com/DaveBeusing/Groundwork/actions/runs/53278983089)
built exact package `0.1.0-dev.53278983089.1`. Manifest SHA256:
`5CAA4F8EA6607A26340D1713F6A7EEA215AE0205C876F2116DEBD062C97E3101`.
The [immutable archive](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.53278983089.1-immutable-complete)
contains the twelve original packages, manifest, exact-source license and archive
record.

The selected-source review compares it with the admitted
`bb609e714191dace99af72eba3d483c0829b8076`. In the two rendering packages these files
changed:

| Source | Git blob before | Git blob after |
| --- | --- | --- |
| D3D12DeviceSession.cs | `70aeb4c797cf12c885588b3ef3ee672919039304` | `9f5d802d2a632df345806169e1bfae3b8df9a33b` |
| D3D12RenderOwner.cs | `ce33f0c3f4f6abf46def07259cce8d92d2578189` | `4de6a3169dfc24196d3ec6b6dc4fdc908150fbc4` |
| D3D12TextureHandoff.cs | `95a179e27f3ca983e4428d35b0209aa2f575ccba` | `3d87e28fc420b9fe6449190c52b668c81d92f901` |
| D3D12UserInterface.cs | `e9b6c2c2d07faf57c1bb52cd23578a364a607348` | `72ee91160fcb39c9e9801ab50bd7f7fefbd600a8` |
| D3D12VolumeTerrain.cs | `90d510e91dc0e48af7bad0623142d59b75c82a47` | `a4345aeb11a27260e5aef6579988afd07ae0b360` |
| D3D12VolumeTerrainReuse.cs | `e9055902d8182ce112dd4072dfdd07bcf6bec387` | `3696825a95d6f24e1fea50a064a3573e7c35f553` |
| GpuAmbientOcclusion.cs | new | `3b841b626f24178f89fae359069040fe314d42c5` |
| GpuCloudShadow.cs | `ec8885314d44594373c9e8bf8c9693028c88fd99` | `495a13071f0e09e1ed5a67c8af059532351141df` |
| GpuDevice.cs | `9fa014ab2f3d015d8adf139e6d368c2ece8b6e66` | `54eb8ada3cf4e0b1c98db57ee0cbc5cd280db7a8` |
| GpuOpticalPipelines.cs | `80d2c999d51edc5d1ecf92185e4b0bb1d810843e` | `42a6dea4991ccbb12cfa3e9a1c99d67dd35bd2dd` |
| GpuOpticalTemporalClouds.cs | `2feca62dde3b2a6b3dfa1fb231598500c5773f95` | `18211200ae7e27b1328a46a5756a48e15844e54f` |
| GpuPassPlan.cs | `005ee2c6ff6410b11a62504b7b4c574dfc1e97e5` | `2baad4416cf0fca2102c2311ace997753e4118b2` |
| GpuPipeline.cs | `4f04c6b583e606b92b951e56543dfe1867667fd4` | `d344f936348ebaca4b03ce2d9b63e752384f3a04` |
| GpuPropFade.cs | `e1cb8d173000883e90afac8fba979503bd8e044a` | `94ce3f5a524a49c3a5b53b55f00b0f563ea36588` |
| GpuPropMaterialSet.cs | `bb86562aefa6dcee5e85d68d1fd4567806910422` | `377c92c5d64c51ae02ef2e37b7a1514ee0462fc2` |
| GpuPropShadowReceiver.cs | new | `b8be07920793e629c542016215cd80850cc5a41a` |
| GpuProps.cs | `db419065aecf2dfd53ae48f821bd918ce7b6d08f` | `2d3c564083d31632a60d3b7fc58ee7395e8739bf` |
| GpuResourceObservations.cs | `267a0b84c51fe37f14c94d4f20ba655f96d884f9` | `731d35e976c67e7186d0c45d95ec09e3d50ad8ba` |
| GpuSceneOutput.cs | `1a221935ba21a83079b3c7f65f2d76a0d2038ab3` | `c678db7490f2b5e24b6a952906866c2133972f80` |
| GpuShadows.cs | `30cd571ff8be257bb4660d8367e7d6a73a577f19` | `417b1dc0ea1e7d2df2f8098e5a5cf0a5a5587d76` |
| GpuSnowGround.cs | `5f6554f7726d425fabdaad51ac26791b03b81719` | `0a23c822d50cbd9590d011ae6039f2a0e1a94fa5` |
| GpuTerrainTiming.cs | `ddbff9ec5cd4465e34ce650cc7e176ce0956cced` | `2d9d08014f97aef0f6dd4d60b23f5495a6fdd995` |
| Groundwork.Rendering.D3D12.csproj | `3c20d2ca4294d7b4513fec4040d4e39710e122d4` | `c8a72b6c46002d279e2c4967770a3f8917ff1220` |
| InterfaceSchedule.cs | `df415a0df47b4a43a759715c91e5f26136544ab6` | `ae582c5390c769d395ef1277c329ef2cd1891aef` |
| AmbientOcclusion.hlsl | new | `cfdf3a375642a3b84aa5e75d8ff010d21e23a028` |
| Cube.hlsl | `e5b39a09987976fa6fbd8c8a5826828e1b7daaae` | `f8a91c3355494c90bffa816cc6899b87c20c3297` |
| DirectBrdf.hlsli | `650cf9493fe9f05468d5f709c505720aeb4c486e` | `788b4761621fd1e1c20c12506dcc1a9a573919d0` |
| Optical.hlsl | `48bec1e5715622ead15b3d8e35b68e61cf70e68b` | `b9f3719f0ab5352094238062643ac11fe2978b43` |
| PropsMaterial.hlsli | `8e92017ed4d060906d4f5692c7538ee5e7cc173b` | `8878fd514b544f5051481a8070b9823c561477e0` |
| Sky.hlsl | `cf141e1e29d0186ebe84ddfa64bab64c60b1219c` | `bcd0deab7676b1a8ac9a9c936c16221dffd24145` |
| SnowGround.hlsli | `102666d4c1a06eb84b862345c6e4fb9e9a711ccb` | `00aafff99cbf9d67c67d4054399b6dec44f3ba62` |
| TemporalClouds.hlsli | `02a9a51460e700e342ae79c7ccf0abc5ed4cd29c` | `e86e8c6d4c7309f81634c25328be539db202f648` |
| TerrainCliffs.hlsli | new | `1128f724e3523ffd686decaa08c73b23142e4a8a` |
| TerrainGrain.hlsli | `b9329cb35ea80bc8830a5f0cdbc8fa5d070b0981` | `90bd874378c92c1a383ec2163a59989ffc0666c8` |
| WetGround.hlsli | new | `563f92738f8500f7365a94bc967caf023639e3d7` |
| AmbientOcclusion.cs | new | `73283723419d3bf6ac19c27dbca473f9732f793d` |
| Groundwork.Rendering.csproj | `3bbf434b035841a8351dd948cab7bfc8c9216b06` | `17a98b33e931c458ef7cfd0c39259c04c6838565` |
| BumpLight.cs | new | `5c09d765cd87c038edbfc19415f1bc714dae61d3` |
| PbrMaterialDescriptor.cs | `64918a98bf3dad175a413674ba7cd5b7b4de72bb` | `8b5fe94f087616120f6102f969551d0ddcc22cd5` |
| NearLight.cs | new | `99f7f2dfab112765993e52cc54fa8d822190d833` |
| RenderPlanValidator.Resources.cs | `e49920b00f67ee3bb9cdccea23568f7cb5585abe` | `de8a3830dfe361ac7e0fd348859c61ba946bf469` |
| RenderResourceDescriptor.cs | `a480c9e7b6162562cee09ac84c25b8029d98e6f3` | `eca0f891f3f1223ae8df65ff20a37b28300d20c9` |
| PropSkyLight.cs | new | `c5c6d88d566a676f17e6b4619c40812668354ef2` |
| RenderAmbientOcclusion.cs | new | `c7ef1a1580904e429093230031613deb4d29a316` |
| RenderCloudShadows.cs | `fdaebbb5546d4e216a69b4a215852e007c7f6c07` | `78ddad81ead08cddb806599c9a3426dae327c5dc` |
| RenderFrame.cs | `13b098d6988331f9ec655ce64fe72d7479c8a2bd` | `0034396fda7c4a43eac14e1fac77c701cac7a854` |
| RenderRain.cs | `b0b6ab96e1fb06d54c27bac9d84eb6d5c8ffd2c4` | `0f6c9d4da222a26bab76fd02f0eaa92a0cdaea5d` |
| SceneReflection.cs | new | `cf76dd8ecdd9ce173ee770b18fc74ade527e9ba8` |
| CookedTexture.cs | `7beafc60810b336aa6494287945f0922a2b2a811` | `300258fa7e3f75c2e3fcd0d0d3e2bc96a1239fba` |
| TextureCooker.cs | `e5df67e9635817ef4384112080fa1ff2ab3b2c1e` | `32cff15a771f8e0f5b8363b56ba3a64b21c0875e` |
| TextureLostSlopes.cs | new | `e618305bbf18d37a6ffe534b1b2a848fb0d33c06` |
| WetGround.cs | new | `ed184c68fbf1d4c6de61f16b9fd3ab7932c67c66` |

`GpuOrbitalCapture.cs` and `GpuMeshGeometry.cs` are unchanged. The other files of the
terrain path changed as follows:

- `Cube.hlsl`, `TerrainCliffs.hlsli` and `TerrainGrain.hlsli`: the vertex shaders are
  unchanged, so positions and depth are too. The pixel shader for terrain without a
  material can make the ground wet. Without `GroundWet` the weight is zero and both
  branches are skipped. Ribs and ledges on steep ground have a route number of their
  own. Without them the grain gets the same origin and footprint as before. The other
  changes are in the branch for props.
- `GpuSnowGround.cs` and `SnowGround.hlsli`: the ground constants gain three values for
  wet ground at their end. They are written for snow or wet ground only.
- `GpuShadows.cs`: the depth range of the maps gets longer for props that receive
  shadows. Without that request the added length is zero.
- `GpuPipeline.cs`, `GpuDevice.cs` and `GpuPassPlan.cs`: ambient occlusion and the
  shadow pipeline for props exist only on request. With ribs and ledges the constants
  carry the whole origin and the ground radius in lanes that were unused, and the tint
  stays as it was without. A frame without them keeps its passes.
- `D3D12VolumeTerrain.cs`: it hands the new requests on. A mesh of distant ground can
  carry its own colors. Camera and the conversion of vertices stay the same.

The exact successor identity receives the existing `ReviewedFrameTerrain` profile
and its negative controls. Admission remains restricted to ordinary nonfused,
untextured, unshadowed terrain with the material pipeline disabled and zero
geometry translation. Work bounds, uncertainty handling and the
SceneColor/optical exclusion remain in force. Legacy eligibility is unchanged and
unknown identities remain unsupported.

This source review grants no installed, performance, optical, physical-display or
default-activation qualification. Earlier timings keep their original binary scope.
