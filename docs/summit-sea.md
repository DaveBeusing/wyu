# Summit Sea

Summit Sea is the second world without caves: continents, mountain ranges, rivers, mountain lakes and a sea, with a climate for each place. It is a preview and stays a separate menu entry, **New Summit Sea World**. Far Horizon, the cave worlds and all saves keep their ground, plants and colors.

## World

| Part | Value |
| --- | --- |
| Recipe | `wyu.summit-sea.v2` for new worlds, `wyu.summit-sea.v1` for older ones, both on generator 6 of the engine, the ground of generator 5 with ore and coal in it, planet ID `7c1e53a4-0d0e-4f6b-9a52-3a6f0c1b8d27` |
| Size | radius 8192 m, twice that of Far Horizon |
| Sea | about half of the planet, up to 60 m deep, its level is the reference radius |
| Mountains | new worlds: massifs up to 870 m above the sea, away from the coasts, built from the heights of five real ones. One metre stands for 2.8 m of the original. Older worlds: up to about 150 m, with ridges 300 m apart |
| Lakes | round, about 110 m wide and up to 14 m deep, each with a level of its own between 6 and about 125 m above the sea |
| Climate and colors | [Climate zones](climate-zones.md) |
| Save | profile 6 in the `WYUVOL05` manifest, 5 for worlds with low mountains. The numbers never change |

The recipe hash is part of the world identity. A test holds the hash of both recipes, because another value would move the ground under existing saves. The profile in the manifest selects the recipe, so an older world keeps its low mountains, its air, clouds and flights, and its copies and autosaves do too. The menu only creates worlds with the new recipe and shows the same name for both. The sea and the climate of the lowland stay where a seed had them.

### High mountains

The Teton Range, Mount Shuksan, Yosemite Valley, Mount Whitney and the peaks of Glacier National Park give the relief. Their heights come from the 3D Elevation Program of the U.S. Geological Survey, which is in the public domain. [The folder of the maps](../src/WorldsYetUnseen.Gameplay/Assets/Relief/README.md) names tiles and places. The engine turns and mixes them, so no massif appears twice in the same way, and adds the rock between the samples, which lie 8 m apart. The five maps take 585 KB.

About 6 % of the planet lies in high mountains. Everything above the ground leaves room for them:

| | Older worlds | High mountains |
| --- | --- | --- |
| Highest ground | 150 m | 870 m |
| Clouds | 164 to 296 m | 450 to 1,300 m, with cells six times as wide and twice the wind |
| Air | 224 m, scale height 80 m | 1,792 m, scale height 640 m, and an eighth of the density |
| Orbit | 320 m | 1,900 m, a flight takes 10 minutes |
| Aurora | 128 to 224 m | 1,400 to 1,800 m |
| Loss of temperature for each metre | 0.16 °C | 0.05 °C |
| Distance fog | from 24 to 128 m on | eight times as far |

- **Distance:** the ground is drawn to the horizon, with up to 45,000 triangles within 400 m, or 1,024 m in flight, and up to 160,000 beyond. The far plane lies 24 km away. Two metres of depth cannot be told apart at 2 km and twelve at 4 km.
- **Evening:** light crosses such high air on a short way for its height, so a low sun would stay pale. The air scatters 1.7 times as much while the sun is low, and the noon does not change.
- **Rock and snow:** rock shows from 26 degrees and is darker than in the older worlds. Scree lies between 28 and 38 degrees at the foot of the walls. Snow holds on slopes of up to about 58 degrees, and steeper walls stay bare.
- **Weather:** the clouds follow the place on the ground, not the height. A climb would otherwise cross a new weather region every 256 m.

## Start

The seed alone decides the start. The search visits about 16,000 places in a scattered order and takes the first that is

- 3 to 40 m above the sea and 3 m above a lake, level within 2 m around the player and dry within 16 m;
- mild: a yearly mean of 8 to 22 °C in a meadow, forest, steppe or savanna;
- on the side of the planet where the game begins at noon;
- within 300 m of ember ore and of coal, with a dry way to both. The search follows it on the rough ground in steps of 10 m, up to 450 m away;
- in older worlds within 400 m of the open sea and 1.2 km of mountains, in new ones in view of a mountain 0.8 to 3.2 km away that stands more than 14 degrees above the horizon. Next come other places at the sea, then all others. If no such view or no place at the sea exists, or no place has ore and coal, the search goes on with eight times as many places.

In new worlds the way to ore and coal also avoids slopes that are too steep to walk.

