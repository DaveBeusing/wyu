# WP16 Far Horizon props

Far Horizon displays instanced rocks, scree, grass and trees. Set the environment variable `WYU_WP16=off` before launch to disable them.

Placement recipe 1 keys candidates by seed, signed dominant planet face, half-open 8 m cells and candidate ordinal. One bounded placement task reserves up to 128 nearby cells and eight candidates per cell, in distance order. It samples the published terrain lease for height and slope, reuses the existing biome rules, and settles its reservations after releasing the lease. Placement work issues no terrain requests. Prop residency is regenerated from committed terrain on load. A near renderer receives a fresh stream after a renderer handoff.

After the return from orbit, the finished placement appears in 12 waves at 60 ms intervals, nearest cells first, so it is complete after 0.66 s. After a long frame, all missed waves appear together. A later publication during the same landing continues the sequence. Every other placement, such as loading a world, walking or editing, still appears as soon as it is sampled.

New plants, rocks and scree fade in over 0.25 s, so a landing is complete after about 0.9 s. They fade out over the last 15% of their draw distance. Props that were just visible do not fade in again: after an edit, in a moved terrain window and when they change between the near placement and the hills. Blocks, cables, craft parts and loose rocks on the same stream are always solid at once. Set `WYU_WP16_FADE=off` before launch to show and hide props at once. Scripted runs never fade, so their draw counts stay comparable. `WYU_WP16_DRAW_PEAK=1` prints every new maximum of prop draws, because fading cells need their own draws and the engine drops the fade above 2,048 fading runs. The cost of the fade on the reference machine is not measured yet.

Rocks, scree and trees have a 128 m render cutoff and separate LOD enter and exit distances. Grass uses a 32 m cutoff and lower density in highlands. Placement availability depends on the active terrain window and the 128-cell admission cap. A single cancellable placement job runs independently of movement. New publications supersede pending work and the game stages completed results only for the current publication. Same-revision publications in the same renderer, such as a moved render origin, resample every cell against the new collision geometry. Placed props stay visible from the first frame of the new origin until their cell is replaced, because the ground of a revision does not change, only its detail. After an edit, support outside the edit halo is reused only when the collision window and every brick stride match. A changed window or stride invalidates the old placements.

## Textured rocks and scree

`--volume-aurora --preview-tree-cutouts` and the scene views that use it, such as `detail` and `banner`, draw rocks as the
textured Boulder 01 and scree as six chipped stones instead of single-colored cones. Both use the Rock 01 maps that this
world already loads, so the twelve texture targets stay the same. Normals are rounded across edges below about 53 degrees and
stay hard at sharper ones. Each stone lies on the ground plane under it, slightly sunk in, with a small seeded variation in
brightness and warmth. Prop IDs, models, positions on the ground, scales, LOD distances and saves do not change.

| Mesh | Triangles near / far | Upload near / far |
| --- | ---: | ---: |
| Rock, before | 7 / 4 | 212 / 128 B |
| Rock, textured | 2,496 / 496 | 419,328 / 83,328 B |
| Scree, before | 6 / 3 | 184 / 100 B |
| Scree, textured | 960 / 120 | 161,280 / 20,160 B |

The meshes are uploaded once per renderer. The number of models, and with it the upper bound of prop draws, is unchanged.
GPU time and native pictures are NOT RUN. The ordinary world without texture maps keeps its cones, and the Orbit Demo keeps
its scree and its upright boulders. The rounded normals are mapping version 2 and also apply to `WYU_PROP_UV_MATERIALS=1` and
the tree previews; earlier captures belong to version 1.

`--cooked-static-asset-proof` checks meshes, shading and alignment. `--world-catalogue-proof` checks that the textured world
places the same props.

## Solid trees and rocks

Set `WYU_SOLID_PROPS=1` before launch to make tree trunks and rocks stop the player in Far Horizon. Grass, scree and tree crowns stay
passable. The option is off by default until it is accepted in the running game. `WYU_WP16=off` also removes the collision.

- **Same places:** collision and drawing use the same recipe and the same published ground. Collision does not wait for a prop to appear.
- **Shape:** a box per trunk or rock, in the size, place and rotation of the drawn prop. The box of a textured rock leans with the
  ground like the rock. Trunks and plain rocks stand upright. The rock box follows the textured Boulder 01, so the rim of the plain
  cone and rounded corners differ by some centimetres. A player can stand on top of a rock.
- **Same places:** collision and drawing use the same recipe and the same published ground. Collision does not wait for a prop to appear. After loading or
  landing a prop near the player can therefore stop them until its cell is placed, and for the 0.25 s in which it still dissolves in.
  Cells near the player come first.
- **Shape:** an upright box per trunk or rock, in the size and direction of the drawn prop. The rock box follows the textured
  Boulder 01, so the rim of the plain cone and rounded corners differ by some centimetres.
  Textured rocks lean with the ground while the box stays upright. Its top edge is then usually 4 to 14 cm off near the start
  places, and by calculation more than 50 cm on the steepest slope with rocks. A player can stand on top of a rock.
