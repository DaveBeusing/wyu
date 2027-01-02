# Scene color output

Refs #67 and DaveBeusing/Groundwork#162. The default output since the owner decision of 26 December 2026. The choice is made at startup and not saved. Players set the exposure with **Brightness** in the [settings](build-bootstrap.md); `WYU_SCENE_EXPOSURE` takes precedence.

The previous display route wrote linear light to the screen without the sRGB encode, so terrain looked too dark and edges were not filtered. Scene color output draws the world into a linear color target. One output pass then applies the exposure, a tone curve, the sRGB encode and an edge filter. See the [engine contract](https://github.com/DaveBeusing/Groundwork/blob/master/docs/architecture/scene-color-output.md).

```powershell
$env:WYU_SCENE_COLOR = '0' # optional, 0 selects the previous display route, default 1
$env:WYU_SCENE_EXPOSURE = '0.8' # optional, above 0 and at most 64, default 1
$env:WYU_SCENE_SMOOTH_EDGES = '1' # optional, 0 or 1, default 1
$env:WYU_SCENE_TEMPORAL = '1' # optional, 0 or 1, default 0
WorldsYetUnseen.Client.exe --new-world
```

To see the effects, add the existing [aurora](volume-aurora-preview.md) and [weather](cloud-weather-preview.md) options:

```powershell
WorldsYetUnseen.Client.exe --volume-aurora --free-test-world --preview-clouds --preview-ground-fog --preview-activity 1
```

Add `--preview-night --sky-view` for the aurora at night. Clouds, aurora and ground fog stay opt-in.

Use **render output** in the console to see the active setting. A change needs a restart.

For an edge-filter comparison, keep scene color enabled and change only
`WYU_SCENE_SMOOTH_EDGES` between `0` and `1`. Use the same seed, position,
camera, clock and exposure in both runs. This isolates the existing spatial
filter while retaining the same exposure, tone curve and sRGB encode. The
console reports both exposure and the edge setting. This option is ignored
when scene color is off; it is not saved.

`WYU_SCENE_TEMPORAL=1` keeps thin and distant geometry steady while the camera moves. It blends each frame with the last one
and then replaces the edge filter. See the
[engine contract](https://github.com/DaveBeusing/Groundwork/blob/master/docs/architecture/temporal-antialiasing.md). The option
is off by default until the owner has compared both pictures in motion. In that comparison, also look at ground edges in front
of smoke and at plants in the wind: edges can still change there from frame to frame, and plants can get softer.

- In a window with more than 1920 x 1080 pixels, the world is drawn at this number of pixels and then enlarged. Clouds, aurora and ground fog need this limit and were missing in large windows before. The image is slightly softer there. Smaller windows are unchanged.
- Biome, fog and material colors were tuned for the darker route and look brighter. Adjust the exposure before changing content.
- Clouds, aurora and ground fog are drawn before the tone curve. The owner accepted their look, including the night sky, on 26 December 2026. That view used WYU `f30e55d` and Groundwork `0.1.0-dev.51974093493.1` on L-KOLDBEUSING. It covers the look of the effects only. On 27 December 2026 the owner accepted the new colors of the normal world as the default, with WYU `7b926d9` and Groundwork `0.1.0-dev.52009197782.1`.
- Scene color uses the direct sky shaders, as the game did before. Requesting a precomputed sky, for example with `--twilight-atlas-preview`, selects the display route unless `WYU_SCENE_COLOR=1` is set.
- R09 receipts, native orbit captures and the exact WARP pixel readback always use the display route. The sky backend, sunlight, weather, biome and Orbit PBR measurements select it, so their results stay comparable.

## GPU comparison

`scripts/Measure-SceneColor.ps1` alternates both routes with the same seed, camera, clock and terrain at 1920 x 1080. It records native GPU frame time for the surface, ascent and orbit views and the size of the color target. Five pairs give 2,000 samples per view and route. The result is diagnostic and has no limits.

```powershell
scripts/Measure-SceneColor.ps1 -OutputDirectory D:\evidence\scene-color -MachineLabel REFERENCE
```

`-Effects` adds clouds, full aurora activity and ground fog to both arms. The surface view must draw them in both arms. The result lists the renderer's status for every view, because higher views may use the existing fallback.

### Default change, 27 December 2026

WYU `7b926d9` with Groundwork `0.1.0-dev.52009197782.1` on L-KOLDBEUSING, seed 42, 1920 x 1080, 400 frames per phase
and run. Off is the previous display route, on is scene color. The night rows use scene color in both arms and compare
the night sky V1 with V2.

| View | Pairs | GPU p50 (ms) | GPU p95 (ms) |
| --- | --- | --- | --- |
| Surface, no effects | 5 | 0.123 → 0.179 | 0.128 → 0.190 |
| Ascent, no effects | 5 | 0.261 → 0.313 | 0.277 → 0.331 |
| Orbit, no effects | 5 | 0.095 → 0.164 | 0.098 → 0.174 |
| Day surface, all effects | 3 | 8.068 → 8.133 | 8.122 → 8.187 |
| Day ascent, all effects | 3 | 3.208 → 3.253 | 3.285 → 3.308 |
| Night surface, all effects | 3 | 12.541 → 12.650 | 12.650 → 12.822 |
| Night ascent, all effects | 3 | 1.919 → 2.112 | 1.974 → 2.177 |

- Scene color costs 0.05 to 0.07 ms at p50 in every view.
- The day surface took 12.18 ms with the preceding package. The smaller ground fog shader is one possible reason. The
  GPU clock was not fixed and ranged from 180 to 1597 MHz, so the gain is not proven.
- In orbit without effects, the off arm took 0.048 ms in two pairs and 0.096 ms in the others.
- PASSED on hardware with the default: `Test-ConnectedRelief`, `Test-VolumeExploration`, `Test-ProceduralFlight`,
  `Test-ReferenceSky` and `Test-ReferenceTwilight`. The cave world without a sky reports as many debug warnings as with
  `WYU_SCENE_COLOR=0`.
- PASSED: all WP18 frame gate scenarios with the default: sustained, edit wakes, coverage loss, moved origin, protected
  and sustained on the reference mesh, five pairs each. The highest physics p95 was 0.733 ms (limit 1 ms), the highest
  added CPU frame p95 0.778 ms (limit 1 ms), both on the reference mesh.
- Another program ran at times during the first sustained scenario. A first run of the edit wakes was cancelled after
  33 s in pair 3, probably because its window was closed. The complete repetition passed without foreign load;
  its `summary.json` SHA-256 is `5644C85C61AF10332CCB5DB95C8A1D46636E38BE523A594F1C9379BE37C628FF`.
- `summary.json` SHA-256: no effects `584145F205D5CFA7252861923F132BB85790C5E85283FC84A283EA3310A7A912`,
  day `3B232E14AA6D83E079320966518F930FF85216BD287DF18E92D21BFD13C112D4`,
  night `D9C1BB3D835007A60E8FB3F27FF8D16662271388F2B0A53762BCEE18FD39C698`.

### Visible ground fog and new aurora, 26 December 2026

Three pairs with 400 frames per phase and route on L-KOLDBEUSING, with WYU `f30e55d` and Groundwork
`0.1.0-dev.51974093493.1`, compared with the package of the next section. Adapter, driver, resolution and seed match.

| View with all effects | Compared route | GPU p50 earlier package (ms) | GPU p50 this package (ms) |
| --- | --- | --- | --- |
| Day, surface | scene color off → on | 9.87 → 9.94 | 11.75 → 12.18 |
| Day, ascent | scene color off → on | 3.23 → 3.27 | 3.22 → 3.30 |
| Night, surface | night sky V1 → V2 | 12.45 → 12.22 | 12.64 → 12.63 |
| Night, ascent | night sky V1 → V2 | 1.94 → 2.12 | 1.95 → 2.14 |

- The GPU clock was not fixed and read higher than before: about 1155 to 1215 MHz by day and 1440 to 1575 MHz at
  night on the surface. The real increase is therefore larger than the times show.
- Aurora and ground fog were measured together. Their shares are unknown.
- The effects were drawn in the surface and ascent views of every run. Orbit reported `UnsupportedCoverage`.
- `summary.json` SHA-256: day `C2873E63D2D05C74CB14A057E07ABB13F11B05CDECFF637055A65041F399536A`,
  night `0B811D712B884F99CA8E2B0803928C53BBA33B2C2DBAFE4A585F4BF6617A8FCE`.

### Faster ground fog, 26 December 2026

Three pairs with 400 frames per phase and route on L-KOLDBEUSING, with WYU `2be9f35` and Groundwork
`0.1.0-dev.51950012386.1`. Adapter, driver, resolution, exposure and seed match the comparison made earlier
that day with `0.1.0-dev.51865684852.1`. Camera, clock and terrain have the same identities.

| View with all effects | Compared route | GPU p50 earlier package (ms) | GPU p50 this package (ms) | GPU p95 this package (ms) |
| --- | --- | --- | --- | --- |
| Day, surface | scene color off → on | 33.0110 → 33.2531 | 9.873 → 9.941 | 9.940 → 10.006 |
| Day, ascent | scene color off → on | 11.7101 → 11.7655 | 3.229 → 3.272 | 3.309 → 3.336 |
| Day, orbit | scene color off → on | 0.0898 → 0.1615 | 0.091 → 0.163 | 0.097 → 0.171 |
| Night, surface | night sky V1 → V2 | 22.5312 → 22.7925 | 12.455 → 12.224 | 12.671 → 12.783 |
| Night, ascent | night sky V1 → V2 | 10.2129 → 10.3960 | 1.942 → 2.116 | 2.282 → 2.177 |
| Night, orbit | night sky V1 → V2 | 0.1447 → 0.1975 | 0.145 → 0.199 | 0.153 → 0.208 |

- The effects were drawn in the surface and ascent views of every run. Orbit reported `UnsupportedCoverage`.
- The GPU clock was not fixed. It read about 1020 to 1035 MHz by day and 1125 to 1372 MHz by night, and it was
  not recorded for the earlier package. The exact factor between the packages is therefore uncertain.
- The V2 run of night pair 3 was faster throughout (surface 8.60 ms). Only pairs 1 and 2 compare the night skies.
  Their surface p50 differs by -0.06 ms, their ascent p50 by +0.19 ms.
- `summary.json` SHA-256: day `BACFEE0484BE4965A155DA93C8C97177570ED56279FE34887C446E1563904894`,
  night `0B112E4D969D89ED4992CF202D7C04A02CE8AD0528AA98B52CBF881C65FA833B`.

This is a diagnostic without limits. It qualifies neither the effects nor a default change.

### Hardware comparison of sky and effects, 26 December 2026

400 frames per phase and arm on L-KOLDBEUSING, with WYU `db2fc4d` and Groundwork
`0.1.0-dev.51865684852.1`. The adapter was an NVIDIA RTX PRO 5000 Blackwell Laptop, driver 32.0.15.9653,
at 1920 × 1080 with seed 42.

**A: night sky without effects**, five pairs, `-NightSky`, previous → detailed sky:

| Phase | GPU p50 (ms) | GPU p95 (ms) | GPU p99 (ms) |
| --- | --- | --- | --- |
| Surface | 0.2110 → 0.4085 | 0.2481 → 0.4210 | 0.2839 → 0.4284 |
| Ascent | 0.1601 → 0.3323 | 0.2440 → 0.3642 | 0.3431 → 0.4672 |
| Orbit | 0.1449 → 0.1980 | 0.1815 → 0.2068 | 0.2792 → 0.2435 |

**B: night sky with effects**, five pairs, `-NightSky -Effects`, previous → detailed sky:

| Phase | GPU p50 (ms) | GPU p95 (ms) | GPU p99 (ms) |
| --- | --- | --- | --- |
| Surface | 22.5312 → 22.7925 | 24.1858 → 24.1313 | 25.4914 → 25.3772 |
| Ascent | 10.2129 → 10.3960 | 10.5334 → 10.7877 | 10.8338 → 11.1145 |
| Orbit | 0.1447 → 0.1975 | 0.1544 → 0.2062 | 0.3134 → 0.2130 |

**C: day with effects**, three pairs, `-Effects`, scene color off → on:

| Phase | GPU p50 (ms) | GPU p95 (ms) | GPU p99 (ms) |
| --- | --- | --- | --- |
| Surface | 33.0110 → 33.2531 | 35.2428 → 35.9326 | 37.3852 → 38.2740 |
| Ascent | 11.7101 → 11.7655 | 11.9740 → 12.0715 | 12.1754 → 12.6529 |
| Orbit | 0.0898 → 0.1615 | 0.0953 → 0.1683 | 0.2307 → 0.1999 |

- The detailed sky adds about 0.20 ms at p50 on the surface with the galactic band in view (0.20 to
  0.29 ms per pair). With effects the surface difference changes its sign between pairs (−0.04 to +0.60 ms).
- In C, scene color adds 0.15 to 0.38 ms at p50 per pair on the surface.
- The effects still dominate the frame. The surface took longer in C than in the comparison of
  25 December (33.0 against 26.3 ms without scene color), and the ascent about twice as long (11.7 against
  5.7 ms). The WYU build and the engine package differ, and the cause was not examined.
- In B and C every surface and ascent phase reported `ReadyRasterForeground`. Orbit reported
  `UnsupportedCoverage` in both arms, so those rows show no effects.
- Five medians of single runs were clearly lower than the others: in A pair 3 off on the surface and in ascent,
  pair 4 off in ascent, and one orbit run each in A pair 5 and B pair 1. A change of the GPU clock is a
  possible cause, but was not recorded.
- The scene color target used 17,694,720 bytes in every phase with scene color and was absent in the off arm of C.
- `summary.json` SHA-256: A `C1D294DAEDC03E933F1B931F9E020155E787E959190A2FFD40AB8136B36666A4`,
  B `73B1B404154757059A04A71A49999ADCB2D1D1F3A0FC910DF699F19D83EFBD8E`,
  C `350528E6DCF6AC82B217501CE5B094457F44EF9CB9E8A16B6BFD126795E2AF51`.

This is a diagnostic without limits. In the owner review of 26 December 2026 the detailed sky was better than the previous one.
The same review found missing clouds and ground fog and a blocky aurora, so the effects are not accepted.

### Hardware comparison with effects, 25 December 2026

Five pairs with 400 frames per phase and route on L-KOLDBEUSING, with WYU `2fecb1f` and Groundwork
`0.1.0-dev.51600922175.1`. The adapter was an NVIDIA RTX PRO 5000 Blackwell Laptop, driver 32.0.15.9653,
at 1920 × 1080 with exposure 1 and seed 42.

| Phase | GPU p50 off → on (ms) | GPU p95 off → on (ms) | GPU p99 off → on (ms) |
| --- | --- | --- | --- |
| Surface | 26.2640 → 26.1714 | 27.0438 → 27.0211 | 28.8429 → 27.6530 |
| Ascent | 5.7086 → 5.7666 | 5.8477 → 5.8846 | 5.9337 → 6.1029 |
| Orbit | 0.0982 → 0.1698 | 0.1284 → 0.1776 | 0.3744 → 0.1961 |

- The renderer drew the effects in the surface and ascent views in every run. In orbit it reported
  `UnsupportedCoverage` in both arms, so that row compares the fallback without effects.
- On the surface the p50 difference changes its sign between pairs (−0.39 to +0.16 ms). It shows no
  measurable cost and no speedup.
- One off run in pair 3 (ascent and orbit) and one on run in pair 2 (orbit) were about twice as fast
  as the others. A change of the GPU clock is a possible cause, but was not recorded. Without these
  pairs the p50 difference is −0.02 to +0.06 ms in ascent and about +0.07 ms in orbit.
- The three effects together dominate the frame on the surface with either route. About 26 ms allows
  about 38 frames per second. The share of each effect was not measured.
- The scene color target was absent in every off phase and used 17,694,720 bytes in every on phase.
- `summary.json` SHA-256: `F57D136FF2385274E1AC2CF13A064A3CB684EBD7CA435DF120FF511E8607B554`.

This is a diagnostic without limits. It qualifies neither the effects nor a default change.

### Retained hardware comparison — 23 December 2026

The retained `scene-color-82dc138` cohort contains five alternating pairs with
400 measured frames per phase and route (12,000 measured GPU samples total).
An independent offline audit matched all samples, phase identities, native
output-route observations and nearest-rank percentiles against the raw logs.
The selected adapter was NVIDIA RTX PRO 5000 Blackwell Laptop, driver
32.0.15.9653. Both arms used direct sky, exposure 1, seed 42 and 1920 × 1080.

| Phase | GPU p50 off → on (ms) | GPU p95 off → on (ms) | GPU p99 off → on (ms) |
| --- | --- | --- | --- |
| Surface | 0.1330 → 0.1927 | 0.1365 → 0.1958 | 0.1537 → 0.2074 |
| Ascent | 0.2850 → 0.3359 | 0.3715 → 0.3825 | 0.4850 → 0.4307 |
| Orbit | 0.0989 → 0.1757 | 0.1169 → 0.1834 | 0.1691 → 0.2085 |

The native scene-color target was absent in every OFF phase and charged
17,694,720 bytes in every ON phase. The measured GPU interval includes scene
output but excludes uploads and DXGI Present. All five pairs have higher p50
with the preview; variable Ascent tails do not establish an overall speedup.

This evidence belongs to client `82dc138c37b9ded746e972aa0a8c9f9cc6239c6b`
and engine package `0.1.0-dev.51358927729.1` (source `8f1bbac01c26ffe5299271ecb95705dd4aa49bc0`).
It does not qualify another binary, textured PBR/props, optical composition,
installed execution or a default change. The original summary's `NOT RUN`
verdict is an unconditional script label; it remains unchanged. No acceptance
limit was enforced. Actual CLR and external process-cleanup custody were not
recorded by that script. General WYU visual acceptance remains open.