The first look leads to the mountain, else to the water, or east if neither is near. Of 256 seeds 215 see a high mountain and 37 the water, and all can walk to ore and coal. In older worlds 34 of 3,256 seeds have no view of the water. `TryConfirmSpawn` then checks the published collision like on Far Horizon, but along the local vertical. The search takes mostly 0.05 s, at most about 0.5 s, and in new worlds up to 1.1 s beside other work. It runs once for each opened world, beside the graphics start, and its result is kept. A loaded world searches again for its home beacon, so the rules above must not change after the release. A test holds the starts of nine seeds for both recipes.

## Ore and coal

| | Ember ore | Coal |
| --- | --- | --- |
| Where | many deposits in the mountains, few in the plains | in plains and hills, none in high mountains, fewer at the poles |
| Cells in a deposit | 60 to 150 | 40 to 100 |
| Depth of its middle | 2 to 9 m | 2 to 8 m |

Beaches have neither. About every tenth deposit shows on the surface, rust brown or black. The hills in the distance and the globe leave deposits out, because their triangles are much larger.

Mining works as in the Ember worlds: a deposit is finite, and basalt stays behind. The scanner counts the cells within its reach of 5 m, or 10 m with the module. Beyond that it names distance and direction of the nearest deposit of each kind within 300 m, until the last cell is mined. It reads the generator and the changes of the world, so the ground there need not be loaded. This takes less than 1 ms.

The materials 26 and 28 are those of the Ember worlds. The checkpoint uses the layout of the cave worlds, which remembers mined and filled cells. Far Horizon keeps its ground without ore.

## Plants

`ReferencePlants` chooses from the shares of the climate zones, so forests thin out at their edges. Trees stand in groups about 40 m wide, with clearings between them. Forests are dense and have few clearings, meadows and savannas are open with some groups. Inside a group half of the grass places hold trees too. Young trees stand mostly at the edge of a group, the largest ones inside. `ReferenceGroves` decides this from the seed, the place and the climate. The generated ground is the input, not the mesh, so a tree stays the same when the terrain window reaches it. The rule belongs to the world from its start: a later change could put a tree into something that a player has built. Trees in the first 200 m around the window use all places, farther out only the two tree places of a cell.

Spruces grow in cold land and broadleaf trees in savannas and rain forests. In forests, meadows and steppes both occur: trees of one kind stand together, with some of the other between them. A broadleaf tree has the places, sizes, trunk and collision of a spruce, only its crown is round and wider at the top. Like the places of the trees, its choice belongs to the world from its start.

Savannas have acacias with a flat crown. Palms stand between the round trees of a rain forest and make up most trees in the first metres behind a warm beach. Both take the place, the size and the trunk of the broadleaf tree that stood there, so this choice is a picture only and may change.

Between the trees stand patches of ferns, at the edges of groups more bushes, and a few fallen trunks lie along the slope. Ferns and bushes are passable, a trunk stops the player like a rock. They are part of the near placement only and do not stand on the hills.

| Model | Triangles near / far | Drawn up to |
| --- | ---: | ---: |
| Broadleaf tree | 1000 / 96 | 128 m, on the hills 400 m |
| Acacia | 1000 / 108 | 128 m, on the hills 400 m |
| Palm | 728 / 96 | 128 m, on the hills 400 m |
| Patch of ferns | 320 / 48 | 40 m |
| Bush | 150 / 40 | 80 m |
| Fallen trunk | 41 / 12 | 96 m |

### Forests from far away

The globe in flight draws no trees. `ReferenceCanopy` gives its hills and its ground the crowns instead: which part of the ground they hide, their mean color and how far they stand above it. It reads the same shares, groups and sizes as the placement and places nothing, so it can change without moving a tree. Clearings stay free, as do slopes that hold no trees, the first metres above the water, landing pads and outposts. The ground between the cells of the hills takes the mean of its groups and clearings.

Crowns hide far more ground from the side than from above. The rule uses a view 34 degrees below the horizon, which is the middle of the picture in flight. The size and color of each kind of crown are measured on the near models, and `--forest-canopy-proof` measures them again. Where trees cover at least 5 % of the ground, cover, height and color stay within 7 % of the placed trees. Ground that a player has edited still counts as forest in the globe. The means of groups and clearings are worked out once, on the worker that builds the first globe, in about 75 ms.

