# WP16 Far Horizon props

Far Horizon displays instanced rocks, scree, grass and trees. Set the environment variable `WYU_WP16=off` before launch to disable them.

Placement recipe 1 keys candidates by seed, signed dominant planet face, half-open 8 m cells and candidate ordinal. One bounded placement task reserves up to 128 nearby cells and eight candidates per cell, in distance order. It samples the published terrain lease for height and slope, reuses the existing biome rules, and settles its reservations after releasing the lease. Placement work issues no terrain requests. Prop residency is regenerated from committed terrain on load. A near renderer receives a fresh stream after a renderer handoff.

After the return from orbit, the finished placement appears in 12 waves at 60 ms intervals, nearest cells first, so it is complete after 0.66 s. After a long frame, all missed waves appear together. A later publication during the same landing continues the sequence. Every other placement, such as loading a world, walking or editing, still appears as soon as it is sampled.

New plants, rocks and scree fade in over 0.25 s, so a landing is complete after about 0.9 s. They fade out over the last 15% of their draw distance. Props that were just visible do not fade in again: after an edit, in a moved terrain window and when they change between the near placement and the hills. Blocks, cables, craft parts and loose rocks on the same stream are always solid at once. Set `WYU_WP16_FADE=off` before launch to show and hide props at once. Scripted runs never fade, so their draw counts stay comparable. `WYU_WP16_DRAW_PEAK=1` prints every new maximum of prop draws, because fading cells need their own draws and the engine drops the fade above 2,048 fading runs. The cost of the fade on the reference machine is not measured yet.

Rocks, scree and trees have a 128 m render cutoff and separate LOD enter and exit distances. Grass uses a 32 m cutoff and lower density in highlands. Placement availability depends on the active terrain window and the 128-cell admission cap. A single cancellable placement job runs independently of movement. New publications supersede pending work and the game stages completed results only for the current publication. Same-revision publications in the same renderer, such as a moved render origin, resample every cell against the new collision geometry. Placed props stay visible from the first frame of the new origin until their cell is replaced, because the ground of a revision does not change, only its detail. After an edit, support outside the edit halo is reused only when the collision window and every brick stride match. A changed window or stride invalidates the old placements.

## Textured rocks and scree

