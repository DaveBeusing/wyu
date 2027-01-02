# WP13 · Biomes from ground to orbit

Far Horizon uses the visual recipe `wyu.reference-biomes.v1`. The seed rotates and tilts a band axis in canonical planet space. Terrain relief is represented in the same coordinates as the mesh. The table blends meadow, steppe and highland using quantized smooth weights that sum to 255. Tie order is meadow, steppe, highland. Basalt and ochre share the palette, with a red-channel tint for ochre. The recipe and its shared 1,024-entry lookup table are derived at runtime. WP12 Ember Caves uses its geology palette.

The near upload callback and the orbital patch builder call the same color evaluator. Camera and local render origin are outside its inputs. Each evaluation allocates zero managed bytes after initialization. The existing vertex buffers, upload path, draw topology and orbit landing marker carry the colors.

## Windows checks

The gameplay regression compares seeds 42 and 20261111 at 486 canonical control points per seed, including 92 points shared by cube charts. It checks exact normalized weights, three dominant zones, blended samples, distinct seeds and reversed parallel replay.

Use the [reference measurement policy](reference-measurement-policy.md) for merge and preview decisions. The quantitative performance and protected-work gates still apply to production qualification.

Run `pwsh -File scripts/Measure-BiomeRendering.ps1` after the verified consumer build. It uses seed 42 for paired NVIDIA walking and flight replays, warms up each mode, and writes raw logs and CSVs. The replays record host submission through observed Present, CPU staging, globe build and renderer handoff. The measurement build disables the Debug Layer in both modes to keep the long replay below its diagnostic message cap. Normal graphics smoke tests use Debug Layer and DRED. The client disables Quick JIT for loops so that the first terrain pack and globe build compile their loop methods once instead of recompiling them inside the loop.

The script also writes `return-sections.csv`, which splits each return to the ground into far renderer stop, near renderer startup, the wait for remaining terrain work (and for the neutral mask before the held globe image), near packing and the rest up to the first Present. Return terrain is generated in orbit and appears separately as `return-terrain-build`. This route runs without the ground fog preview, whose preparation would otherwise count as near packing.

`near-stop` is the stop of the ground renderer inside `to-orbit`, and `far-stop` the one inside `to-ground`. The first stop of a process can also spend time compiling its code. `WP13 JIT` lists the methods compiled during `near-stop` and `far-stop` and their compile time in milliseconds, summed over all threads. Each stop also writes `stop-props` (props that still wait for their placement) and `stop-settle` (runtime shutdown). At exit the log lists the parts of every renderer stop as `teardown:queue` (last GPU work), `teardown:watchdog`, `teardown:swap-chain`, `teardown:target`, `teardown:resources` and `teardown:finish`. Match them to a stop by their QPC times. With `WYU_NATIVE_PRESENT_TRACE=1` or an orbit capture, that trace receives these parts instead and the log lists none.

The renderer compiles and evaluates the fixed color callback when opening a reference planet and reuses it after a handoff. The reference world prepares a shared globe topology once at startup. The flight build samples each canonical direction once in batches of 512 using at most two workers. Each batch writes a disjoint slice and the mesh keeps its original ordering. Material lookup reuses the final height iteration lattice coordinate. The benchmark records the one-time topology preparation separately as globe-plan. The near and far renderers use one Groundwork D3D12 device in sequence. Each handoff settles the prior renderer and releases its swap chain before the next owner binds the window. The device session also retains the direct queue until final shutdown. After the first far frame, the flight stages its return terrain within the streaming budget. The CPU build runs privately against the held return view and the preflight terrain revision. At the handoff, the near renderer binds that view, leaves the last globe image in the window and publishes the prepared terrain through the normal native and Core gates. Aborting cancels and joins the private build before host teardown.

The benchmark logs QPC intervals, thread CPU cycles, process-wide Gen 0 collection counts and managed allocation bytes around synchronous near packing and globe building. Cycles and allocation counts track the calling thread. The globe wall time includes both workers. Collection counts show overlap with GC and do not measure pause time. The allocation totals include returned buffers, so they are conservative bounds for the managed temporary memory of each build. For GPU measurements without a tracing session, sample the Windows GPU Engine running-time counters for the replay process and intersect their intervals with the QPC phase windows. These counters give sampled engine busy time. Short boundary intervals and per-frame GPU percentiles require a finer trace.

## Reference measurements

Measured on 29 December 2026 with master `20bd0a8`, engine `0.1.0-dev.52559597012.1`, NVIDIA RTX PRO 5000 Blackwell Generation Laptop GPU and driver `32.0.15.9653`.