On foot the hills draw single trees up to 400 m from the middle of the terrain window. They thin out beyond 112 m, and beyond 200 m the trees on grass places are missing. `VolumeExploration.WithForests` gives the ground there the crowns of exactly those trees that are missing, so trees and ground together keep the same forest at every distance. From 400 to 500 m the ground also rises to the mean height of crowns and gaps, about 1 m. Nearer it stays where it is, or it would bury the last trees. The hills in flight rise in the same way. Cells wider than a group of trees take the mean of groups and clearings. The work runs on the worker that builds the hills, and the renderer no longer asks for the color of each corner of each triangle.

### Ground cover

Patches of low growth fill the ground between these plants within 42 m of the player. `ReferenceCover` chooses one of seven kinds for each of twelve places on 64 m², from the climate, the water, the slope and the groups of trees. Borders of two climates mix their covers. Flowers stand in drifts, tall grass marks savannas and steppes, heath cold land, low leaves the floor of a forest, pebbles deserts and beaches, reeds some of the lake shores. Snow, steep rock and the landing pad stay free.

Grass takes most of its color from the ground below it, and so do the older clumps of grass. Gaps and blades thinner than a pixel then keep the color of the meadow.

The cover is a picture only. It has no collision, no shadow and no part in a save, so its rule may change later. It uses the places after the other plants of a cell, which therefore stay where they were. Building blocks hide grass, ferns, bushes and cover within about one metre, and these come back when the block is gone. Only changed blocks are compared, so the last block of the largest base takes 0.10 to 0.15 ms of the frame. A new terrain window compares all its cells with the base. Spheres around 32 blocks each leave out the far ones. No cover stands on ground that was dug or filled by more than 0.6 m. `WYU_GROUND_COVER=off` leaves the cover out.

| Patch, 3.4 m wide | Triangles near / far |
| --- | ---: |
| Turf | 1200 / 150 |
| Tall grass, and reeds in 1.6 times the size | 920 / 146 |
| Yellow, white and blue flowers | 932 / 136 |
| Heath | 896 / 168 |
| Forest floor | 390 / 108 |
| Pebbles | 170 / 39 |

Props and buildings share one stream of at most 64 models. With the small things below, Summit Sea and a normal game of Far Horizon use 59 of them together with the loose bodies. `--cooked-static-asset-proof` builds the stream of every world.

The near meshes end at 10 to 13 m. At the tested starts and lake shores 410 to 790 patches stand in reach, all around the player. Placing every prop of a new window takes 25 to 51 ms on a worker thread.

Tundra has grass and stones, deserts and ice only stones. The lowest 1.6 m above the sea or a lake stay bare, and nothing grows below it. The other models are those of Far Horizon.

### Small things on the ground

Six more places on the same 64 m² hold what lies and grows between the patches. `ReferenceDetail` chooses it from the same values as the cover.

| Land | Small things |
| --- | --- |
| Ice, tundra | stones with lichen, cushions of moss |
| Taiga | young spruces, fallen branches, moss, mushrooms in closed groups |
| Steppe, savanna | dry shrubs, tall herbs, stones |
| Meadow | tall herbs with white heads, young trees |
| Forest | fallen branches, young broadleaf trees, mushrooms, moss |
| Desert | stones, dry shrubs, agaves |
| Rain forest | large leaves, branches, young trees |
| Beach of the sea | seaweed with shells up to 0.9 m, driftwood up to 1.5 m |

Young trees prefer the edge of a group and stand upright, everything else follows the slope. Sun and salt bleach branches, and the color of the ground tints stones. Like the cover it is a picture only, within the same 42 m. Tall herbs, dry shrubs and agaves end at 30 m, because their thin parts flicker in the distance. Blocks, digging, the landing pad and `WYU_GROUND_COVER=off` remove it in the same way.

| Model | Triangles near / far |
| --- | ---: |
| Branches | 134 / 16 |
| Stones | 348 / 48 |
| Young spruces | 292 / 44 |
| Young broadleaf trees | 198 / 42 |
| Mushrooms | 338 / 36 |
| Tall herbs | 243 / 81 |
| Dry shrub | 308 / 50 |
| Agave | 104 / 52 |
| Moss | 312 / 52 |
| Large leaves | 204 / 60 |
| Seaweed | 448 / 61 |

At the tested places 125 to 360 of them are in reach. They add at most 18,000 far triangles to the cover. Placing every prop of a new window took 32 to 53 ms in single runs on a shared Linux machine, and the last block of the largest base 0.2 to 0.8 ms. GPU time and the look in the game are NOT RUN.

