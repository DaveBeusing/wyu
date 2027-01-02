# Repeatable scene views

Refs #67, #79, #80, #81 and #82. Each view starts the game with a fixed seed, start place, clock, camera and set of options:

```powershell
WorldsYetUnseen.Client.exe --scene-view valley-dawn
```

Without a valid name the program lists all views and exits.

| View | Shows | Seed | Tick | Yaw / pitch (rad) |
| --- | --- | ---: | ---: | --- |
| `banner` | open lowland towards the low evening sun, trees, clouds and fog | 478 | 17,000 | -1.57 / 0.02 |
| `detail` | plants and ground at close range | 478 | 12,000 | -1.57 / -0.50 |
| `relief` | strongest nearby relief behind lower ground, morning light | 43 | 3,000 | -2.75 / -0.05 |
| `open-valley` | open valley with several ridges behind it, low morning sun on the right | 18 | 900 | 1.05 / -0.05 |
| `open-valley-shadows` | same place and camera with shadows of trees and rocks | 18 | 900 | 1.05 / -0.05 |
| `valley-morning` | same place and camera with a sun 24 degrees high | 18 | 2,200 | 1.05 / -0.05 |
| `valley-morning-shadows` | the same with shadows of trees and rocks | 18 | 2,200 | 1.05 / -0.05 |
| `ridge-layers` | ridges behind each other up to the horizon, same world | 18 | 900 | 0.21 / -0.05 |
| `valley-dawn` | moist lowland at sunrise, dense mist | 33 | 36,000 | 1.57 / 0.05 |
| `valley-noon` | same place and camera at noon | 33 | 9,000 | 1.57 / 0.05 |
| `dry-dawn` | dry steppe at sunrise, little mist | 30 | 36,000 | 1.57 / 0.05 |
| `clouds-fair` | separate cumulus clouds | 486 | 48,000 | 0 / 0.45 |
| `clouds-overcast` | closed stratus deck | 351 | 9,000 | 0 / 0.45 |
| `clouds-storm` | cumulonimbus with a dark base | 704 | 9,000 | 0 / 0.45 |
| `layers-fair` | separate cumulus below thin cirrus | 486 | 48,000 | 0 / 0.45 |
| `layers-rain` | closed rain deck | 351 | 9,000 | 0 / 0.45 |
| `layers-storm` | cumulonimbus with anvils | 704 | 9,000 | 0 / 0.45 |
| `rain-shower` | ordinary rain by day | 351 | 80,280 | 0 / 0.05 |
| `rain-storm` | heavy rain of the thunderstorm in `layers-storm` | 704 | 9,000 | 0 / 0.05 |
| `sky-noon` | sky at noon, no clouds or aurora | 42 | 9,000 | 2.92 / 0.60 |
| `sky-dusk` | same camera, sun 8 degrees below the horizon | 42 | 18,800 | 2.92 / 0.60 |
| `sky-night` | same camera at midnight | 42 | 27,000 | 2.92 / 0.60 |
| `aurora-warning` | first warning night, clear sky | 162 | 1,035,000 | 0 / 0.80 |
| `aurora-warning-overcast` | first warning night, closed cloud deck | 180 | 1,035,000 | 0 / 0.80 |

`banner`, `detail` and `relief` are the three viewpoints for #67. `open-valley` and `ridge-layers` add the ridge layers.
They use `--preview-distant-terrain` and stand 110 m apart in one world, so a player can walk from one to the other.
`open-valley-shadows` differs from `open-valley` only by `--preview-prop-shadows`, and `valley-morning-shadows` from
`valley-morning` in the same way. The play check `shadows` compares the later pair with `WYU_GROUND_COVER=off`, because
grass and ground cover receive no shadows and hide the ground in the steppe.
The exact options of each view are in `src/WorldsYetUnseen.Client/SceneView.cs`.

The three `layers-` views use the places and cameras of the `clouds-` views with `--preview-cloud-layers`. A flight to
orbit from there passes through the clouds.

The two `rain-` views add `--preview-rain`. Their showers last about 20 seconds, so take a picture early.

- The clock runs on from the given tick. Take a picture soon after the start; the light changes visibly within half a minute.
- Every start creates a new free test world under `%LOCALAPPDATA%\WorldsYetUnseen\SceneViews`. Other saves are never opened. The folder can be deleted at any time.
- The usual controls work, including F2 and F3. For a comparison, change one setting, for example `WYU_SCENE_COLOR` or `WYU_NIGHT_SKY_CATALOGUE`, and start the same view again.
- Clouds, aurora and fog still need the renderer's admission. The status line on screen says whether they are drawn.

`--volume-aurora-contract-proof` checks without a GPU that each view has the promised weather, light and aurora phase at
the first start candidate. The game confirms the start place against its collision and may choose the next candidate.

## Distant terrain opt-in

`--volume-aurora --preview-distant-terrain` draws the hills around the terrain box up to 400 m from its centre.
During takeoff and landing they reach 800 m, so the horizon keeps its place when the view changes between terrain and globe.
It works with the other preview options and is off by default. The scene views `open-valley` and `ridge-layers` use it.

The hills are a coarse picture of the generated land. They have no collision, and terrain shadows still end at 64 m.
In flight the globe shows the same hills up to 800 m around the landing pad, so the horizon stays in place when the view changes.
Trees stand on them up to 400 m and rocks up to 192 m, thinner with distance ([details](wp16-props.md#props-on-distant-terrain)). Caves, digging and buildings outside the box do not appear in them. Saves do not change.

```powershell
WorldsYetUnseen.Client.exe --volume-aurora --free-test-world --preview-distant-terrain
```

## Limits

The ridge layers in `open-valley` and `ridge-layers` come from the coarse distant hills. Without distant terrain the ground
view draws a box of 128 m around the player and ends at 150 m. In a CPU scan of 1,500 seeds, the best start place showed on
average one ridge line inside that range. The gameplay tests check the ridges, start, takeoff pads and the walk between both
places from generated terrain and published collision. They do not see trees, which can stand in the line of sight.

Cirrus leads only over dry highland. No start place among those seeds lies in highland, so there is no cirrus view.