The script run with five flights per mode was over the 10% limit for globe-build (+69.5%) and to-orbit (+50.3%). near-pack (+8.1%), to-ground (-19.8%), ground and orbit passed. With five values, p95 is the slowest flight. The number of flights for a repeat was therefore fixed at 30 per mode in advance, alternating and run once:

| Phase, 30 flights per mode | Off p95 (ms) | On p95 (ms) | Change |
| --- | ---: | ---: | ---: |
| globe-build | 241.64 | 242.32 | +0.3% |
| to-orbit | 49.65 | 47.64 | -4.1% |
| to-ground | 70.62 | 68.83 | -2.5% |
| near-pack, flights only | 39.08 | 33.67 | -13.8% |

All four are within the limit. Three globe builds in each mode took 233 to 264 ms while the others took 46 to 112 ms. They set the globe-build p95 in both modes. Their threads used 696 to 782 million cycles instead of 122 to 307 million at the same allocation. In a container, fresh processes reproduced such first builds, and their time followed the runtime delay before optimized code takes over (`TC_CallCountingDelayMs`). Tiered compilation is therefore the likely cause, not biomes. The build runs in the background during ascent and is needed only at the switch to orbit. The desktop received some input during the repeat.

## Memory and camera-only budgets

`--walking-preview-proof` checks these budgets without a window for seeds 42 and 20261111:

- A globe build runs at the same time as a near pack, in five rounds without and five with biomes. The proof compares all bytes allocated by the process, including setup of the recipe. This is an upper bound for the temporary managed memory that biomes add, because a peak cannot exceed the total. The limit is 4 MiB.
- One million evaluator calls allocate zero bytes.
- Near terrain keeps the same instances, positions and indices with biomes. Only the colors change, so draws and upload sizes stay equal.

In a four CPU container, both arms allocated 7.8 MB for seed 42 and 8.4 MB for seed 20261111. The difference was below 0.03 MB in either direction. Setup of the recipe and its shared table costs about 14 KB once per process. GPU memory is not part of this check.

Set `WYU_BIOME_COUNTERS=1` to count biome colors, globe samples and terrain uploads in the scripted ground and flight routes on Windows:

```
$env:WYU_BIOME_COUNTERS = '1'
dotnet artifacts/bin/WorldsYetUnseen.Client/release/WorldsYetUnseen.Client.dll --volume-smoke 42 hardware
```

A frame is camera-only if the previous frame of the same phase drew the same terrain or globe. The route prints `WP13 COUNT` lines for `ground`, `flight-near` and `orbit`, and fails if a camera-only frame evaluated a biome color or uploaded terrain, or if a phase had no camera-only frame. The globe is built in the background during ascent. Its samples are reported separately for `flight-near` and must be zero in `orbit`. Prop placement and weather query biomes on their own and are not counted. The counters are off by default, and the timed script clears them because counting slows near packing.

Reference machine, 29 December 2026, master `bd29a64`, engine `0.1.0-dev.52559597012.1`, seed 42, one run per route:

| Phase | Frames | Camera-only frames | Biome queries | Terrain uploads |
| --- | ---: | ---: | ---: | ---: |
| ground | 480 | 477 | 0 | 0 |
| flight-near | 131 | 129 | 0 | 0 |
| orbit | 1,593 | 1,592 | 0 | 0 |

The queries and uploads are those in camera-only frames. Over the whole runs, terrain packing evaluated 154,710 colors in 3 uploads on the ground route and 411,474 colors in 6 uploads on the flight route. The 24,578 globe samples all fell into the ascent.

## First terrain preparations

The first terrain preparations and globe builds of a process ran unoptimized code. By default, .NET counts calls only after 100 ms without newly loaded code, and a flight keeps loading code. Methods with loops were not affected because the client already disables Quick JIT for loops, but the small methods called inside them were. The client therefore sets `System.Runtime.TieredCompilation.CallCountingDelayMs` to 0, so frequently called methods are optimized in the background right away.

Four CPU container, seed 42, fresh process for each run, ground fog and terrain material data included, engine `d3fa757`:

| Time (ms) | Default delay | No delay |
| --- | ---: | ---: |
| First terrain preparation, 3 runs | 301 to 315 | 128 to 154 |
| Second terrain preparation, 3 runs | 81 to 97 | 49 to 59 |
| Later terrain preparations, 3 runs | 47 to 51 | 47 to 61 |
| First globe build, 5 runs | 128 to 218 | 86 to 105 |
| Second globe build, 5 runs | 73 to 102 | 34 to 43 |