## Flight

Flights count their clearance from the ground instead of the reference radius, because mountains are higher than the whole take-off of Far Horizon. The orbit is 1,900 m high and passes at least 1,320 m above every mountain on the tested seeds, in older worlds 320 m and 189 m. Climb and descent take 40 s instead of 24 s. The craft cannot stand in water. In older worlds the air is twice as high and half as dense as on Far Horizon, which gives the same sky on the larger planet.

The ground gives way to the globe 72 m above the pad. Three things keep this change steady:

- **Coast:** the globe draws the ground around the pad in cells of 8 m, 1.5 m too low, so that the hills beside it cover it. Within 3 m of the water it keeps its height and the colors of the ground. Otherwise a flat beach sank into the sea.
- **Horizon:** hills reach 1,024 m around a flight, the largest range of the engine. The globe shows mountains beyond that in cells of about 200 m. At the beaches of two seeds with high mountains this moves the skyline by 17 and 22 pixels of 1,080 in the worst twentieth of all directions and by less than one in half of them.
- **Weather:** the climate of the ground decides about clouds and mist, not the cold air at the craft.

The globe uses the distant height of the generator. The exact ground of one lone place costs about 150 µs, the distant one 0.5 µs. Both differ by about 2 m on the tested planet.

## Water

`ReferenceWater` fills the sea of the engine for each frame, on the ground, in flight and over the globe. It needs the scene color output.

- **Level:** the reference radius, also in rivers. `ReferencePlanet.WaterLevel` gives the level of a place, which is higher in a mountain lake. Water fills every place below it.
- **Lakes:** the engine draws up to 16 lakes whose whole shore lies on the drawn hills, 400 m around a walk and 1,024 m around a flight. The globe behind them has edges of more than 200 m, so the water would hang over it. Other lakes show their bed. Ground colors read their lake from the 64 m cells of the climate.
- **Light:** the reflection is the clear sky of the frame, integrated like the sky pass but with fewer steps. Its directions count from the sun, so the color does not depend on the place on the planet or jump during an orbit. The clouds of the sky, with their slow clock, turn it gray. Deep water glows with the height of the sun and is almost black at night.
- **Color:** warm water is clear and turquoise, cold water greener and darker. The climate below the player decides. From 280 m up it is one color for the whole ocean, because many climates are in view.
- **Waves:** they follow the fixed steps of the world, so they stand still in a pause. Clouds bring wind. The sea stays a smooth sphere with foam, because the GPU time of waves with height is not measured yet.
- **Menu:** *Settings, Sky and hills, Sea* switches it at once. It is on by default. Without it the sea floor is dry to the eye.

The earlier water values cost about 0.05 ms of CPU time for each frame. Ice now uses the engine's existing surface: the yearly climate fixes both polar sea edges, and each lake takes its frozen share from the snow at its surface. The sea edges are cached per opened planet. Water and ice receive explicit sunlight also when the globe uses a tint. This consumer integration has no GPU timing or owner image approval yet.

The player [wades, swims and dives](swimming.md).

## Snowfall

`ReferenceSnowfall` turns the rain of the clouds into snow. It adds no state.

- **Share:** the air temperature at the place decides, with sun, height and the cooling by the shower. Below -2 °C everything is snow, above 3 °C everything is rain, and sleet lies between.
- **Clouds:** cold zones take part of the weather of the meadow. White ground sees snowfall about 3 to 7 % of the time, close to the rain elsewhere.
- **Change:** the picture follows the air within about a second, as the strength of the rain does.
- **Sound:** snow falls without a sound, and sleet is quieter than rain. Steps on snow are muffled.
- **Shelter:** snow uses the map of the rain, so roofs keep it out in the same way.
- **Flakes:** a flake takes at least the light of level white ground, so it stays visible in front of snow by day and at night. Rain keeps the light of the clouds.
- **Ground:** snowfall brightens upward-facing terrain near the measured top of the existing 24 m shelter map. The eased strength and frozen share of the shower control the blend; it fades at the map edge and leaves distant and orbital climate colors unchanged. Unknown ground stays unchanged. Construction intersecting the local map conservatively disables the effect for that map, including its outdoor ground, so even low roofs cannot brighten terrain below them. Buildings outside the map do not disable it. The effect also stays off near water and while the resident terrain mesh contains ore or coal, preserving shallow floors and the deliberately bare deposit colors. These exclusions cover dry ground nearby as well. Natural overhangs rely on the measured-top height mask; this is not a per-pixel exposure test. The effect adds no accumulation, terrain edits or checkpoint data. Warm rain and worlds without a climate do not enable it.

