# Orbit demo

In Free Test World, choose **New Orbit Demo**. The preview uses seed 42, the existing Far Horizon terrain and prop placement, a fixed initial camera pitch of −0.12 radians, and sunset at environment tick 9000. It stores the presentation profile in the slot marker `WYUVOL04`. Terrain recipe, descriptor and checkpoint layout are shared with the existing Far Horizon profile.

![Orbit concept from the approved GroundworkEngine media kit](groundworkengine-github-banner.png)

The concept reference is the owner's `GroundworkEngine-Media-Kit/banners/groundworkengine-github-banner.png`, SHA-256 `4d1e370890a02c18a5d8d8a156abfe096a7aeab68417de34618c122b7c015cda`.

The offline [Toposcope Sunset reference](https://polyhaven.com/a/toposcope_sunset) informs the low warm sun and cool ambient light. The initial planet-relative direction is normalized from (0.68, 0.18, 0.70). Near terrain receives warm direct and cool ambient light through WP15. The orbit proxy uses a tint derived from the same sun and local radial normal. The atmosphere keeps the same sun direction on both renderers. The HDRI is absent from the runtime payload.

The boulder substitutes the existing rock archetype while preserving placement, IDs, culling radius, 128 m range, and LOD hysteresis. The two embedded meshes share the same source pivot. Set `WYU_ORBIT_BOULDER=off` before launching to compare the existing rock mesh with the same scene and lighting. The CC0 asset manifest and cooking recipe are in [Assets/OrbitDemo](../../src/WorldsYetUnseen.Client/Assets/OrbitDemo/manifest.json) and [the asset cooker](../../scripts/Cook-OrbitDemoAssets.ps1).

## Cooked static props

The normal prop paths load the two Boulder 01 LODs and the 25 cm construction template from embedded, hashed cooked manifests. Both Boulder meshes retain their previous geometry digest and their 2,500/500-triangle limits. The construction mesh retains its dimensions, face palette and regular and transparent prop submissions. Neither path reads GLB source files or uses an external decoder at runtime. The default prop path retains positions, indices and vertex colors. The explicit UV-material preview below additionally binds checked normals, UVs and tangents through the shared native material owner.

Run [the fixture builder](../../scripts/Test-StaticGlbBoulderCompatibility.py) with the built Groundwork `StaticGlbCooker.exe`, a new work directory, and `--embed <new-resource-directory>` to stage reproducible replacements for `Assets/CookedStatic`. The comparison wraps the existing authoring-verified Boulder LODs as self-contained GLB and checks the cooker produces exactly the existing WORB payloads. Blender decimation remains the authoring step.

Run the client with `--cooked-static-asset-proof` for a headless check of the embedded cooked fixtures regardless of the active selector. It compares both Boulder meshes and the construction template ordering and tints. For same-binary comparisons set `WYU_STATIC_PROP_ASSETS=cooked` or `legacy` and set `WYU_STATIC_PROP_ASSETS_TRACE=1` to see which assets the route opened. The default is cooked. Invalid cooked data in an ordinary session produces a diagnostic and uses the bundled Boulder WORB bytes or procedural construction template. The legacy setting selects those same paths explicitly. Selection affects presentation only and does not change the save format or gameplay state.

## Opaque Boulder UV-material preview

Set `WYU_PROP_UV_MATERIALS=1` before launching **New Orbit Demo** to enable the
native opaque Boulder material path. Keep `WYU_ORBIT_PBR=on`,
`WYU_ORBIT_BOULDER=on` and `WYU_STATIC_PROP_ASSETS=cooked`. The exact `1` selector is
required; legacy assets, PBR-off or Boulder-off retain the existing untextured path.
Selection is captured once at startup. No default, save format, placement, stable
model/material ID, collision, culling radius, LOD distance or terrain factory changes.

The original cooked Boulder geometry contains no authored UVs. Mapping recipe v2
creates one cached dominant-plane chart per triangle, one tile per metre in object
coordinates, with UV-derived tangent handedness and normals rounded across edges
below about 53 degrees (v1 used flat normals). It
duplicates corners once per LOD, preserving every triangle position and winding;
this is not recovered artist UV data. Complete GWVA normals/UVs/tangents are checked
by the engine reader before native admission. Both LODs share scale and pivot.
Near/far whole-mesh upload upper bounds are 419,328 / 83,328 bytes, inside the existing
2 MiB slice. Degenerate triangles, invalid bases and oversized inputs are rejected.

The preview uses the existing licensed Rock 01 albedo (sRGB), normal and roughness
(linear) maps with an explicit nonmetallic recipe. The geometry wrapper's glTF
metallic default is not a rock material. Terrain and prop IDs remain separate;
Boulder material `uint 2` uses `D3D12TextureSlot.ForProp`, never a terrain-ID cast.
One handoff publishes both immutable palettes at the same visual revision, services
all nine targets and keeps the existing retirement overlap and aligned backing
accounting. The texture toggle changes both domains atomically; pending maps retain
numeric material inputs. Independent pressure targets preserve all production maps.
The default remains six targets and its existing reference evidence is unchanged.

Currently the far renderer also preloads the three prop maps at its coarse mip even
though it draws no props. This is bounded by the same configured reservations (up
to three additional 256 KiB coarse reservations); it is not an optimized far path or
a measured performance result. Alpha/cutout foliage, two-sided vegetation, extra
submeshes, IBL/HDR and installed/performance qualification remain separate work.

Run `dotnet <client.dll> --cooked-static-asset-proof` for CPU-only checks of both
mapping LODs, malformed input, full-width keys, six/nine target publication,
pressure preservation and numeric toggling. The existing required consumer CI runs
these checks. A scoped native visual replay is:

```powershell
$env:WYU_PROP_UV_MATERIALS = '1'
$env:WYU_ORBIT_DEMO_SMOKE = '1'
$env:WYU_ORBIT_PBR = $env:WYU_ORBIT_BOULDER = 'on'
$env:WYU_WP15 = $env:WYU_PACKAGE_E = $env:WYU_PACKAGE_G = 'on'
$env:WYU_WP16_SMOKE = $env:WYU_DAWN_SMOKE = '1'
# Optional: create a fresh local directory and set WYU_DAWN_CAPTURE_DIR to it.
dotnet <client.dll> --twilight-preview --volume-smoke 42 hardware
```

The original UV preview also multiplied the old untextured stone base color into
Rock 01 albedo. That extra darkening is now removed only for fully attributed
Boulders; legacy meshes, other models and their tints are unchanged. Lighting,
texture color spaces and global exposure/display conversion are unchanged.

The [7 December correctness record](evidence/uv-rock-tint-lod-20261207.json) covers a
fresh baseline/candidate comparison with the same package and scene and NVIDIA/WARP LOD proofs. Controlled ambient-only
captured subject RGB luma increases about 1.75 times; fully resident twilight changed
pixel RGB luma increases about 1.49 to 1.72 times, with the same placements and camera inputs.
Both native backends repeat the production 18/23 metre hysteresis sequence twice,
check resident maps and zero mesh/instance uploads, rotate the instance and rebase
the origin. Matching repeated poses are pixel-identical. Rebase comparison allows
at most 0.1% changed pixels and channel delta 32 for sparse edge rounding; actual
results were 72/73 of 1,062,000 pixels, maximum delta 14. Strict resource credits,
readers and native objects settle to zero. Earlier failed proof attempts remain
recorded without credit.

To replay the bounded proof, select the same cooked UV/PBR/Boulder flags above,
then run `dotnet <client.dll> --prop-uv-lod-proof hardware <new-empty-directory>`
(or `warp`). It emits 26 ordered captures and reports; it is not a timing campaign.
The host uses framework-dependent .NET 10.0.15, separately from the unchanged
installer runtime pin. Ordinary silhouette/facet differences at the mesh LOD switch
remain visible. Final art direction, physical-display/flicker and installed
performance qualification remain open.

This produces presentation/correctness evidence only. Capture sidecars identify the
mapping version, actual map readiness, native render extent and physical capture
extent separately. It does not qualify 1080p rendering or installed reference gates.

## Remaining work for #67

The Orbit Demo binds Rock 01 to basalt and Rocks Ground 05 to ochre stone on the surface and the orbital proxy. The original Orbit PBR qualification used the [immutable Groundwork package archive](https://github.com/DaveBeusing/Groundwork/releases/tag/archive-groundwork-0.1.0-dev.44510519303.1-immutable-complete) built from Groundwork master `067bb61`. Surface textures begin at mip 2 and can promote to mip 0. The orbital proxy stays at mip 2. If geometry exceeds the existing appearance budget, the surface keeps its biome-color fallback.

If a bundled terrain texture fails validation, the Orbit Demo reports the affected asset and opens with base colors. A scripted PBR measurement stops on the same validation error so its results identify a valid textured run.

Use `WYU_ORBIT_PBR=off` to compare the same scene with its previous material path. The [1080p validation runner](../../scripts/Measure-OrbitTerrainPbr.ps1) can exercise baseline, terrain-only, boulder-only, and combined variants on the same build. It records renderer-receipt timings and texture diagnostics. Those observations do not establish GPU execution time or display presentation intervals.

### Filtered terrain textures

Ground textures are filtered wherever terrain uses the bundled PBR maps: the Orbit Demo, the tree previews and Far Horizon with `--preview-tree-cutouts`. Each map keeps its complete mip tail, distant ground is filtered instead of point sampled, and the shader reads at most two projection planes. With a single level, ochre stone turned into a pattern of single light and dark pixels from about 60 m on, most visible as dotted triangles at the entry into orbit. The existing texture credits still apply, and a tail that does not fit keeps its predecessor or the fallback. R09 receipts keep the single level.

`WYU_TERRAIN_FILTERING=off` before the start restores the single level for comparisons. In the console, `render textures` then reports `on (not filtered)`. `Test-ReferenceTwilight.ps1` and `Measure-ReferenceSky.ps1` follow the default of the game, so their pictures and times of textured scenes do not compare directly with older ones.

```powershell
$env:WYU_TERRAIN_FILTERING = 'off'
WorldsYetUnseen.Client.exe --volume-aurora --free-test-world --preview-tree-cutouts
```

`--tree-cutout-material-contract-proof` checks the credits and that distant ground changes by less than a quarter when the view moves by half a pixel. Pictures in the game and GPU time in the game are NOT RUN. In the isolated terrain pass of DaveBeusing/Groundwork#416 the filtered path was not slower than the single level.

`Measure-OrbitTerrainPbr.ps1 -CompareFiltering` alternates the unfiltered and filtered paths in the same textured Orbit scene. Pass `-PresentMon` as well to record GPU busy time. The integrated comparison is NOT RUN.

### Gravel ground

`WYU_GRAVEL_GROUND=1` replaces Rocks Ground 05 on ochre stone with plain gravel at startup, in the textured Far Horizon world
only (`--preview-tree-cutouts` and the scene views that use it). It is off by default and not saved. Rocks Ground 05 has large
bright rock slabs that return every 4 m. The gravel maps are derived from the gravel between those slabs, so they contain no
new image data. Color, relief and roughness come from the same source texel, and only the broad tone of the color is evened out.

```powershell
$env:WYU_GRAVEL_GROUND = '1'
WorldsYetUnseen.Client.exe --scene-view detail
```

Three of the twelve maps change; their number, size and credits stay the same. The installed client grows by 4.2 MB.
`--tree-cutout-material-contract-proof` checks the swap, the tile edges and the lower broad contrast. Native pictures and GPU
time are NOT RUN. To cook the maps again from the repository root:

```powershell
dotnet run --project scripts/GravelGroundCooker -c Release -- src/WorldsYetUnseen.Client/Assets/OrbitDemo src/WorldsYetUnseen.Client/Assets/GravelGround
```

Landform and conifer composition tuning, the other two camera viewpoints, and final installed production qualification remain open. Workstation smoke and images give review evidence for the unqualified preview. Reference measurement is optional for merge and preview under the [reference measurement policy](../reference-measurement-policy.md). Production qualification requires four asset configurations, five matched pairs, at least 2,000 frames per phase, and the installed acceptance in [WYU #67](https://github.com/DaveBeusing/wyu/issues/67). Use the designated WP11 machine or accepted representative evidence under that policy. Actual 1080p/60 Hz GPU and display timing remains required. The owner waived 144 Hz display timing, which remains unmeasured. [Owner decision](https://github.com/DaveBeusing/wyu/issues/67#issuecomment-7039204005)

## Workstation A/B timing

Five off/on pairs, alternating order, passed the entire 480-tick seed-42 route. Each run discarded 40 warm-up frames, leaving 2,200 measured frames per variant overall. Both variants used the same preview build and scene, with WP15 shadows, WP16 props, fog and sky enabled. The only A/B change was the rock mesh. Each run reported two terrain windows, three views, eight peak total prop draws, 179 peak visible instances and zero prop payload uploads for the camera-only sweep.

The workstation was running Windows x64 Release with an NVIDIA RTX PRO 5000 Blackwell Generation Laptop GPU, driver `32.0.15.9653`. The native render extent was **944 × 501**. The measured client DLL SHA-256 was `dc18019002124d5fa6b4033fd8ebd71f196d75e832e95afdee5df1bcccaad929`. It used the runtime changes in `2119a9f` with the screenshot hold disabled. Run `dotnet <client.dll> --volume-smoke 42 hardware` with `WYU_ORBIT_DEMO_SMOKE=1`, `WYU_WP13_MEASURE=on`, `WYU_WP15=on`, `WYU_WP16_SMOKE=1`, `WYU_PACKAGE_E=on`, `WYU_PACKAGE_G=on`, `WYU_ORBIT_CAPTURE` unset, and `WYU_ORBIT_BOULDER=off` or `on`.

| Host-observed metric | Existing rock | Boulder 01 |
| --- | ---: | ---: |
| Submit to renderer receipt p50 | 16.529 ms | 16.559 ms |
| Submit to renderer receipt p95 | 18.004 ms | 17.981 ms |
| Submit to renderer receipt p99 | 61.530 ms | 25.316 ms |
| Worst submit to renderer receipt | 461.343 ms | 484.278 ms |
| Receipt interval p99 | 268.771 ms | 263.964 ms |
| Worst receipt interval | 1,497.221 ms | 1,591.154 ms |

Individual pairs differed substantially. Boulder 01 had the higher submit-to-receipt p99 in the first two pairs and the lower p99 in later pairs. Pooling therefore does not establish a reproducible improvement. The route intentionally minimizes and restores the window around step 120. Those observations remain in the raw data and are also listed separately. CPU execution, GPU execution, display presentation, incremental texture GPU backing, and approved reference acceptance remain unmeasured. Separate Debug Layer/DRED capture replays with both rock variants reported 492 warnings each and zero errors, corruption, discarded messages or live children.

[Recipe and assembly hash](evidence/workstation-recipe.json) · [Run status](evidence/workstation-runs.csv) · [Raw QPC samples](evidence/workstation-samples.csv) · [Summary](evidence/workstation-summary.csv) · [Restore-adjacent samples](evidence/workstation-restore-adjacent.csv)

## Workstation screenshots

Both D3D12 window captures use the same confirmed frame at scripted step 100, with 171 visible props. The player foot is `(16.00020, 4103.98545, 22.66020)`, world tick 101, environment tick 9100, origin revision 2, camera yaw 0, pitch −0.12 rad and vertical FOV 1 rad. The capture DLL SHA-256 is `6eaa426125973efcace315e5a43b7fe96ae23e5546d6959445a993fa8db12e35`. The JPEGs are 1418 × 799 window captures including the title bar. To replay this viewpoint use the same environment as the timing run, unset `WYU_WP13_MEASURE`, and set `WYU_ORBIT_CAPTURE=1`.

| Existing rock mesh | Boulder 01 |
| --- | --- |
| ![Existing instanced rock at the fixed step-100 camera](evidence/workstation-boulder-off.jpg) | ![Boulder 01 at the same camera](evidence/workstation-boulder-on.jpg) |

The boulder silhouettes differ at the same placements. The current terrain color, conifer density and skyline still differ from the concept image. These captures cover the boulder comparison and do not establish the banner composition or installed visual acceptance.
