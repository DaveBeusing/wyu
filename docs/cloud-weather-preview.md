# World cloud and foliage preview

Use the verified Release client with the existing Far Horizon preview and its additional cloud opt-in:

```powershell
WorldsYetUnseen.Client.exe --volume-aurora-contract-proof
WorldsYetUnseen.Client.exe --volume-aurora --preview-clouds --sky-view
WorldsYetUnseen.Client.exe --volume-aurora --preview-clouds --preview-tree-cutouts --sky-view
WorldsYetUnseen.Client.exe --volume-aurora --preview-clouds --preview-cloud-shape-only --sky-view
WorldsYetUnseen.Client.exe --volume-aurora --preview-clouds --preview-night --preview-activity 1 --sky-view
```

Clouds, night sky, ground fog and distant hills can also be chosen in the game under **Settings**, **Sky and hills**.
See [the settings](build-bootstrap.md). The start options below stay available and are never saved.
Clouds and aurora chosen there also stay in the sky during a flight. Over the globe they use the pass that reads the depth
of each pixel. The ground keeps the cheaper pass for sky pixels, unless ground fog or cloud layers are chosen. The start
options draw clouds and aurora over the globe only with ground fog, cloud interior or cloud layers.

Cloud illumination uses four bounded light samples. Full light density is the default; `--preview-cloud-shape-only` selects the measured coarse light-density option and requires `--preview-clouds`. View density retains both noise octaves. Clouds and air use a quarter of the width and height (`RenderOpticalQuality.ReducedClouds`). Terrain, aurora, fog, stars and the solar disk keep full resolution. Over the globe of a flight the single layer is drawn at full resolution.

Add `--preview-tree-cutouts` for the existing terrain PBR maps and textured three-whorl tree crowns in the same Far Horizon preview. This reuses the twelve-target immutable appearance, texture residency and atomic publication owner. Existing unattributed rocks keep their ordinary fallback. The tree alpha recipe uses the same0.5 mask cutoff and coverage-adjusted mips; very small mips and equal-alpha groups can prevent exact coverage. This does not add prop shadow casting or qualify the twelve-map route under old six/nine-map R09 receipts. The isolated Audio preview keeps its own visual selection.

The console commands `render` and `render clouds` report the cloud startup selection read-only: unavailable outside this preview, off without the flag, requested with full/shape-only light, or sky off when the sky is disabled. They do not prove visible rendering or certification; use the optical HUD for actual admission/fallback. `render clouds on/off` is rejected with usage guidance; change cloud selection at startup.

Add `--preview-prop-mips` together with `--preview-tree-cutouts` for the startup-only filtered tree materials preview. Cloud, night and sky-view options can be combined with it. Omitting the new option preserves the existing preview. The mode uses the same twelve material targets and existing texture budgets; unavailable capacity can keep a coarser resident texture or the existing fallback. The option is not saved and does not change world roots, the saved weather clock or the walking policy. Visual shimmer reduction and combined runtime acceptance remain unqualified.

The explicit tree-cutout route also supplies the existing canonical day/night sunlight adapter to terrain PBR and props. Without that handoff, terrain PBR receives zero direct/ambient light while attributed props use a different unlit fallback; this caused black terrain in the retained native-3 observation. Ordinary, Aurora-only and cloud-only lighting opt-ins remain unchanged. The existing sunlight adapter requests terrain shadows only when direct light is positive; combined timing and visual acceptance remain unqualified.

The existing world selector, save namespaces, ordinary controls and explicit `--preview-certified-walking` policy still apply. `--free-test-world` selects the existing separate test-world namespace. The cloud option is startup-only and is not saved. Omitting it preserves the Aurora-only preview. See [the world preview guide](volume-aurora-preview.md) for movement, flight, Save/Continue and presentation-time controls.

The recipe uses the saved world seed and exact tick/fraction, existing regional cloudiness and biome blend. Cumulus, stratus, cirrus and cumulonimbus weights morph one bounded procedural field; this is a visual recipe rather than a climate simulation. Layer bases are authored at2%,2.8%,4% and2% of planet radius, with formation-dependent thickness, coverage and extinction. Coverage approaches exact zero smoothly for clear weather. An exact integer-tick phase reduction supplies bounded periodic advection independently of the weather weights and large floating-point clocks. Presentation lighting uses the same canonical sun direction as the existing sky; changing a lighting preview does not replace saved weather time.

### Which clouds appear

Since recipe `wyu.cloud-weather.v3` one formation leads in each kind of weather. Neighbouring weather blends smoothly.

| Weather | Leading formation | Look |
| --- | --- | --- |
| Dry highland | cirrus | thin, streaked, high |
| Fair weather | cumulus | separate, dense heaps |
| Moist meadow | stratus | closed deck |
| Highest cloudiness | cumulonimbus | 205 m tall, dark base |

