# Summit Sea

Summit Sea is the second world without caves: continents, mountain ranges, rivers and a sea, with a climate for each place. It is a preview and stays a separate menu entry, **New Summit Sea World**. Far Horizon, the cave worlds and all saves keep their ground, plants and colors.

## World

| Part | Value |
| --- | --- |
| Recipe | `wyu.summit-sea.v1` on generator 5 of the engine, planet ID `7c1e53a4-0d0e-4f6b-9a52-3a6f0c1b8d27` |
| Size | radius 8192 m, twice that of Far Horizon |
| Sea | about half of the planet, up to 60 m deep, its level is the reference radius |
| Mountains | up to about 150 m above the sea, away from the coasts |
| Climate and colors | [Climate zones](climate-zones.md) |
| Save | profile 5 in the `WYUVOL05` manifest. The number never changes |

The recipe hash is part of the world identity. A test holds it, because another value would move the ground under existing saves.

## Start

The seed alone decides the start. The search visits about 16,000 places in a scattered order and takes the first that is

- 3 to 40 m above the sea, level within 2 m around the player and dry within 16 m;
- mild: a yearly mean of 8 to 22 °C in a meadow, forest, steppe or savanna;
- on the side of the planet where the game begins at noon;
- within 400 m of the open sea and 1.2 km of mountains. Next come other places at the sea, then all others.

The first look leads to the water. `TryConfirmSpawn` then checks the published collision like on Far Horizon, but along the local vertical. The search takes up to about 0.1 s and its result is kept.

## Plants

`ReferencePlants` chooses from the shares of the climate zones, so forests thin out at their edges. Trees stand in groups about 40 m wide, with clearings between them. Forests are dense and have few clearings, meadows and savannas are open with some groups. Inside a group half of the grass places hold trees too. Young trees stand mostly at the edge of a group, the largest ones inside. `ReferenceGroves` decides this from the seed, the place and the climate. The generated ground is the input, not the mesh, so a tree stays the same when the terrain window reaches it. The rule belongs to the world from its start: a later change could put a tree into something that a player has built. Trees in the first 200 m around the window use all places, farther out only the two tree places of a cell.

Between the trees stand patches of ferns, at the edges of groups more bushes, and a few fallen trunks lie along the slope. Ferns and bushes are passable, a trunk stops the player like a rock. They are part of the near placement only and do not stand on the hills.

| Model | Triangles near / far | Drawn up to |
| --- | ---: | ---: |
| Patch of ferns | 320 / 48 | 40 m |
| Bush | 150 / 40 | 80 m |
| Fallen trunk | 41 / 12 | 96 m |

Tundra has grass and stones, deserts and ice only stones. The lowest 1.6 m above the sea stay bare, and nothing grows below it. The other models are those of Far Horizon.

## Flight

Flights count their clearance from the ground instead of the reference radius, because mountains are higher than the whole take-off of Far Horizon. The orbit is 320 m high and passes at least 200 m above every mountain on the tested seeds. The craft cannot stand in water. The air is twice as high and half as dense, which gives the same sky on the larger planet.

The globe uses the distant height of the generator. The exact ground of one lone place costs about 150 µs, the distant one 0.5 µs. Both differ by about 2 m on the tested planet.

## Checks

- `dotnet run --project tests/WorldsYetUnseen.Gameplay.Tests -c Release -- --summit-sea-only` confirms the starts of 256 seeds against published collision. The whole suite takes 48 of them.
- The world catalogue verification of the client flies the planned route on two seeds, finds pads on the coast and on a summit, refuses one in shallow water, checks clouds and mist over a whole day and places the plants on the hills. The hills around eight dense forests must stay within the limit of 6,144 trees and stones. It also saves and continues an edited world.

Not drawn yet: the water itself, snowfall and rock on steep slopes. They follow in the next steps of the milestone.
