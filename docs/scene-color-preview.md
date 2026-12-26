# Scene color preview

Refs #67 and DaveBeusing/Groundwork#162. Unqualified startup preview, off by default and not saved.

The default route writes linear light to the screen without the sRGB encode, so terrain looks too dark and edges are not filtered. The preview draws the world into a linear color target. One output pass then applies the exposure, a tone curve, the sRGB encode and an edge filter. See the [engine contract](https://github.com/DaveBeusing/Groundwork/blob/master/docs/architecture/scene-color-output.md).

```powershell
$env:WYU_SCENE_COLOR = '1'
$env:WYU_SCENE_EXPOSURE = '0.8' # optional, above 0 and at most 64, default 1
$env:WYU_SCENE_SMOOTH_EDGES = '1' # optional, 0 or 1, default 1
WorldsYetUnseen.Client.exe --new-world
```

To see the effects with the preview, add the existing [aurora](volume-aurora-preview.md) and [weather](cloud-weather-preview.md) options:

```powershell
$env:WYU_SCENE_COLOR = '1'
WorldsYetUnseen.Client.exe --volume-aurora --free-test-world --preview-clouds --preview-ground-fog --preview-activity 1
```

Add `--preview-night --sky-view` for the aurora at night. Leave `WYU_SCENE_COLOR` unset for the default route.

Use **render output** in the console to see the active setting. A change needs a restart.

For an edge-filter comparison, keep scene color enabled and change only
`WYU_SCENE_SMOOTH_EDGES` between `0` and `1`. Use the same seed, position,
camera, clock and exposure in both runs. This isolates the existing spatial
filter while retaining the same exposure, tone curve and sRGB encode. The
console reports both exposure and the edge setting. This option is ignored
when scene color is off; it is not saved and does not change the default route.

- Biome, fog and material colors were tuned for the darker route and look brighter. Adjust the exposure before changing content.
- Clouds, aurora and ground fog are drawn before the tone curve. They were tuned for the darker route as well and look brighter. Their owner acceptance is open.
- The option uses the direct sky shaders. The precomputed sky routes stay off.
- R09 receipts and native orbit captures ignore the option.

## GPU comparison

`scripts/Measure-SceneColor.ps1` alternates both routes with the same seed, camera, clock and terrain at 1920 x 1080. It records native GPU frame time for the surface, ascent and orbit views and the size of the color target. Five pairs give 2,000 samples per view and route. The result is diagnostic and has no limits.

```powershell
scripts/Measure-SceneColor.ps1 -OutputDirectory D:\evidence\scene-color -MachineLabel REFERENCE
```

`-Effects` adds clouds, full aurora activity and ground fog to both arms. The surface view must draw them in both arms. The result lists the renderer's status for every view, because higher views may use the existing fallback.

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