All four are still one layer with blended height and thickness, because the engine draws a single layer. They share
one feature size, and the noise above the starting face is held in place while cirrus comes or goes. Otherwise clouds
would race sideways during each change. Far from the starting face a cirrus change can still move the pattern.
Night light, quality options and the saved clock are unchanged.

### Real cloud types in layers

```powershell
WorldsYetUnseen.Client.exe --volume-aurora --free-test-world --preview-clouds --preview-cloud-layers
```

`--preview-cloud-layers` replaces the single layer with up to three simultaneous ones from `ReferenceCloudLayers`
(`wyu.cloud-layers.v1`). They follow the same regional weather, and their values come from nature. The clouds are real
volumes: they stay visible on the flight to orbit, inside a cloud and from above. The option is separate, startup-only
and not saved. Without it the recipe above stays in use.

- It needs the default scene color output. With `WYU_SCENE_COLOR=0` the sky has no clouds.
- `--preview-cloud-shape-only` has no effect on layers.
- The march is spread over four frames (`RenderOpticalQuality.TemporalCloudLayers`). Groundwork measured about half the GPU
  time of the full march. Close clouds are softer during fast flight. The single layer uses its own reduced level.
- The clouds do not shade the ground, and there is no rain.

The [scene views](scene-views.md) `layers-fair`, `layers-rain` and `layers-storm` show three kinds of weather.

| Genus | Real height | Height in the game | Optical depth | Weather |
| --- | --- | --- | ---: | --- |
| Cumulus | 0.8 to 2 km | 91 to 110 m | 15 | fair, separate heaps |
| Stratocumulus | between cumulus and nimbostratus | 87 to 119 m | about 20 | changeable, rolls with gaps |
| Nimbostratus | 0.5 to 4 km | 82 to 125 m | 30 | rain, closed deck |
| Cumulonimbus | 0.8 to 11.5 km | 91 to 148 m | 100 | highest cloudiness, towers with an anvil |
| Altocumulus, altostratus | 3.5 to 5.5 km | 122 to 132 m | 3 to 9 | small heaps, then a veil before rain |
| Cirrus, cirrostratus | 8 to 9.5 km | 140 to 144 m | 0.4 to 1.2 | fibres in fair weather, veil before rain |

