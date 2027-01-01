# WP15 · Far Horizon sunlight and terrain shadows

The near view uses the Package E simulation tick and interpolation fraction
for sunlight. With Package G active, the sky disk supplies the exact direction
used by the terrain. The biome RGB is the material color. The light is split
into ambient and direct so the material is multiplied once. The
direct share ramps from zero at the horizon to its full strength at an elevation
sine of 0.12. [Color of the light](#color-of-the-light) has the values. At night ambient stays at the
Package E floor of 0.18 and the shadow passes are disabled. Fog still follows
terrain shading. The orbital globe has no surface normals. It takes the
brightness of level terrain below the camera, so that takeoff and landing do
not change the daylight. Ember Caves keeps its existing presentation.

Sunlight and terrain shadows are on by default. Set `WYU_WP15=off` before the
start to get the previous uniform daylight without shadows. The setting is
never saved. Measurements with limits from the time before shadows set it to
`off` themselves.

## Color of the light

Sunlight is warm and the light in the shade is blue. `SunlightColor` lets the sun pass through the same air that draws
the sky (`ReferenceSky`), so the ground turns orange while the sky does. At noon the sun adds 1.3 and the sky 0.38 to
the ground, so a shadow is about a fifth as bright as the sunlit ground beside it. The gray light before added 0.65
and 0.35, which made shadows weak and the world flat and dark below its sky. The night keeps its brightness of 0.18
and turns slightly blue. Only numbers change, so the shaders and their cost stay the same.

`WYU_SUN_COLOR=off` before the start brings the gray light back. Ember Caves, the Orbit Demo and the twilight preview
keep their own light. Clouds do not dim the sun yet.

## Shadows of trees and rocks

Trees, rocks and scree cast shadows on the ground when **Tree and rock shadows** under **Settings > Sky and hills** is
on, or with `--preview-prop-shadows`. It is off by default. In Summit Sea ferns, bushes and fallen trunks cast shadows
too. Grass, ground cover, blocks, loose rocks and the stones in caves cast none, and no plant or rock receives a shadow. The shadows
use the two existing cascades, so they reach as far as the terrain shadows and vanish with them at night and with
`WYU_WP15=off`. The meshes keep their darkened foot in both states. The limits of the engine and its measurements are
in `docs/wp15-cascades.md` of Groundwork (DaveBeusing/Groundwork#113). Frame time in the game on the reference machine
is NOT RUN. `WYU_WP16_DRAW_PEAK=1` also prints the most props and draws in the shadow maps, and `--scene-view
open-valley-shadows` shows the same picture as `open-valley` with these shadows.

## Sunlight on plants and rocks

Trees, rocks, grass and other plants have a sunlit and a shaded side. They follow the same sun as the ground, so they
darken where they turn away from it and at night. Without it they stay as bright at night as by day, because their
colors then get no light of the time of day. On by default since 1 January 2027, when the owner asked for a realistic
world after playing. `WYU_PROP_SUNLIGHT=off` before the start turns it off, and `WYU_WP15=off` removes it with the
light of the terrain. The engine takes the direction of each triangle in the pixel shader (`VolumeCamera.PropSunlight`,
`docs/architecture/prop-sunlight.md` in Groundwork). Meshes with their own maps already followed the sun and do not
change. Cave worlds always use it for the sun and the lamp. Plants and rocks receive no shadows. Rocks and scree normally hold light from above in their colors. With this option they do not,
because they would get it twice. On the reference machine it added no measurable GPU time on 1 January 2027.

## Fine structure

Ground and cave walls have a fine structure of bumps and brighter and darker patches with cells from 67 cm down to
1 cm. It is on wherever the sunlight or the light of a cave applies. `WYU_TERRAIN_GRAIN=off` before the start leaves
both smooth, and `WYU_WP15=off` removes it with the light. The engine draws it in the pixel shader
(`VolumeCamera.TerrainGrain`, `docs/architecture/terrain-grain.md` in Groundwork). It fades out with distance and
changes no shape, collision or saved data. Ground with terrain textures ignores it.
`--preview-tree-cutouts` loads them, and with it scene views such as `detail`, `banner` and `open-valley`.

The top byte of the ground color is its strength. Rock, soil, grass, the floor of forests and cave walls show all of
it. In Summit Sea sand shows 45 % and snow 30 %, because the same bumps look dirty on bright ground. The strength
blends with the same shares as the colors, see `ReferenceClimate.Surface`. `Color` stays opaque, and the globe uses
only that one.

On the reference machine an engine build of 31 December 2026 needed 0.06 ms more GPU time for each picture of open
ground and 0.10 to 0.20 ms more where a cave wall filled it. In the cave the GPU ran at 230 to 1,070 MHz. All with full
strength at 1920 x 1080. Time and look of this version in the game are NOT RUN.

## Ground textures

*Settings, Image quality, Ground textures* gives the ground of Far Horizon and Summit Sea real grass, forest floor, rock, sand, snow and
gravel, and cave walls real rock, in place of the fine structure, from the next time a world opens. It is off by default until GPU time and look are
approved. `WYU_GROUND_TEXTURES=on` or `off` before the start replaces the setting. `WYU_TERRAIN_GRAIN=off` and `WYU_WP15=off` remove both.

`GroundTextures` computes six textures of 512 x 512 texels at the start, in parallel to the window. They need no file and
no license. They hold slope, lightness and height but no color, so the ground keeps the color of its climate and looks the
same from far away. `ReferenceClimate.WithGroundKinds` names two kinds and their share in the top byte of the ground color:
the climate zone gives grass, soil, sand or gravel, and the floor of forests, beaches, steep rock and snow cover it with
the same shares as the colors. Far Horizon has no climate. There meadow shows grass, steppe grass and soil, highland rock
and gravel, and steep ground rock. Caves show rock, and gravel where dust lies
on the floor (`CavePlanet.ShowGroundKinds`); ore and coal keep their colors. The engine draws them (`VolumeCamera.GroundTextures`,
`docs/architecture/terrain-ground-textures.md` in Groundwork). They take 8.4 MB of GPU memory. Shape, collision and saved
data stay the same.

## Windows checks

Set WYU_WP15_PROBE=route and run the Release client with
--volume-smoke 42 hardware or --volume-smoke 20261111 warp.
The route derives midday, low sun and night ticks from the canonical spawn,
looks at fixed poses while moving 4 m along the heading at low sun, turns
from −0.70 to +0.70 rad, and checks presentation after rebasing to an origin
24 m ahead and adding a brush 6 m ahead. The route checks sky and light
inputs plus presentation sequence and terrain revision. The Groundwork
renderer tests cover the shadow pixels at the cascade split and the exact
first presented terrain edit. The WYU route checks do not measure rebase
edge displacement in pixels.

Run scripts/Test-ReferenceSky.ps1 for the flight handoff and Continue. The flight
smoke output includes a WP15 LANDED row for comparing the restored lighting
to the landing pose and tick.

## Performance capture

The published limits apply to the default. The reference measurement and the
installed check on AEROG at the end of this page cover them.

Build the Release client and run

    pwsh scripts/Measure-ReferenceSunlight.ps1 -Assembly <client.dll> -OutputDirectory <new directory>

The client reads the frame, terrain and per-cascade GPU time from the
diagnostic hooks of the pinned Groundwork package, so the measured renderer
is the shipped one. The replay uses seed 42, 1920 × 1080 windowed, five paired
runs, 40 warm-up frames per phase and 400 captured frames per run and variant.
The off/on order alternates. The script checks the GPU budgets per run and
pooled, and returns a failure if any of them is exceeded. It does not measure
cascade CPU time, allocations or shadow memory.

The results below, up to the moving-sun replay, came from earlier packages
with a renderer patched by one of the scripts/groundwork-wp15-*.patch files.
Those patches also recorded CPU time, allocations and memory.

This workstation evidence is separate from WP11 reference and production
qualification. A GPU command-list interval excludes DXGI Present and DWM.
The shadow allocation counter reports the two committed depth map
allocations. The native geometry counter records prepared mesh buffers.
Packed normals add four bytes per terrain vertex in the pinned renderer.

## Workstation results

Windows x64 Release, RTX PRO 5000 Blackwell Laptop (32.0.15.9653),
Core Ultra 9 285HX (24 cores), approximately 64 GiB RAM, 1920 × 1080
windowed DXGI flip-discard with Present sync interval 1. Each row pools
2,000 frames per variant across the five paired runs.

| Phase | Extra terrain GPU p95 / p99 (ms) | Shadow passes p95 / p99 (ms) | GPU frame delta p95 / p99 | Cascade CPU p99 (ms) |
| --- | ---: | ---: | ---: | ---: |
| Midday | 2.6713 / 2.7045 | 2.4668 / 2.4931 | +114.48% / +103.77% | 0.0485 |
| Low sun | 2.6735 / 2.7314 | 2.4689 / 2.5134 | +118.58% / +135.98% | 0.0536 |
| Quick turn | 2.6782 / 2.7134 | 2.4696 / 2.4938 | +118.42% / +120.97% | 0.0329 |

Both GPU gates failed in all three pooled phases. Cascade CPU and managed
allocations passed on this route, with no measured heap bytes per warmed
shadow frame. The two maps totalled 8 MiB and issued at most two depth
draws per frame on this resident set. No additional mesh buffer was
prepared in any sampled phase. The route does not independently count
brick requests or exercise streaming pressure and retained maps at peak.

Both seeds passed the published edit and rebase route on WARP and NVIDIA
with Debug Layer and DRED. WP15-off smoke also passed on NVIDIA. The two-seed
NVIDIA flight and Continue replay matched the landing sunlight and the
Package G sky pixels at both handoffs. Clean locked restore from all ten
archive packages, nine gameplay tests, headless startup and controlled
shutdown passed.

## GPU-local geometry experiment

The original midday run spent 2.475 ms p95 in the two shadow passes.
Supplying an optimized depth-clear value alone measured 2.473 ms p95
on the same fixture. With the same clear value and terrain vertex and
index data in a GPU_UPLOAD heap, the passes measured 0.534 ms p95 in the
profiling run. The result points to mesh fetch from the original upload
heap as the dominant cost. The prototype checks OPTIONS16 and falls back
to UPLOAD where GPU_UPLOAD is unsupported. It preserves geometry size,
cascade dimensions, filtering and residency selection. Both A/B variants
use the same heap policy so the relative comparison isolates WP15.

Apply scripts/groundwork-wp15-optimized-timestamps.patch in place of the
original timestamp patch to reproduce the candidate. The WYU shipping
pin remains 0.1.0-dev.43505500368.1. The optimization is an experimental
Groundwork patch pending package integration.

Five new paired NVIDIA replays used the same 1920 × 1080 Release route,
seed, driver and warm-up. Each pooled phase has 2,000 frames per variant.

| Phase | Extra terrain GPU p95 / p99 (ms) | Shadow passes p95 / p99 (ms) | GPU frame delta p95 / p99 | Cascade CPU p99 (ms) |
| --- | ---: | ---: | ---: | ---: |
| Midday | 0.7356 / 0.7631 | 0.5298 / 0.5572 | +24.57% / +23.31% | 0.0312 |
| Low sun | 0.3836 / 0.3852 | 0.1782 / 0.1787 | +15.73% / +15.64% | 0.0749 |
| Quick turn | 0.3926 / 0.3939 | 0.1792 / 0.1797 | +16.08% / +16.08% | 0.0423 |

The absolute 1.5/2.0 ms gate held in every phase and pair. The pooled
relative +10%/+15% gate failed in all phases, with midday the largest
remaining gap. Both maps still total 8 MiB. The warmed cascade section
allocated zero managed bytes and issued at most two depth draws per frame
with zero mesh rebuilds on the measured route. All six focused Groundwork
shadow tests passed with the candidate, including WARP and NVIDIA
Debug Layer/DRED readback and the first Present after an edit.

## Reuse of identical cascade projections

The GPU-local run still redrew two maps on every frame. The noon pass
p95 was 0.530 ms, versus 0.178 ms at low sun. The next candidate keeps one
rendered projection per cascade and skips recording a depth pass when
the installed mesh object and light transform are identical. No extra
depth maps are allocated. A replacement mesh invalidates both entries;
a changed transform redraws its cascade. A quick turn still redraws
when it changes a snapped projection. The terrain shader also opts into
early depth/stencil rejection.

Apply scripts/groundwork-wp15-cached-timestamps.patch instead of the earlier
timestamp patches to reproduce this candidate. Five 1080p NVIDIA A/B
pairs again contributed 2,000 samples per variant and phase.

| Phase | Extra GPU p95 / p99 (ms) | GPU frame delta p95 / p99 | Pooled budgets |
| --- | ---: | ---: | --- |
| Midday | 0.1587 / 0.1753 | +5.53% / +7.44% | Pass |
| Low sun | 0.1581 / 0.1613 | +6.36% / +9.32% | Pass |
| Quick turn | 0.1661 / 0.1702 | +6.73% / +7.22% | Pass |

All absolute gates passed. The relative p99 gate failed for low sun in
pair 1 (+29.63%) and turns in pairs 3 and 5 (+15.68%, +15.73%).
The longest affected samples with terrain spikes had zero depth draws
and timestamp intervals of at most 0.000064 ms around shadow recording.
Several showed terrain intervals above 1.3 ms. The samples locate
these spikes outside cascade rendering; the timestamp intervals do not
identify the source of the stalls. The instrumented candidate passed all
six focused shadow tests on WARP and NVIDIA, including edit-first-Present
pixels. The production package pin remains the original verified archive.
These results do not qualify continuously changing shadow transforms.

## DxgKrnl correlation capture

The calibrated candidate logs six raw GPU markers with PID, logical
submission fence, sequence and the direct-queue GPU/QPC clock anchor.
Apply scripts/groundwork-wp15-calibrated-timestamps.patch in place of the
previous patch. Run scripts/Trace-ReferenceSunlight.ps1 with the instrumented
client from an elevated PowerShell. It captures WPR GPU activity and
writes markers-qpc.csv alongside the ETL and replay logs. The logical
fence identifies a renderer submission within that run.

Five timestamp-only 1080p NVIDIA A/B pairs reproduced individual
relative p99 failures in midday pair 4 (+16.86%), low sun pair 5
(+20.71%) and turns in pairs 4 and 5 (+15.87%, +15.84%). Pooled GPU
budgets passed. Large terrain timing spikes also occurred with WP15
disabled, including 2.314 ms in the low-sun off variant. Some long
frames had normal terrain timing. The marked intervals therefore do
not establish an expensive shadow pass or identify a scheduler cause.

The local Windows session denied both WPR GPU and direct DxgKrnl ETW.
The elevated trace and causal fix are pending.

## DxgKrnl trace and independent repeat

The administrative capture dxgkrnl-20261113-225931 contained no ETW
event loss. All five pairs passed both GPU budgets. The maximum individual
relative deltas were +9.45% p95 and +9.67% p99. Calibrated markers still
showed isolated long frames in both variants. For example:

| Frame | GPU frame / terrain (ms) | DxgKrnl correlation |
| --- | ---: | --- |
| Pair 2 on, sequence 480 | 20.025 / 0.273 | A DWM DMA packet started before the frame and completed during it. |
| Pair 5 off, sequence 110 | 8.635 / 6.176 | Two DWM DMA completions overlap the terrain interval. |
| Pair 5 on, sequence 57 | 9.408 / 0.277 | A DWM DMA completion falls before terrain start, inside the frame. |
| Pair 1 off, sequence 128 | 4.517 / 0.105 | A DMA packet submitted under ChatGPT.exe completed inside the frame. |

These samples place much of the excess outside shadow recording and show
that long terrain intervals can also occur with WP15 off. The DxgKrnl
events establish overlap, but do not establish which engine scheduling
decision or dependency delayed WYU. No corrective renderer change was
made on the basis of this trace.

A separate five-pair 1080p repeat with the same calibrated NVIDIA build
and WPR inactive passed both pooled budgets. Low sun in pair 4 remained
just above the individual relative p99 limit at +15.11%. The absolute
budget passed in every pair and phase.

| Phase | Extra GPU p95 / p99 (ms) | Relative p95 / p99 |
| --- | ---: | ---: |
| Midday | 0.1584 / 0.1612 | +6.22% / +5.26% |
| Low sun | 0.1578 / 0.1603 | +6.37% / +6.31% |
| Quick turn | 0.1658 / 0.1686 | +6.72% / +6.79% |

### Queue and fence attribution in the existing trace

Joining hardware-queue rundown to context and device rundown identifies
kernel queue 18446609420371416192 as DWM PID 2616, node 0, on the same
adapter and node as WYU's render context. Queue 18446609420346973520
belongs to CSRSS PID 1848, also on node 0. The DMA submit event can carry
a different PID from the device owner. The earlier ChatGPT.exe
observation describes the submit event, while DWM owns that queue.

| Replay / sequence | GPU frame / terrain (ms) | Nearby control frame / terrain (ms) | Queue evidence |
| --- | ---: | ---: | --- |
| 2-on / 480 | 20.025 / 0.273 | 477: 2.689 / 0.262 | DWM node-0 DMA progress fence 48928781 starts 0.548 ms before frame begin and completes 18.786 ms into the frame. |
| 5-off / 110 | 8.635 / 6.176 | 108: 2.560 / 0.107 | DWM progress fences 48946777 and 48946784 complete within the terrain timestamp window. |
| 5-on / 57 | 9.408 / 0.277 | 56: 2.837 / 0.261 | DWM progress fence 48948828 completes inside the frame, before terrain begins. |

For 5-off/110, the DWM wait packet on node 0 uses DxgSyncObject
18446609422247064512 at value 1950167. It retires at QPC 3424415444078.
The WYU present-side wait uses DxgSyncObject 18446609421330338544 at
value 110 and retires at QPC 3424415464252, after the GPU frame-end
marker. The WYU present-side wait on 2-on/480 similarly retires after
the frame-end marker. These packets use distinct sync objects. The
preceding normal 2-on/477 frame also has the same three WYU GPU wait
contexts and the same wait-object pointer as the slow frames. The
captured wait event does not expose per-object target values for that
array. No matching DWM-to-WYU wait/signal edge was established.

The shared-node DWM queue is the recurring overlap in these examples.
This supports a scheduling-contention hypothesis for both variants.
The ETL does not show that the DWM packet occupied the engine for its
entire timestamp window or establish which dependency delayed WYU.
No additional replay or renderer change was made for this trace review.

### Composed Flip versus Hardware Composed Independent Flip

PresentMon 2.6 decoded presentation modes offline from the same NVIDIA
1080p ETL. The border-decorated window switched modes during the trace.
The measured midday ranges contain both modes with shadows off and on.
Low sun and turns contain only Independent Flip after warm-up. Results
compare observed presentation modes within one capture.

The join uses the WYU PID, the preceding DxgKrnl present-side wait packet
whose fence value matches the frame sequence, and the nearest PresentMon
CPU start within -0.1 to +0.5 ms of that wait. It admits each Present once.
11,980 of 12,000 measured frames matched. DWM overlap means a matching
start/end DMA progress-fence interval on the identified DWM node-0
queue intersects the calibrated GPU frame. Counts cover that queue alone.

| Midday shadows | PresentMon mode | Frames | Frame GPU p99 (ms) | DWM overlaps | Frames above 3.8 ms |
| --- | --- | ---: | ---: | ---: | ---: |
| Off | Composed: Flip | 329 | 2.7162 | 0 | 0 |
| Off | Hardware Composed: Independent Flip | 1,671 | 2.5658 | 3 | 3 |
| On | Composed: Flip | 320 | 2.9012 | 1 | 1 |
| On | Hardware Composed: Independent Flip | 1,680 | 2.7273 | 2 | 2 |

Midday p99 is 5.5% lower off and 6.0% lower on in the Independent Flip
samples. Overlaps are too sparse to establish a reduction, and slow
frames persist in that mode. In particular 5-off/110 (8.635 ms) is
Independent Flip and overlaps DWM; 5-on/57 (9.408 ms) is Composed Flip
and overlaps DWM. The 20.025 ms 2-on/480 frame is also Independent Flip
but is in the low-sun warm-up and excluded from the table.

Independent Flip-only p99 off/on is 2.5311/2.6918 ms at low sun
and 2.5366/2.7067 ms during turns. The observed comparison is sensitive
to when Windows promoted the window and how much background work was
present. It does not isolate the presentation mode as the cause of
the lower p99. No new trace or display configuration was needed for
this within-capture comparison.

### Separate flip captures

The flip-comparison runner records separate ETLs with the same 1080p
client build and shadow-off/on route. The composed run uses a static
layered panel over the game client to request composition. The independent
run leaves the client unobstructed. PresentMon decodes both ETLs offline.
Windows can choose a different mode even when the intended setup is active.
Use only frames with the matching decoded presentation mode and report any
promotion or fallback. The layered panel itself is an additional compositor
input in the composed run. Keep the desktop quiet and use the same NVIDIA
output for both runs.

Run scripts/Trace-ReferenceSunlightFlipComparison.ps1 from elevated PowerShell
with the calibrated client and PresentMon paths and a fresh output directory.
The client must include the flip probe and the calibrated renderer DLL.
The two recording folders include raw ETL, PresentMon output, calibrated
GPU markers and both shadow variants. The runner prints a completion line
after both recordings have been saved. The separately recorded comparisons
are pending.

### Separate 1080p NVIDIA captures

Both ETLs from flip-20261113-232826 decoded without event loss. The
layered panel did not hold Composed Flip. PresentMon reported 12,150 of
13,200 presents as Hardware Composed: Independent Flip in the requested
Composed capture and 12,151 of 13,200 in the requested Independent capture.
All other presents were Composed Flip. Compare the actual modes within
each capture. The two captures do not form a controlled mode A/B.

The PID/sequence/present-wait join matched 11,955/12,000 warmed frames in
the panel capture and 11,979/12,000 in the unobstructed capture. Per-trace
device and hardware-queue rundown identifies DWM Node 0 on the WYU adapter.
Overlap counts use paired DMA start/end events for those queues.

| Capture | Shadows | Midday p99 Composed / Independent (ms) | DWM overlaps Composed / Independent |
| --- | --- | ---: | ---: |
| With panel | Off | 2.7168 / 2.5716 | 0/305 / 6/1,670 |
| With panel | On | 2.8823 / 2.7267 | 2/325 / 0/1,675 |
| Unobstructed | Off | 2.6392 / 2.5661 | 0/310 / 1/1,690 |
| Unobstructed | On | 2.8066 / 2.7271 | 0/319 / 2/1,681 |

The observed midday p99 is lower under Independent Flip in all four
comparisons. Overlap counts show no consistent decrease. The panel capture
includes a 19.4828 ms Independent Flip frame with shadows off and DWM
overlap, as well as a 9.2853 ms Composed Flip frame with shadows on and DWM
overlap. Low sun and turns had only Independent Flip among matched frames,
with zero DWM overlaps in either capture. Their p99 values were effectively
unchanged across captures: about 2.531/2.692 ms off/on at low sun and
2.536/2.707 ms during turns. These observations do not establish that
changing the presentation mode reduces DWM overlaps or long-frame risk.

The clipped-window capture flip-clip-20261113-235034 saved successfully.
The ETL has zero reported event loss and 13,220 WYU DXGI Present starts
and matching counts of Present stops and DxgKrnl PresentHistoryDetailed
starts. PresentMon classified only DWM output even with its process filter
removed. Treat the WYU presentation mode in this capture as unverified.
The capture wrapper now preserves the ETL and continues after a missing
PresentMon export. Its Modes parameter can resume only the missing arm.

### Clipped and unobstructed 1080p captures

Both captures in flip-clip-20261113-235034 decoded with zero reported
ETW event loss. In the unobstructed arm, PresentMon exported 12,148
Hardware Composed Independent Flip and 1,052 Composed Flip presents
for the WYU PIDs. In the clipped arm, no WYU presents were classified
by PresentMon. Raw DxgKrnl records 13,220 PresentHistoryDetailed starts
with Model 2 (redirected flip), matching the DXGI start and stop counts.
That token model identifies the presentation submission path. It does
not establish the eventual scan-out mode for each frame.

The following comparison uses all warmed GPU markers (2,000 frames
per row and arm). Counts include frames intersecting at least one
matched DMA interval from a DWM Node-0 hardware queue on the WYU
adapter. Queue ownership was resolved independently from each ETL.

| Phase | Shadows | Clipped p99 (ms) | Unobstructed p99 (ms) | Clipped / unobstructed DWM overlaps |
| --- | --- | ---: | ---: | ---: |
| Midday | Off | 10.8545 | 2.6546 | 48 / 7 |
| Midday | On | 4.7986 | 2.8093 | 19 / 3 |
| Low sun | Off | 10.8596 | 2.5315 | 43 / 0 |
| Low sun | On | 4.8991 | 2.6918 | 15 / 0 |
| Turn | Off | 4.9279 | 2.5360 | 18 / 0 |
| Turn | On | 3.4224 | 2.7068 | 13 / 0 |

Within the unobstructed trace, mode-verified midday p99 for
Composed versus Independent Flip was 2.6987 versus 2.5658 ms
off and 2.8305 versus 2.7275 ms on. DWM overlap counts were
4/309 versus 3/1691 off and 0/323 versus 3/1677 on. All
classified low-sun and turn frames used Independent Flip. Twenty
turn samples lacked a matching PresentMon row and were excluded
from mode-specific comparisons only.

The unobstructed arm had lower p99 and fewer DWM overlaps for both
shadow states. Because the clipped arm has no per-present scan-out
classification, this is a comparison of the two window setups.
The lower clipped-arm p99 with shadows enabled is an observation
across separate wake and scheduling windows, not evidence that
shadows speed up rendering.

## Verified archive with GPU-local meshes and cascade reuse

The consumer pins 0.1.0-dev.43527092534.1, produced by green Groundwork
master 20871f43a809aa81c6347e4ab93b163fca9df1df (Windows CI 43527092534,
attempt 1). Fresh locked restore of all ten packages, nine gameplay tests,
headless startup and controlled shutdown passed.

Five Windows Release A/B pairs used the existing seed 42 and three-phase
replay at 1920 × 1080 on the NVIDIA RTX PRO 5000 Blackwell Laptop. The
qualification copy used the exact producer source with the
scripts/groundwork-wp15-archive-timestamps.patch instrumentation applied via
git apply --unidiff-zero. Only the measured copy used that DLL. It retains
the merged renderer and adds timing and counters, without the experimental
early-depth shader attribute or optimized clear from the previous probe.
Each pooled phase contains 2,000 samples per variant.

| Phase | Extra GPU p95 / p99 (ms) | Relative GPU frame p95 / p99 |
| --- | ---: | ---: |
| Midday | 0.1585 / 0.1623 | +5.92% / +7.49% |
| Low sun | 0.1579 / 0.1617 | +6.36% / +15.02% |
| Turn | 0.1661 / 0.1696 | +6.72% / -6.89% |

The absolute 1.5/2.0 ms budget passed in all pairs and phases. Relative
p95 passed everywhere. Relative p99 exceeded +15% in midday pair 3
(+83.45%) and low-sun pair 2 (+28.83%); the pooled low-sun result also
missed at +15.02%. The timing-only run does not establish the cause
of these outliers. The flip investigation stays closed.

### Outlier review and five-pair repeat on the pinned source

At midday in pair 3, the fifth-slowest shadow-on sample (344) set p99:
4.9375 ms frame, 2.3657 ms terrain, zero cascade draws. The maximum
(sample 21) reached 15.2769 ms with 12.7665 ms inside the terrain
timestamp interval. Two other slow samples had ordinary terrain
intervals of approximately 0.25 ms. At low sun in pair 2, sample 305
set shadow-on p99 at 3.2638 ms with 0.2615 ms terrain and zero cascade
draws. The largest shadow-off frame in that phase took 4.5345 ms, of
which 2.1129 ms fell inside its terrain interval.

These timestamps locate the delays relative to the draw markers.
They cannot distinguish extra GPU execution from queue interruption
without a simultaneous scheduler trace. Prior DxgKrnl overlap findings
are from different runs. No renderer fix is claimed.

A fresh set of five 1080p NVIDIA pairs used the same WYU binary and
same timing-only renderer built from the pinned 20871f4 archive source.
All 15 individual phase checks and all three pooled phase checks passed
both GPU budgets. The previous excursions did not recur at p99.

| Phase | Extra GPU p95 / p99 (ms) | Relative GPU frame p95 / p99 |
| --- | ---: | ---: |
| Midday | 0.1583 / 0.1610 | +6.22% / +4.61% |
| Low sun | 0.1577 / 0.1596 | +6.37% / +6.31% |
| Turn | 0.1658 / 0.1684 | +6.74% / +6.64% |

### Moving-sun review replay

The corrected replay advances the accepted sun tick every frame and
alternates exact and half-tick samples. The turn phase oscillates
between +/-0.70 rad with a 24-frame period. Both variants use the same
route and pinned Groundwork 0.1.0-dev.43527092534.1 source; the probe DLL
adds timestamps and counters. All five 1080p NVIDIA pairs rendered
cascades in 400/400 measured frames per enabled phase and 0/400 with
WP15 disabled. Present mode was not independently classified in this
timestamp-only replay.

| Phase | Extra GPU p95 / p99 (ms) | Relative GPU frame p95 / p99 |
| --- | ---: | ---: |
| Midday | 0.7508 / 0.7914 | +29.62% / +25.98% |
| Low sun | 0.3782 / 0.3805 | +15.59% / +15.67% |
| Repeated turns | 0.3816 / 0.3852 | +15.55% / +15.75% |

The absolute GPU budget passed in all pairs and phases. The relative
GPU budget failed in every pair and phase. WP15 is opt-in via
WYU_WP15=on pending performance qualification; the default preserves
Package E lighting.

### Repeat with the shipped renderer · 29 December 2026

WYU dba3af8 with the unmodified package 0.1.0-dev.52481456686.1 ran the
moving-sun replay on the RTX PRO 5000 Blackwell Laptop (driver 32.0.15.9653,
Balanced power plan, mains power). All ten client runs passed and both
cascades were redrawn in every enabled frame.

| Phase | Extra GPU p95 / p99 (ms) | GPU frame off p50 / p95 (ms) | GPU frame on p50 / p95 (ms) | Relative p95 / p99 |
| --- | ---: | ---: | ---: | ---: |
| Midday | 0.0665 / 0.3180 | 0.3779 / 0.4044 | 0.4387 / 0.4724 | +16.83% / +65.19% |
| Low sun | 0.1940 / 0.4003 | 0.3671 / 0.4711 | 0.4043 / 0.6076 | +28.97% / +60.71% |
| Repeated turns | 0.1789 / 0.4168 | 0.3661 / 0.3766 | 0.4137 / 0.5640 | +49.74% / +85.45% |

The pooled absolute 1.5/2.0 ms budget passed in every phase. The pooled
relative budget failed in every phase. Two of the 15 individual phase checks
passed both budgets. The median frame grew by 0.04 to 0.06 ms.

The frame without shadows now takes about 0.38 ms, against about 2.5 ms in
the earlier replays, so the relative p95 limit leaves about 0.04 ms. The
pairs scatter from -15% to +101% at p95. The GPU was mostly idle during the
run: nvidia-smi showed a median clock of about 245 MHz and 4% load, against
about 2,600 MHz in the synthetic Groundwork benchmark. The samples cannot be
matched to single frames, so the clock is a possible cause of the scatter,
not a proven one. Cascade CPU time, allocations and memory were not measured.
WP15 stays opt-in.

The owner removed the relative limits on 29 December 2026 after this run.
The absolute 1.5/2.0 ms limits and all CPU, memory and work limits remain.
The script still reports the relative change, but no longer fails on it.

### Pressure route with terrain shadows · 29 December 2026

`Measure-WyuR09.ps1` ran the protected route with and without
`-TerrainShadows` on the same laptop (driver 596.53, Balanced power plan).
Each side has the Normal and Retry cohorts with one warm-up and five measured
starts. All 24 starts passed on the first attempt and no value exceeded a
limit of the runner. WYU was 189afed with package 0.1.0-dev.52510515456.1.

Values are p50 / maximum in ms over the five measured starts:

| Path and interval | Limit | Normal off | Normal on | Retry off | Retry on |
| --- | ---: | ---: | ---: | ---: | ---: |
| Movement, publishing worker | 1500 | 97.5 / 113.6 | 131.5 / 225.5 | 101.5 / 125.3 | 128.4 / 303.5 |
| Movement, full route | 3000 | 242.7 / 248.3 | 303.0 / 349.1 | 255.7 / 300.9 | 294.6 / 456.9 |
| FirstEdit, publishing worker | 1550 | 68.9 / 72.4 | 75.8 / 85.3 | 70.0 / 94.3 | 64.1 / 99.4 |
| FirstEdit, full route | 3250 | 104.7 / 114.3 | 117.9 / 127.3 | 108.2 / 133.4 | 102.8 / 152.3 |
| Recovery, publishing worker | 2000 | 55.0 / 58.6 | 64.8 / 73.0 | 64.5 / 67.5 | 56.7 / 85.5 |

Both 50 ms intervals stayed at or below 3.2 ms on every path. The shadow maps
held 8 MiB at the Movement and FirstEdit checkpoints, with nothing retained.
The CPU, native, upload and retirement peaks were the same with and without
shadows. No terrain, jobs or GPU resources remained after shutdown.

- The Movement worker was slower and more scattered with shadows. All starts
  without shadows ran first. The alternating run below did not confirm it.
- Recovery ran without shadows. The route starts at noon and lands after sunset
  (tick 29664, no direct sunlight), so the near renderer of the return never
  created shadow maps. The sunlit return below covers this case.
- The client ran from an unmodified copy of the installer payload, checked
  against the installer manifest. It was not installed.
- Someone used the laptop for about ten seconds during the series with shadows.
- This is workstation evidence. The WP11 reference computer was not measured.

Result archives: without shadows SHA-256
`da8062dc216b6197e07c17df34e17dc64f290a9cdac9234a7864aa538482bf70`, with shadows
`c5823dc9b3a0958375c09d26def433a5f0c673aec321185f5a2ce201a9ad0999`.
WP15 stays opt-in.

An alternating run checked the slower Movement worker: twelve calls in the
order off, on, on, off (three times), 24 starts, Normal cohort. All passed.

| Movement worker | Off | On |
| --- | ---: | ---: |
| Median of 12 starts (ms) | 101.2 | 111.0 |
| Maximum (ms) | 162.4 | 173.6 |

The mean difference was 7.1 ms (two-sided rank test p = 0.59), against 43 ms
in the series above. Shadows were slower in six of twelve neighbouring pairs
and faster in six. The run shows no slowdown from shadows, but it cannot rule
out a small one: the laptop was in use during all twelve calls, and single
starts ranged from 83 to 174 ms. A long plan stage also occurred without
shadows.

### Sunlit return · 29 December 2026

`-SunlitReturn` starts the same route at tick 17000, so the sun is up at the
start and at the landing (tick 37664, direct light 0.65). WYU 02a9df3 with
package 0.1.0-dev.52559597012.1 ran 24 starts on the same laptop in the order
Normal off, Normal on, Retry on, Retry off, each with one warm-up and five
measured starts. All starts passed on the first attempt and no value exceeded
a limit of the runner. Values are p50 / maximum in ms:

| Path and interval | Limit | Normal off | Normal on | Retry off | Retry on |
| --- | ---: | ---: | ---: | ---: | ---: |
| Movement, full route | 3000 | 262.3 / 277.8 | 237.8 / 258.9 | 213.6 / 280.7 | 276.5 / 331.1 |
| FirstEdit, full route | 3250 | 109.2 / 130.2 | 108.3 / 127.0 | 94.6 / 118.7 | 127.8 / 175.5 |
| Recovery, publishing worker | 2000 | 58.5 / 66.1 | 51.4 / 63.2 | 62.7 / 64.8 | 65.3 / 78.4 |
| Recovery, handoff to BeginTick | none | 52.2 / 59.0 | 58.8 / 59.9 | 58.0 / 67.3 | 63.6 / 94.9 |

Both 50 ms intervals stayed at or below 4.5 ms on every path. In all twelve
starts with shadows, the renderer of the return created two shadow maps
(8 MiB) and released them at shutdown. Without shadows it created none.

- The maps appear with the first shadowed terrain frame, after both Recovery
  checkpoints. The Recovery upload itself therefore never overlaps with
  resident shadow maps.
- The handoff to BeginTick took about 6 ms longer with shadows at the median.
  Five starts per group are too few to confirm this. The interval has no limit.
- There was brief user input in three of the four calls.

Result archives, SHA-256 in call order:
`6dac53e50e325541bcbb5644a77f08881ad863d0186f7a3be63a398be8613b27`,
`455d39ab7f5f6a03748ecc89eba1987a2ad9a2b336d61f41184ffcd9e98e1dc2`,
`a19d1b5a54d1559da9b08e850135281ac6aa1cd419dd6c1ac40dd20a55f10a5e`,
`706544307815cec264b5064db3c7ca5abd1b8a71ca14023fc1a5d50295749f3a`.

### Reference measurement on AEROG · 29 December 2026

The owner accepted AEROG as the replacement for the WP11 reference computer
(i9-10850K / RTX 5070) for the terrain shadow gates on 29 December 2026
([ADR-0011](https://github.com/DaveBeusing/Groundwork/blob/master/docs/adr/ADR-0011-reference-measurement-policy.md)).
It has the same GPU model, an RTX 5070 (`10DE:2F04`, driver 32.0.16.2140), and a newer
CPU, a Core Ultra 9 285K. The CPU results therefore do not cover the older
processor. The power plan was Balanced. WYU was 02a9df3 with package
0.1.0-dev.52559597012.1, Groundwork was its source 9447ca8.

Each measurement ran once. No run failed and no value exceeded a limit.

| 1920 × 1080, 2,000 frames per variant and phase | Limit p95 / p99 | Midday | Low sun | Quick turns |
| --- | ---: | ---: | ---: | ---: |
| Engine fixture, incremental GPU p95 / p99 (ms) | 1.5 / 2.0 | 0.058 / 0.540 | 0.054 / 0.536 | 0.048 / 0.519 |
| Engine fixture, shadow CPU p99 (ms) | 0.30 | 0.161 | 0.149 | 0.146 |
| WYU route, incremental GPU p95 / p99 (ms) | 1.5 / 2.0 | 0.057 / 0.300 | 0.185 / 0.308 | 0.206 / 0.368 |
| WYU route, total GPU change p95 / p99 | report only | +14% / +14% | +19% / +6% | +70% / +23% |

The engine fixture used five pairs of 2,000 frames per phase, the WYU route
five pairs of 400. Shadows allocated 0 bytes per frame and held 8 MiB
(limit 16 MiB).

`Measure-WyuR09.ps1` passed all 48 starts: the stock and the sunlit route,
each off and on, Normal and Retry, with one warm-up and five measured starts
per group. Values are the maximum in ms over the measured starts of both
cohorts:

| Path and interval | Limit | Stock off | Stock on | Sunlit off | Sunlit on |
| --- | ---: | ---: | ---: | ---: | ---: |
| Movement, publishing worker | 1500 | 221 | 217 | 239 | 239 |
| Movement, full route | 3000 | 310 | 297 | 327 | 328 |
| FirstEdit, publishing worker | 1550 | 93 | 56 | 59 | 48 |
| FirstEdit, full route | 3250 | 118 | 82 | 83 | 73 |
| Recovery, publishing worker | 2000 | 46 | 47 | 44 | 41 |

Both 50 ms intervals stayed at or below 2.95 ms. In all twelve sunlit starts
with shadows the renderer of the return released its two maps at shutdown.
Nothing stayed resident in any start.

- The engine p99 is about ten times its p95 in every pair, also in the pair
  without user input. The GPU clock moved between 180 and 2550 MHz during that
  run. This may be the reason, but it is not confirmed.
- Someone used the computer several times during the engine run, for about a
  minute during the first WYU starts and once during the pressure starts.
- The pressure starts used an unmodified copy of the installer payload, checked
  against the installer manifest. The WYU route ran from the Release build.
  NOT RUN: an installed client.

Result archives, SHA-256: engine fixture
`0ac24a2e1c236f3e0214c62aba9a39a202548411edc69bb995f9f030166d31cc`, WYU route
`6f8a353ce373781280dd3618fc1eed4265f5137c3b168539d268e9c8760876eb`, pressure
starts in call order (off Normal, on Normal, on Retry, off Retry; stock, then
sunlit):
`b61cff10f3a52cd5cc1cab9e98e95ea603eb49f5776f8474bfbe07b3ede85239`,
`05fc40d7f5b23fb904ce9e2fa9b22d0e150b1a3add9ff60bb0822fa79f1ec08c`,
`4c912e7d1c77faf82f4f541e1556f3d5ddf12347218a9de917e68e2623e9816e`,
`3ee72139e0ef0ca46b6b805eeb41051837d21f7600295f6f164e9c2edd444b97`,
`3af08a166490bbf325d22b16e3278094e0d1d69b0bdb0827863c1ca9db27b435`,
`ba0fc6c375b1d19c7b3cbd80878ddd4dad4916546284c88b02b61f929829c804`,
`1266ae1cde85d5fad66a5a17e13af906fbf17f15eb45d66825cc78cd8d794a43`,
`7b3f65c97ad915c5c1dbeb271529ba492f0f7ac8c9ad4c7725520dd07ad5c4bf`.
The owner then approved the change of the default on 29 December 2026.

### Installed check of the default on AEROG · 29 December 2026

The first installed check used WYU 9006305 with package
0.1.0-dev.52559597012.1. It stayed within all limits and FAILED on the images:
small dark patches on sunlit terrain, jagged shadow edges and thin stripes
under a low sun. The shadow comparison extended the plane of one terrain
triangle to the neighbouring ones.
[Groundwork #478](https://github.com/DaveBeusing/Groundwork/pull/478) replaced it.

The check then ran again with WYU 8911800 and package 0.1.0-dev.52617988144.1.
Each measurement ran once.

| 1920 × 1080, incremental GPU p95 / p99 (ms) | Limit | Midday | Low sun | Quick turns |
| --- | ---: | ---: | ---: | ---: |
| Engine fixture at Groundwork 2d3c727 | 1.5 / 2.0 | 0.096 / 0.450 | 0.093 / 0.464 | 0.074 / 0.383 |
| WYU route | 1.5 / 2.0 | 0.068 / 0.231 | 0.067 / 0.193 | 0.089 / 0.199 |
| WYU route, total GPU change p95 / p99 | report only | +15.6% / +4.6% | +18.0% / +4.7% | +24.8% / +0.8% |

The engine fixture used five pairs of 2,000 frames per phase, the WYU route
five pairs of 400. In the engine fixture the wider filter raises p95 by 56 to
72%. Shadow CPU p99 stayed at or below 0.142 ms, with 0 bytes allocated per
frame and 8 MiB of maps. The lower WYU values are not a speedup: pairs scatter,
and the package contains other changes.

All 12 pressure starts of the installed client passed. Maximum over the ten
measured starts in ms:

| Path | Publishing worker (limit) | Full route (limit) | 50 ms interval |
| --- | ---: | ---: | ---: |
| Movement | 257 (1500) | 339 (3000) | 1.9 |
| FirstEdit | 95 (1550) | 119 (3250) | 1.6 |
| Recovery | 13 (2000) | no limit | 1.5 |

The installed client drew shadows without a setting, and `WYU_WP15=off`
returned to uniform daylight. It was uninstalled afterwards without leftovers.

Images of the same views before and after the fix:

- PASSED: dark patches, jagged edges and stripes are gone. The shadow of the
  stone block that the flight test places at the start begins at the block and has
  the same darkness, with a slightly softer edge.
- KNOWN DEFECT: fine ribs on the sunlit side of that block, mostly 3 to 9% and in
  places up to 14% darker than their surroundings, with the sun about 10 degrees
  high. The block is about 5 m away, and the narrow ribs are about 6 to 10 cm
  apart, close to one shadow texel. The likely cause is that the smooth normal of a
  steep, coarse shape differs from its triangles. This is not confirmed. Steep
  edges that players build or dig could show the same ribs.
- NOT RUN: plant shadows. No plants are in these views.
- Ground is darker than with `WYU_WP15=off`, also without a visible shadow: about
  30% under a low sun, 15 to 23% under a higher sun and about half on one bright
  slope before landing. The amount did not change with the fix. `off` also
  replaces the sunlight with uniform daylight, which most likely explains it.

There was user input during pairs 2 and 3 of the WYU route and pairs 4 and 5 of
the engine fixture. The median GPU clock was 472 MHz during the WYU route, so
the GPU was far from full load. The ground images come from the Release build,
the flight images from the installed client.

Result archives, SHA-256: engine fixture and shadow tests
`d4aca069f8ee5b9b6274ab33c94dfa33307cb0d7cdba8bd56441eb0043165295`, WYU route
`e27273f3e061e8e940108556301d815e6cd50a021b48772576dc409954a5010d`, pressure
starts `1b3bff0212646a9f7a22796633a4499698832076eead58dc0665b7ef847608e2`, images
`9e64279ea60fafbd77bbc566f326498092dd4e8a60bfa490208e2837be7bc48a`. Installer
`a2385eed92c7a3ea7778f7d1f288d2621e9a63aaaa48e8c0653a810b2f6f26cf`.