- **Walking past:** close to a prop the input turns along its side and the slope of the ground. Head-on the player stops.
- **Never enclosed:** a player who is inside a prop after loading, landing, teleporting or digging can walk out. Someone who
  only touches it cannot push in.
- **Limits:** the player capsule, the query budgets, placement and saves stay the same. Only props within 1.9 m are tested.
- **Not covered:** the craft, loose rocks, building and digging ignore trees and rocks as before.

`--walking-preview-proof` compares the boxes with the placed props, walks into, along and out of them, and compares random
walks with and without collision. It does so with plain rocks, with textured rocks, and with textured rocks on a steep hillside.

## Checks

Run the guarded NVIDIA route after the verified consumer build with `pwsh -File scripts/Test-ReferenceProps.ps1`. The smoke holds placement while 12 movement ticks commit, rejects reuse under shifted coverage or changed LOD, and checks native draws from mixed LODs, cell staging and retirement, and zero payload uploads during the camera sweep. It also validates the NVIDIA adapter, Debug Layer, DRED and native shutdown.

`--world-catalogue-proof` runs in Windows CI without a renderer and covers four placement cases. After the ground under a tree is removed, reused and resampled cells must equal a complete resample. Saving that edit and opening it in a new world must reproduce every prop ID, model, transform and tint. The waves of a landing must end with the same props as a direct placement, and stopping them halfway must release every reservation. One sampled prop of each model crosses its game LOD distances, including cell replacement and unload. These cases check placement and selection, not native uploads, drawn images or timing.

`pwsh -File scripts/Measure-PropSelection.ps1 -OutputDirectory <new directory>` compares the per-instance selection (arm `default`) and the packed engine selection on the native dense route with 52,001 visible instances. It runs three phases with five pairs of 2,000 frames each. The gate is render CPU p99 of at most 500 µs for visibility, LOD selection and draw recording together in every packed run. The route uses the D3D12 debug layer. The default arm is measured by an instrumented two-pass selection, so only the absolute packed value decides. The script sets the selection in both arms. In normal play the pinned engine package decides, and `GROUNDWORK_WP16_PACKED_SELECTION=0` or `1` overrides it. `-Comparison debug-layer` runs the packed selection with and without the debug layer to measure its share. That comparison never evaluates the gate. Windows CI runs one short pair of each comparison on WARP to check the route and equal draws, never the gate.

The full WP16 acceptance in WYU #44 also includes a passing dense stress run, native edit and hysteresis evidence, and reference-class performance budgets. Those remain open. The [reference measurement policy](reference-measurement-policy.md) keeps the applicable functional and safety checks binding for merge and preview and the reference-class budgets binding for production qualification.

## Props on distant terrain

With `--preview-distant-terrain`, trees and rocks also stand on the hills around the terrain window. Without the option, placement, models and limits stay the same.

- **Same places:** the hills use the candidates, sizes, rotations and tints of recipe 1. When the window reaches a tree, only its foot moves from the generated landform to the terrain mesh.
- **Whole window:** the near placement covers all cells of the terrain window, up to 320 instead of 128. Otherwise a bare ring would stay in front of the hills. Grass and scree appear only there.
- **Thinning:** up to 112 m from the window centre every tree and rock stands. Farther out the share falls with the square of the distance. Trees end at 400 m, rocks at 192 m. The window moves with the player, so some thinned props can appear or disappear beyond 112 m. In a group that is already shown they still do so at once.
- **Limits:** at most 6,144 props in 576 groups of 32 m on the hills. A frame stages at most 96 groups.
- **Landing:** near props and hills appear in one sequence of 12 waves over 0.66 s, from the near ground outwards. The hills wait for the near placement, so no bare ring shows in between.
- **No gaps:** when the window moves, props that left it are staged first. Props that it reached stay until the near placement stands. Neither fades in again. Only new groups do.
- **Short hold:** movement waits while the window moves. A worker places the hills and also compares them with what is shown.
- **Not shown:** the hills ignore caves, digging and buildings. Their props have no collision.

`--world-catalogue-proof` checks places, limits and the change of the window for a straight and a slanted cut of the window, without a renderer. Frame time, uploads and images on the reference machine are not measured yet.

## Workstation evidence

The Windows x64 Release route used Groundwork 0.1.0-dev.43590571564.1 from commit 8382269. Both seeds completed 480 movement ticks on the NVIDIA RTX PRO 5000 Blackwell Generation Laptop GPU (driver 32.0.15.9653) with Debug Layer and DRED at a 944 × 501 presented extent.

| Seed | Terrain views / windows | Peak prop draws / visible instances | Staged / retired cells |
| --- | ---: | ---: | ---: |
| 42 | 3 / 2 | 8 / 179 | 355 / 36 |
| 20261111 | 5 / 3 | 6 / 183 | 609 / 86 |

Both camera sweeps recorded zero mesh and instance payload bytes. Both shutdowns released native children and reported zero D3D12 errors or corruption. The diagnostic queue reported 492 and 498 warnings respectively. This was a functional route at the workstation window size.
