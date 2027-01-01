# Image quality

*Settings, Image quality* switches the newest picture effects one by one. All are off by default until their GPU time and
look in the game are approved. **Quality** selects all of them except *Shadows on plants*, *Wet ground* and *Sunlight on the seabed* (High) or none (Standard), and shows Custom for a mixture. The effects
change the picture only: world, collision, saves and sound stay the same.

| Setting | Effect | Shows | Name in `WYU_IMAGE_EFFECTS` |
| --- | --- | --- | --- |
| Shade in corners | Less light from the sky in corners, gaps and at the foot of plants | at once | `ambientShade` |
| Light on plants | Light from sky and ground on plants and stones, and sunlight through leaves. Not in cave worlds | at once | `plantLight` |
| Shadows on plants | Plants and stones stand in the shadow of hills. With *Tree and rock shadows* also in the shadow of each other | at once | `plantShadows` |
| Cloud shadows | Clouds shade the ground, and the light in the shade turns gray and softer with them. Needs *Clouds Layers* in *Sky and hills* | at once | `cloudShadows` |
| Cave lamp and rock | The head lamp loses light with the distance. Cave walls show beds, cracks and veins | at once | `caveLight` |
| Sea waves | Waves with height, and spray where they break at sea, on beaches and on rocks. Without it the sea is a smooth sphere, which costs less | at once | `seaWaves` |
| Sunlight on the seabed | Waves gather sunlight into moving lines on ground up to 8 m deep. Needs *Sea waves* | at once | `seabedLight` |
| Wet ground | Rain makes open ground dark and shiny, with puddles in the hollows of flat ground. Full rain takes 40 seconds to soak it, and it dries within four minutes. Snow does not wet it. Needs *Rain* in *Sky and hills* | at once | `wetGround` |
| Ground textures | Real ground instead of a plain color, see [ground textures](wp15-sunlight.md#ground-textures) | in the next world | `groundTextures` |
| Stone and bark | Rocks, trunks and branches show stone and bark with rounded edges, see [stone and bark](wp16-props.md#stone-and-bark). Stones and dripstones in caves too. Leaves stay plain | in the next world | `stoneBark` |
| Steady fine detail | Anti-aliasing over several frames, against flicker on thin and distant things | in the next world | `steadyDetail` |
| Soft detail change | Grass, plants and stones blend between their far and near model. Ground cover only does with *Steady fine detail*, because the pattern of the blend would flicker on its thin blades. The stones of caves do not | in the next world | `softDetail` |

To compare an effect that shows at once, change it in the pause menu and select **Apply**. The others need the renderer or the models
of a new world.

`WYU_IMAGE_EFFECTS` before the start replaces these settings for every world: `high`, `off`, or names with commas, such as
`ambientShade,seaWaves`. `WYU_GROUND_TEXTURES` still decides about ground textures after it. The effects build on the sunlight, so
`WYU_WP15=off` removes all but the sea waves, *Steady fine detail* and *Soft detail change*. They need the scene color output.

The following names work in `WYU_IMAGE_EFFECTS` only, until their GPU time and look are approved. They are not part of `high`:

| Name | Effect |
| --- | --- |
| `autoExposure` | The picture follows the brightness like an eye. Strong light glows, and skies show no bands |
| `bouncedLight` | Light from the ground around, and darker caves and gorges |
| `rockWalls` | Ribs, ledges and broken faces on the distant walls of mountains |
| `leafOutlines` | Near spruces and broadleaf trees show single leaves and needles, and the light runs softly around their crowns. Needs `stoneBark`, in the next world |
| `hiddenProps` | Plants and stones behind hills are not drawn. The picture stays the same |

## Wet ground

`ReferenceWetGround` derives the wetness from the weather of the last eight minutes, so no save holds it, and a landing after a shower finds
wet ground. Below a roof the ground stays dry within 12 m of the camera, as the [rain map](summit-sea.md) knows it. Further away all ground counts as
open. Where the whole map has a roof, as in a cave, nothing is wet. Plants, stones and buildings stay dry. The engine draws it as
`RenderRain.GroundWet` and describes the picture in its `rain.md`.

## Leaves

The opacity of the vertex colors names leaves for *Light on plants*: 255 is wood or stone and lets no sunlight through, 128
are needles and 0 is a thin leaf of grass, fern, bush or broadleaf tree. Opaque props ignore it otherwise. Trees with maps keep their
own light.

## Cost

*Wet ground* is not part of High until its GPU time is measured. The proposed limit is 0.1 ms in the terrain pass.
*Sunlight on the seabed* joins High once its GPU time is measured.

*Shadows on plants* is not part of High, because finding the plants that cast shadows takes too long in a dense forest. Two checks give the cost of all effects together:

- `dotnet run --project scripts/PlayCheck` with the run `image` takes one picture of the open valley with Standard and one with High,
  and compares the pictures per second. The screen limits that rate, so a pass shows only that High stays fluid.
- The [Summit Sea diagnostics](summit-performance.md) measure the GPU time of a whole frame at 1920 x 1080. Run the same fixture with
  `WYU_IMAGE_EFFECTS=off` and with `high`, and compare the median `frameUs` of the same arm. They need the exact engine package that
  the client uses. One name at a time gives the cost of one effect.