The levels follow the [WMO cloud atlas](https://cloudatlas.wmo.int/en/some-useful-concepts-levels.html) for temperate
latitudes. The planet is small and the orbit lies at 500 m, so heights shrink on a logarithmic scale and optical depths
stay real. All clouds therefore lie between the highest mountain and the orbit, and a flight to orbit crosses every layer.
Exact heights, optical depths and the change points between the genera are game choices within the real ranges.

The existing renderer admits clouds only on actual clear-depth pixels in certified sky tiles, with the eye and all admitted opaque geometry below the requested layer. Terrain, objects and uncertified pixels retain their original color/depth. Streaming, edits, nearby actors, unsupported camera domains and resource failures can select the complete legacy frame. The observed status reports certification or fallback; requesting clouds does not certify their rendering. The fixed fine-brick window can certify only part of the view.

Below-layer sky clouds share one bounded atmosphere/cloud/Aurora integration and tone map. Foreground terrain-relative fog, clouds around an inside-layer or above-layer camera, general surface-to-orbit continuity, terrain cloud shadows and multiple scattering remain outside this preview. Existing distance fog retains its original path. This opt-in does not establish art quality, installed lifecycle, combined performance budgets or default activation.

The consumer requires the regular verified Groundwork package that includes world-cloud admission and formation/advection inputs. Builds must use the repository's exact package lock and verified feed; a source overlay is not a substitute. The old491726 common walking/Aurora reference retains its separate identity and evidence.

### Rain

```powershell
WorldsYetUnseen.Client.exe --volume-aurora --free-test-world --preview-clouds --preview-cloud-layers --preview-rain --preview-spatial-audio
```

`--preview-rain`, or **Rain** under **Sky and hills**, lets it rain under the cloud layers. Drops need the scene color
output, like the layers themselves. The sound needs the audio preview (`--preview-spatial-audio`). Either works without
the other. The [scene views](scene-views.md) `rain-shower` and `rain-storm` start in the rain.

- `ReferenceRain` (`wyu.rain.v1`) reads the same slow weather as the clouds. It rains where the rain deck or a
  thunderstorm leads and cloudiness is above 0.7. Meadows get showers of about a minute with minutes between them.
  Highland stays dry. Nothing is saved, because the clock already decides the rain.
- `RainShelter` keeps the highest surface of terrain and blocks for 24 x 24 columns of 1 m around the player. It looks at
  the loaded terrain above the player, which reaches 48 to 80 m up, and at blocks up to 96 m. It measures
  up to 16 columns per tick and starts again nearest first after a dig or a build. Roof edges are exact to about 1 m.
- Picture and sound share one strength. It is read four times a second and eased, so a shower grows evenly.
- The drops come from the engine pass described in Groundwork's `docs/architecture/rain.md`. The game gives it the strength,
  the weather clock, the heights of `RainShelter` and the light of a drop. That light follows the light of the cloud layers
  by day and night. An unknown column stays dry. A new height map is made only when a column changed.
- Rain rests during a flight. The first tick after the landing takes the current strength without easing.
- Rain is drawn while walking, beside the craft and among loose rocks. Spectate and flight show none.
- Rain gets quieter under a roof and is silent deep in a cave. Trees do not keep it off.
- **Environment** in the settings also sets the rain level.

#### Lightning and thunder

Thunder belongs to the rain and needs the same switches. The picture of the bolts follows with the engine pass for lightning.

- `ReferenceLightning` (`wyu.lightning.v1`) finds each bolt from the seed, the weather clock and the place. Bolts need a
  thundercloud and cloudiness above 0.7. They take the best of four places within about 50 m, where a tree counts like
  higher ground. They change nothing in the world, and nothing is saved.
- Bolts belong to cubes of 768 m that stand still in the world. The game follows the eight cubes nearest to the player.
  In each period of 2 s exactly one of them has its turn. So two bolts never start within 1.5 s. With at most three
  strokes in a bolt, no second holds more than three flashes, which is the limit of WCAG 2.3.1.
- A stormy world has about 20 to 45 bolts in its busiest ten minutes.
- `Thunder` lets the sound travel at 343 m/s from the nearest point of the bolt. It ends at 1,500 m. A save between a bolt and
  its thunder keeps both. Only a far bolt, from about 384 m, can change if the player crossed the middle of a cube just before.
- Up to 450 m a sharp crack starts the thunder, up to 850 m it rolls, and beyond that only a low rumble is left. Roofs,
  caves and water leave only the rumble, at half the loudness. All three sounds are computed like the others.
- A worker thread searches each bolt one period ahead, because the weather of Summit Sea can take 2 ms.

### Wind

`ReferenceWind` (`wyu.wind.v1`) derives the wind from the same slow weather. It saves nothing and only changes what the
player hears. Moving plants follow with the engine pass for wind, which takes the same values.

- The wind blows the way the clouds drift, along the ground. Around the two points where that way leads into the sky or
  the ground, the air is calm.
- A breeze picks a new regional target every three minutes. It fades in the morning while mist stands. From a cloudiness
  of 0.5 the wind rises, so it comes before the first rain at 0.7, and a thunderstorm has the strongest.
- Summits get up to a third more and valleys a third less, compared with the ground 150 m around. Woods keep up to half off.
- Gusts are four waves of 47 to 113 m that travel at 8 m/s. They are those of `RenderWind.Gust` in the engine
  (DaveBeusing/Groundwork#656), so plants and sound will move together.
- Under a roof the wind is quieter. It is silent 15 m below the ground and under water.
- The sound is two computed loops. The high one grows with the square of the strength, so a strong wind also sounds sharper.
  It needs the audio preview and follows **Environment** in the settings.

## First world-start attempt and interpolation correction

The owned 15 December 2026 attempt (`world-composition-preview-20261215/native-1`) ran
12:10:20.912662-12:13:01.6578867 UTC, PID15572. Physical Return input advanced the
catalogue and seed42 selection into world startup, which failed in
`ReferenceWeather.EvaluateCloudiness`; no rendered world acceptance was obtained.
Exit1, drained logs, unchanged binary closure and preserved pre-existing protected
files were recorded, without forced termination. The failed artifact remains intact.

The exception did not record its argument values. Source inspection and a CPU
regression reproduce a concrete mismatch: camera interpolation clamps to inclusive
`[0,1]`, while the cloud weather/recipe contract requires `[0,1)`. The cloud-only
boundary now carries `(tick,1)` to `(tick+1,0)` before weather and profile evaluation.
It does not advance the saved clock or alter Aurora, Walking, persistence, position
validation or weather guards. An unrepresentable successor at `ulong.MaxValue`
selects the existing no-cloud fallback instead of wrapping or querying invalid time.
CPU cases cover weather-segment, day, advection-period and maximum-clock boundaries;
new native validation is still required on the corrected candidate.

## Bounded natural cloud fixture

Select New Far Horizon World and enter seed 173 for a reproducible cloud candidate.
A CPU screen of the actual first density candidate retains the unchanged 64-brick
selection, eight-cell support halo and ordinary 47-cell margins. Its fine upper Y
is 4191m, above the source envelope alignment prefilter; initial cloudiness is
about 0.501. This is not a collision-confirmed spawn or raster certificate: normal
startup must still confirm the published-terrain footprint, and the actual optical
HUD must report certified sky tiles before rendered clouds can be claimed.

Seed 42 used to fall back in every view: its fine box ends at 4160 m, below the 4162 m
that the planet's highest possible mountain could reach. Groundwork #430 bounds the drawn
terrain instead, so seed 42 can show the effects too. No planner, halo, numeric admission threshold,
Walking policy or source envelope is relaxed to display the fixture. General
weather, movement, flight and save-continuity qualification remains separate.

## Terrain-relative fog opt-in

`--volume-aurora --preview-ground-fog` requests the shared foreground optical path.
Clouds, tree cutouts and filtered prop mips may be selected with their existing
options. Valley mist or mountain haze uses the existing regional weather, biome
blend and actual saved clock. The local terrain proxy is an upper geometric
envelope, not exact ground height or a conservative density bound.

The field reaches about 36 m to each side of the walker and fades out over its outer
quarter. Ordinary weather gives visible haze, and the console command `fog on` gives dense fog. At night
the fog and the clouds receive their own weak, bluish light. It is far brighter than real
starlight, because otherwise both would be black in front of a black sky.

### Dawn mist and slower weather

The recipe `wyu.ground-mist.v2` adds a morning peak. Moist lowland gathers mist from about one minute before
sunrise, reaches density 0.9 just after sunrise and is back at its daytime value about one minute later (a day
lasts ten minutes). Cloudiness and the meadow share set the moisture. Steppe and highland gather little or none.
Daytime density is 70 % of the previous recipe. The time of day comes from the saved clock, so `time day`
or `time night` change the light but not the fog.

The regional weather picks a new target every second. Clouds and ground fog now follow the same function 60
times slower (`wyu.cloud-weather.v2`): a change takes at least a minute. New worlds and old saves without a clock
start with the same weather as before. Nothing new is saved. The slower clock has its own cache of 16
regions and requests no terrain. The distance fog and the haze
of the sky follow the same slower clock, because on the regional clock the distance pulsed every second.

The [scene views](scene-views.md) `valley-dawn`, `valley-noon` and `dry-dawn` show this directly. By hand, start the game once per seed, create a New Far Horizon World with the seed, press F2
and choose `Dawn`, later `Daylight`. `Dawn` moves the clock of the separate test world to sunrise.

One recipe covers all visible clouds. An orbit crosses a 256 m weather region within about nine pictures, so a flight keeps
the weather above its landing pad. It still changes with the clock.

```powershell
WorldsYetUnseen.Client.exe --volume-aurora --free-test-world --preview-ground-fog --preview-clouds
```

| Seed | Start place | Density at `Dawn` | Density at `Daylight` |
| --- | --- | ---: | ---: |
| 33 | meadow lowland, 7 m below the reference radius | 0.89 | 0.44 |
| 30 | dry steppe | 0.20 | 0.16 |

These are recipe values at the first start candidate. How it looks still needs an owner review.

Only terrain staging prepares one bounded north-chart request on the private
candidate. Camera/weather updates issue no terrain requests and do not rebuild
meshes. Unsupported chart positions, missing height cells and exhausted optional
metadata credits leave local fog absent. Existing terrain planning and movement
limits remain binding. A foreground-ready HUD status alone does not prove local
fog coverage. This source requires the verified engine package supporting
Groundwork PR372; no package-pin override or source overlay is supported.

## Alternate Bark Brown02 preview

`--volume-aurora --free-test-world --preview-tree-cutouts --preview-prop-mips --preview-bark-brown` selects the verified Poly Haven Bark Brown02 atlas once before material loading. Pine Bark remains the default. Only the selected three tree maps load; dimensions, twelve material targets, foliage alpha/coverage, UV geometry, placement and collision are unchanged. This alternate material does not yet provide mixed bark variants across individual biome trees. Source identities remain in the existing candidate provenance record; no downloads occur at runtime.

## Cloud interior foreground preview

`--volume-aurora --preview-clouds --preview-cloud-interior` separately requests the existing foreground optical path for clouds. The new option defaults off and requires `--preview-clouds`; ordinary clouds-only startup retains its previous sky-only policy. Ground fog is independent: cloud interior alone creates no fog profile, height metadata request or additional terrain request.

This is an unqualified request, not guaranteed below/inside/above coverage. Actual source, publication, near-clearance, opaque-depth and fine-prefix guards remain binding; unsupported views retain conservative fallback. The bounded R128 native prerequisite does not qualify natural R4096 flight, cave entry, Save/Continue, orbit or landing. HUD admission reports partial cloud-prefix coverage without claiming terrain fog.