## Checks

- `dotnet run --project tests/WorldsYetUnseen.Gameplay.Tests -c Release -- --summit-sea-only` confirms the starts of 256 seeds against published collision. The whole suite takes 48 of them. Each of them must have ore and coal within 300 m, eight of ten must look at a high mountain and 95 of 100 at a mountain or the water.
- `--forest-canopy-proof` places the real trees on patches of every climate zone, draws them from above and from the view in flight, and compares their cover, height and color with the canopy that the globe shows.
- `--action-feedback-contract-proof` follows the scanner to a deposit, mines every cell of it, reads the save again and finds nothing left.
- The world catalogue verification of the client flies the planned route on two seeds, finds pads on the coast and on a summit, refuses one in shallow water, checks clouds, mist and the light of the sea over a whole day, compares coast and horizon at the change to the globe, follows sun, light, clouds, mist and sea from below the surface through a whole flight at sunrise, noon and sunset, holds the shores of the lakes against the mesh of the hills and places the plants on the hills. The hills around eight dense forests must stay within the limit of 6,144 trees and stones. It also saves and continues an edited world.
- The same gameplay run compares the distant form that the globe samples with the exact ground at 4,000 places of two seeds. It does not cover the drawn globe with its cells of about 200 m. 10 and 13 of them change between land and sea, all within half a metre of the water, and none between snow and bare ground. Orders and threads do not change climate or color. The rounding of another render origin moves a place by about a micrometre, which changes no zone and no color.
- The catalogue verification swims at the sea and in lakes: pictures between the steps do not change the way. A save in a dive or at the surface, encoded and read into a new world, continues with the same 180 steps. A diver can build or gets a reason, and the setting hides the water. Five coasts and the four steepest banks of lakes are swum on each seed, and the four steepest banks of the same seed with low mountains, which are steeper: the player comes out, or can turn back after 90 seconds against the bank.
- Older worlds: biomes, colors, air temperature, plants and rocks of Far Horizon must match hashes from the last version without climate zones. A save written by that version must open with the same ground, edits, pose and game.

Dry and moist places, about 60 m and 13 m wide, change the light and the tone of the ground. Slopes lose their grass to bare earth from about 16 degrees, and dry places in dry land do so on level ground. Rock lies in lighter and darker layers of about 15 m with stains that run down the walls. It is gray, a little blue in the cold and red in hot dry land. The globe shows none of these patterns. A new vertex takes 166 to 191 ns for its color, before it was 109 to 116 ns.

Steep slopes show rock on the ground, on the hills around it and on those hills in flight. The globe behind them has cells of about 200 m, which are wider than most slopes. Each of its vertices more than 24 m above the sea therefore takes the mean color of nine places in its cell, with the slope and the height that the distant generator gives there. Around 60 random mountain vertices of each tested seed this lowers the mean difference to the exact ground from 18 to 8 and from 12 to 4 of 255 steps. It adds about 40 ms of work to one globe, which two workers share.

## Integration boundary

The regular engine package is `0.1.0-dev.53278983089.1`, source `022b0388134b62b75c75cdfb2508cd762f25a5ee`, from successful master-push run [53278983089/1](https://github.com/DaveBeusing/Groundwork/actions/runs/53278983089/attempts/1). Its [immutable archive](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.53278983089.1-immutable-complete) contains the original twelve packages, manifest, source license and provenance record. No local replacement package is used. See [build provenance](build-bootstrap.md).

This remains a separately selected, unqualified preview. It does not replace the default world. The existing 256-seed and 3,256-seed studies in [PR #433](https://github.com/DaveBeusing/wyu/pull/433) cover their original generator/spawn and path-search scope; 34 of the latter seeds had no water view. Those studies are not repeated and do not qualify this package's native game. Windows CI covers save/Continue, finite deposits and snowfall eligibility. The [native diagnostic](native-summit-proof.md) binds scripted movement, underwater tool outcomes, edited save/Continue and shutdown to its recorded binary; earlier successful runs on package `52953065095.1` do not qualify this new package. Physical controls, flight/return, combined owner visual approval, installed and quantitative performance qualification remain separate gates until actually exercised. Ground whitening has targeted engine WARP/NVIDIA checks; its consumer picture and GPU cost require their own exact-candidate evidence.
