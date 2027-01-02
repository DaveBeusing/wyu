# Climate zones

`ReferenceClimate` with the recipe `wyu.climate.v1` describes the climate of a planet with continents, seas and mountains. [Summit Sea](summit-sea.md) uses it. All other worlds keep `wyu.reference-biomes.v1`, their colors, plants and temperature.

## Rules

- **Temperature:** the yearly mean at the sea is about 28 °C at the equator, 11 °C halfway to the pole and -14 °C at the pole. Wide regions differ by up to 7 °C. The air loses 0.16 °C per metre of height, because the mountains of older worlds reach about 120 m, and 0.05 °C in worlds with mountains of 870 m. The poles lie on the X axis, around which the sun moves.
- **Moisture:** wet belts lie at the equator and at 60 degrees, dry belts at 30 degrees and at the poles. Regional weather shifts them. The inside of a continent is drier than its coast. The world passes the distance from the coast as a function. The generator of continents supplies it.
- **Zones:** a table over temperature and moisture blends nine zones: ice, tundra, taiga, steppe, meadow, temperate forest, desert, savanna and tropical forest. Weights sum to 255. A desert never touches ice or tundra.
- **Ground:** beaches and sea floor follow from the height above the sea. Cold shores are gravel. Patches of about 7 m and 3 m move the upper edge of a beach between 0.5 and 3 m. The sand is darker where waves wet it, up to about half a metre above the water, and above that lie pieces of a drift line on gentle ground. Meadows of seaweed about 32 m wide grow from 1 to 22 m of depth, fewer in cold water. The globe shows the mean of all these patches, because its cells are wider. Lakes follow the same rules from their own level. Snow starts at a mean of 1 °C and covers level ground completely at -5 °C. Rock shows on slopes from 26 degrees and covers everything from 41 degrees. Snow stays on slopes up to about 50 degrees.
- **Air:** `AirTemperature` adds the time of the day and rain. Dry air changes by 12 °C around the mean, wet air by 4 °C. `SnowShare` turns precipitation into snow between 3 °C and -2 °C.

The palette is chosen as it appears on the display. `Color` returns linear values, because the [scene output](scene-color-preview.md) lights and encodes them.

Near ground, distant ground and the globe call the same function. It knows neither camera nor render origin.

The terrain color callback of the engine passes position and material only. Until it also passes the normal, the color function treats all ground as level.

## Cost

The wide values are stored for cubes of 64 m and joined between their corners. Each thread keeps its last 1,024 colors, because a terrain mesh asks for each vertex about six times.

Measured on 30 December 2026 in a Linux container with 50 windows of 128 m from the generator of continents, radius 8192 m, about 47,800 triangles each, one thread:

| Work | Median (ms) | p95 (ms) |
| --- | ---: | ---: |
| Density and mesh | 156.2 | 227.4 |
| Colors of `wyu.reference-biomes.v1` | 1.0 | 1.6 |
| Colors of `wyu.climate.v1` | 3.5 | 5.3 |

The climate adds about 1.6 % to the p95 of this preparation. One new vertex costs about 55 ns, and 20,000 vertices spread over the whole planet about 75 ms including the wide values. A warm call allocates nothing. These numbers do not replace a measurement in the game on the reference machine.

## Forest floor

Under the groups of trees the ground turns to the brown of needles and dead leaves, up to 85 % where a group is closed. The density comes from the same `ReferenceGroves` as the trees, so clearings stay green. The greens of the zones are muted, so that grass, ferns and needles do not look brown on them. Beach, rock and snow are mixed in afterwards and cover it. One new vertex costs about 160 ns in a container instead of 115 ns. A mesh asks about six times for each vertex, and repeated questions read the recent color.

## Tests

`dotnet run --project tests/WorldsYetUnseen.Gameplay.Tests -c Release -- --climate-only` checks seeds 42, 20261111 and the largest seed: temperature by latitude and height, snow at the poles and on mountains but not on warm low ground, the presence of all zones, weights, smooth colors along walks, a browner floor inside groups of trees than in clearings, equal results in any order and on several threads, and zero allocations.