`--volume-aurora --preview-tree-cutouts` and the scene views that use it, such as `detail` and `banner`, draw rocks as the
textured Boulder 01 and scree as six chipped stones. Both use the Rock 01 maps that this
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
GPU time and native pictures are NOT RUN. The ordinary world without texture maps uses the same shapes in plain colors, see
[Plants and plain stones](#plants-and-plain-stones). There the stones stand upright, as in the Orbit Demo. The rounded normals are mapping version 2 and also apply to `WYU_PROP_UV_MATERIALS=1` and
the tree previews; earlier captures belong to version 1.

`--cooked-static-asset-proof` checks meshes, shading and alignment. `--world-catalogue-proof` checks that the textured world
places the same props.

## Plants and plain stones

`ReferenceFoliage` builds the shapes and colors of grass and trees for every Far Horizon view, and those of rocks and scree
for views without texture maps. Prop IDs, places, scales, model spheres, LOD distances, collision and saves do not change.

- **Grass:** a clump of thin bent blades, dark at the root, some of them dry.
- **Trees:** a spruce with whorls of hanging boughs around dark jagged skirts. Each bough has twigs on both sides. Far away the skirts
  alone are the crown, with spikes of uneven length and height. The textured world keeps whole branches instead of twigs, with the bark
  and needle maps that it already loads, because the map draws the needles. The tree preview modes keep their own mesh.
- **Round crowns:** broadleaf trees and bushes are made of rounded clumps. The leaves lie along the surface of their clump, so the sun
  lights each clump from one side, and below it is dark. Far away the same clumps are a few large sprays of leaves.
  `--cooked-static-asset-proof` checks that near and far crowns cover the same area in the same light, within 12 %.
- **Rocks and scree:** the shapes of the textured stones. Rocks use the coarse Boulder 01 up close and a small sphere wrapped
  around it far away. They have no normals, so light from above is part of the colors.
- **Colors:** all colors are linear light. The instance tint is the brightest color of a prop, with a small seeded variation.
  The mesh holds shares of it, so another tint recolors the whole plant.

| Mesh | Triangles near / far | Before |
| --- | ---: | ---: |
| Grass | 180 / 18 | 6 / 4 |
| Tree | 442 / 90 | 14 / 8, with maps 28 / 16 |
| Rock without maps | 496 / 80 | 7 / 4 |
| Scree without maps | 960 / 120 | 6 / 3 |

The number of models and draws stays the same. GPU time and native pictures are NOT RUN. `--cooked-static-asset-proof` checks
the meshes and colors, `--tree-cutout-material-contract-proof` checks the mapped tree.

## Stone and bark

*Settings, Image quality, Stone and bark* gives plain rocks, scree, trunks and branches a texture. It uses the texture set of the
[ground](wp15-sunlight.md#ground-textures): the rock layer for stones, and a seventh generated texture for bark. Nothing is downloaded.

- **Shape:** positions, triangles, colors, model spheres, LOD distances, shadows, collision and saves do not change.
- **Edges:** normals are smoothed, so light runs across the edges of a stone and around a trunk. The outline keeps its corners.
- **Placement:** stones use a box projection, so a texture can change direction at an edge. Bark runs along the trunk or branch.
- **Caves:** stones, slabs, blocks and the rims of basins use the same projection at twice the density, because most of them are small.
  On dripstones the rock is stretched along the axis and looks like streaks of lime. Still water keeps an even surface.
- **Mixed models:** the alpha of the vertex color marks wood. Leaves in the same model stay as they were.
- **Needs:** sunlight on props and a Groundwork package with prop surfaces. Orbit Demo and scripted runs keep plain props.

`ReferenceSurfaces.Verify` checks that the shape stays the same, that normals point outward and that no texture is stretched over a whole model.
### Leaves

`leafOutlines` in `WYU_IMAGE_EFFECTS` adds an eighth generated texture to spruces and broadleaf trees: a sprig of nine leaves beside a
twig of needles. Every near leaf triangle shows one of them whole and hangs at the middle of its foot, so its gaps show the crown
behind. The small copies of the texture have no gaps, so distant leaves stay whole. Far models keep whole leaves. Crowns take their light
from normals that lead out of the crown instead of the plane of each leaf. The near sunlight shadow has the same gaps. The proposed
limit is 0.3 ms at 1920 x 1080, measured with `stoneBark` and with both.

GPU time and native pictures are NOT RUN. The limit for the whole effect is 0.3 ms at 1920 x 1080, measured as the high settings with
and without `stoneBark` from the same view.

## Plants of each biome

A normal game grows all plants of [Summit Sea](summit-sea.md#ground-cover) in Far Horizon too. Scripted runs, scene proofs and the Orbit Demo
keep the four old models, so their draws and hashes stay comparable.

| Biome | Trees | Ground |
| --- | --- | --- |
| Meadow | spruces and round trees in groups | turf, low leaves and ferns under groups, bushes, some flowers |
| Steppe | acacias, some round trees | tall dry grass, turf, pebbles |
| Highland | none | heath, turf, pebbles, some flowers |

- **Saved worlds:** every tree and rock keeps its place, size, rotation and collision, and no new one appears. A tree only changes its crown.
  Round crowns and those of acacias are wider than a spruce. Where a building block reaches into such a crown, the spruce stays.
- **Undergrowth:** ferns and bushes stand only where a clump of grass stood. They stop nobody. Building blocks hide them like grass and cover.
- **Rule:** Far Horizon has no climate. `ReferenceBiomes.Climate` gives each biome the zones that suit its ground, and `ReferencePlants.Dress`
  and `ReferenceCover` choose from them. All of it is a picture only and may change.
- **Small things:** [those of Summit Sea](summit-sea.md#small-things-on-the-ground) lie between the cover here too, except what only the sea leaves behind.
- **Distant crowns:** trees on the hills do not know the buildings outside the terrain window.
- **Limits:** the 27 models of plants and small things, the building parts and a loose body take 59 of the 64 models of one stream.
- **Cost:** `WYU_GROUND_COVER=off` leaves the cover and the small things out. GPU time and the look in the game are NOT RUN.

`--world-catalogue-proof` compares old and new plants in all three biomes of two seeds.

## Solid trees and rocks

Tree trunks and rocks stop the player in Far Horizon. Grass, scree and tree crowns stay passable. Set `WYU_SOLID_PROPS=off` before
launch to walk through them. `WYU_WP16=off` also removes the collision. Scripted routes walk without it.

- **Shape:** a box per trunk or rock, in the size, place and rotation of the drawn prop. The box of a textured rock leans with the
  ground like the rock. Trunks and plain rocks stand upright. The rock box follows Boulder 01, so rounded corners differ
  by some centimetres. A player can stand on top of a rock.
- **Same places:** collision and drawing use the same recipe and the same published ground. Collision does not wait for a prop to appear. After loading or
  landing a prop near the player can therefore stop them until its cell is placed, and for the 0.25 s in which it still dissolves in.
  Cells near the player come first.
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
- **No gaps:** when the window moves, props that left it are staged first. Props that it reached stay until the near placement stands. Neither fades in again. A group that takes over a prop from a near cell at the edge of the window does not fade either. Only new groups do.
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