Allocations are unchanged. To compare on one build, set `DOTNET_TC_CallCountingDelayMs=64` for the default of 100 ms. The variable is read as hexadecimal and overrides the client setting.

Reference machine, 29 December 2026, engine `0.1.0-dev.52559597012.1`, one build, alternating game flights with the fair-weather sky preview at 1920x1080. Ten pairs were planned. Repeated keyboard or mouse input stopped the last flight with the default delay, so 9 flights with the default and 10 without a delay count:

| Median (range) in ms | Default delay | No delay |
| --- | ---: | ---: |
| Longest frame gap at takeoff | 300 (200 to 350) | 117 (83 to 583) |
| Longest frame gap in descent | 167 (50 to 217) | 50 (50 to 83) |
| Longest frame gap during 20 s on the ground | 50 (33 to 50) | 50 (33 to 67) |
| takeoff-hold | 295 (202 to 341) | 118 (103 to 594) |
| to-ground | 206 (69 to 274) | 76 (65 to 88) |
| near-pack at start | 241 (230 to 482) | 89 (84 to 165) |
| near-pack at takeoff | 186 (96 to 218) | 31 (23 to 106) |
| near-pack before landing | 164 (31 to 237) | 35 (32 to 54) |
| globe-build | 48 (35 to 92) | 63 (30 to 85) |

The first flight without a delay was the outlier with a gap of 583 ms at takeoff. The other nine stayed between 83 and 167 ms. The globe build had a higher median without a delay, but it runs in the background and to-orbit stayed equal (64 and 65 ms). Frame gaps while the world loads were not comparable, because recording started at different times.

## First steps of a world

The first frames after loading run code that nothing has called before. In ten recorded starts on the reference machine, the gap after the first terrain frame was 237 to 406 ms, and 146 to 193 ms with precompiled code. The client therefore compiles the walking loop in the background from the moment its window opens, so this usually happens while the player still chooses a world. `CodePreparation` follows the direct calls, so there is no list of methods to maintain. Proofs, flights and dialogs are left out.

`WYU_PREPARE_CODE=off` restores the previous start for comparisons. With `WYU_WP13_MEASURE=on`, `prepare-code` measures the background work and `first-steps` the time from the loaded terrain to the third step, with the methods compiled in it.

The plant models, the globe plan and the tables of the planet recipe are the same for every planet. They are built in the background at the same time, so opening a world no longer builds them. `WYU_PREPARE_CODE=off` turns this off too. Container with four cores and no GPU, five new processes each, from creating the planet to the first planned step with 600 ms of waiting in place of the graphics start:

| Median (range) in ms, seed 42 | Before | Prepared |
| --- | ---: | ---: |
| Far Horizon | 859 (856 to 871) | 756 (749 to 759) |
| Summit Sea | 980 (969 to 986) | 771 (761 to 777) |

The background work takes about 205 ms there. With `WYU_WP13_MEASURE=on`, `prepare-world` measures it, `world-setup` the time from the chosen world to the graphics start, and `graphics-start` the start itself. The gain on the reference machine is not measured yet.

## Globe build without a window

After a Release build of the client, this command times the production globe build without a window or GPU, with `40` as the number of pairs:

```
dotnet run --project scripts/OrbitGroupProbe -c Release -- --globe-build artifacts/bin/WorldsYetUnseen.Client/release/WorldsYetUnseen.Client.dll 40
```

Set `DOTNET_TC_QuickJitForLoops=0` first to match the client. The command alternates builds without and with biomes for generators V1, V2 and V3 and prints p50, p95, allocated bytes including both workers, and digests of geometry and colors. It fails if biomes change the geometry. Ember Caves and Ember Ridges ship without biomes, so their biome column only prices the evaluator. Times are diagnostic. The flight route on the reference machine decides the budgets.

Four CPU container, 40 pairs, engine `0.1.0-dev.52510515456.1`:

| Generator | Seed | Off p50 / p95 (ms) | On p50 / p95 (ms) | p95 change |
| --- | ---: | ---: | ---: | ---: |
| V1 | 42 | 28.81 / 35.51 | 29.14 / 32.30 | -9.0% |
| V1 | 20261111 | 28.86 / 35.39 | 28.90 / 31.61 | -10.7% |
| V2 | 42 | 8.26 / 10.88 | 8.25 / 10.02 | -7.9% |
| V3 | 42 | 11.67 / 20.43 | 11.84 / 20.46 | +0.1% |
| V3 | 20261111 | 12.62 / 14.90 | 11.67 / 14.91 | 0.0% |

Each build allocates about 2.56 MB in total, the same with and without biomes. The medians differ by less than the noise between runs.
