# Opaque tree material preview

Refs #67 and #44. This opt-in content slice reuses the exact pinned Groundwork package, existing GWVA/material readers, one shared texture owner and the atomic terrain-plus-prop appearance handoff. It depends on the reviewed #150/#151 integration chain; it does not change package pins.

## Run

After the ordinary verified consumer build, start the apphost with `--tree-uv-preview`. This opens a new Orbit Demo world with seed42 and creates worlds/settings only under `%LOCALAPPDATA%/WorldsYetUnseen/TreeMaterialPreview`, preserving ordinary worlds. Normal exploration controls apply. The mode explicitly selects cooked Boulder/PBR and tree materials before any static prop factory is initialized.

`--tree-material-contract-proof` runs CPU contract checks. `--tree-uv-lod-proof warp|hardware <empty-output-directory>` runs a bounded native correctness fixture and records actual LOD draws, images, uploads, immutable texture generations and shutdown diagnostics. It is not a timing or installed-reference campaign. Hardware runs require the shared exclusive window.

`WYU_TREE_UV_MATERIALS=1` remains rejected outside the supported tree modes and the explicit `--volume-aurora --preview-tree-cutouts` world route, including old R09/pressure modes. Existing six/nine-map receipts are not relabelled for this twelve-map preview.

## Material lighting fixture

For the scoped R3 material image proof, set process-local `WYU_MATERIAL_LIGHTING_PROOF=1` when invoking the existing `--tree-uv-lod-proof warp|hardware <empty-output-directory>` command. With the variable absent or `0`, the existing LOD fixture is unchanged. The separate `1080p` mode is described below; all other values are rejected. The lighting mode requires opaque Pine Bark; cutout and alternate brown-bark selectors are rejected. It does not run the LOD route or create ordinary saved worlds.

```powershell
$lightingBefore = $env:WYU_MATERIAL_LIGHTING_PROOF
try {
    $env:WYU_MATERIAL_LIGHTING_PROOF = '1'
    dotnet artifacts/bin/WorldsYetUnseen.Client/release/WorldsYetUnseen.Client.dll --tree-uv-lod-proof warp ./artifacts/material-lighting-warp
} finally {
    $env:WYU_MATERIAL_LIGHTING_PROOF = $lightingBefore
}
```

The bounded authored scene uses the existing Pine Bark tree, Rock01 Boulder and RocksGround05 on a separate horizontal fixture floor. It holds geometry and camera fixed across Day, LowSun (5 degrees) and Night, uses the existing linear scene-color output with exposure1 and edge smoothing off, and captures selected-material texture controls plus exact restored-image comparisons. It records asset/material/mip identities, host/native/capture extents, retired Present/resource observations and shutdown accounting. Hardware runs require the shared exclusive window. Capture requires stable focus, revision and extent and conservatively rejects intersecting visible windows above the owned client before and after the RGB copy. These checks are not atomic against transient overlays. The existing managed tree-material contract proof also checks the obstruction-rectangle predicate, including an interior overlay missed by the older five-point check.

`inputs.json`, `samples.json`, BMPs, `proof.json`, `cleanup.json` and `shutdown.json` retain the measured scope. This is a requested960x540 **RGB-only correctness fixture** with actual extents recorded. It supplies neither native depth readback nor the original1080p, performance, installed or full Groundwork#162 qualification. It changes no production recipe, assets, package pins or resource limits.

For the missing 1080p material-image evidence, set `WYU_MATERIAL_LIGHTING_PROOF=1080p` with the same `--tree-uv-lod-proof` command and a fresh output directory. Before creating its host/UI thread, this isolated mode selects process-local Per Monitor V2 so the window and renderer use physical pixels along with the capture thread. It then uses the existing reference-window placement and requires both the native render surface and every actual desktop RGB capture to be exactly 1920×1080. It rejects an incompatible pre-existing DPI context, insufficient monitor work area, scaled captures, resize, lost focus and the existing obstruction conditions. It changes no system DPI, display, power or GPU settings. The managed tree-material contract checks rejection of mismatched native/capture extents, including the earlier 944×501 native / 1416×750 capture case.

`WYU_MATERIAL_LIGHTING_PROOF=1080p-depth` selects only the three unchanged Day/LowSun/Night baselines of this same authored Pine Bark/Rock01/RocksGround05 scene. It requires the regular engine package's explicit `ConfigureMaterialPresentReadback` capability. Each baseline exports native top-down packed RGBA8 output and lossless little-endian D32_FLOAT depth from the same GPU-retired back buffer, along with the separately observed desktop BMP. Depth uses nonlinear device values in [0,1], clear/far=1, without normalization. Exact native Present, renderer/chain lifetime, target revision, draw/Present fences, extent, byte counts, hashes, assembly identities and shared camera/material metadata bind the files. Pure lighting changes must preserve identical depth hashes. The native callback neither waits nor writes files; original 180-second scene cancellation and cleanup remain. This opt-in correctness path adds readback work and proves neither timing nor installed or physical-display qualification. The existing texture-off/restore RGB controls remain a separate mode and are not replayed by the depth route.

Mode `1` preserves the earlier fixture and its version-bound 42 captures. The new mode changes the resolution input and therefore needs its own coordinated WARP/NVIDIA execution and image review. A successful `nativeAndCapture1080pVerified` result proves only the exact RGB extent and existing contribution/restore controls. Depth readback, stored visual references with an approved perceptual tolerance, combined mixed-load limits, installed-route acceptance and full reference qualification remain separate requirements; `original1080pQualification` stays false.

## Content and limits

The embedded 128 by 128 atlas now places Poly Haven Pine Bark in the existing left bark chart and retains the original authored foliage in the right half. The three maps remain sRGB base colour, linear DX tangent normal and linear scalar roughness, with eight mips and no new material or texture slots. Pine Bark was chosen after viewing both prepared candidates: its reddish-gray flaky plates suit the conifer trunks and differ from the old authored stripes; Bark Brown02 remains an offline alternative. [Pine Bark](https://polyhaven.com/a/pine_bark), by Dimitrios Savva, is [CC0](https://polyhaven.com/license). Source/candidate/cooked SHA-256 hashes, package/tool identity and transformations are recorded in the embedded manifest; original downloaded/cooked candidate details remain in `docs/validation/bark-material-candidates-20261215.json`.

The offline composer reads only the three fixed SHA-verified PR #185 512-square GWTX candidates, area-averages in linear light for albedo, renormalizes DX normals without a green flip and averages linear roughness. It maps the full tile into the existing 48 by 112 usable chart, with periodic gutters matching the angular and vertical UV endpoints; foliage source bytes are unchanged. The published source tile is 2 m wide, fitted to the existing cone UVs rather than a claim of measured 1:1 physical scale. The existing 0.5 coverage recipe and complete alpha mip chain remain byte-identical. Coarse mips still mix atlas regions, and native prop sampling remains explicit level 0 within the selected resident texture; this does not add screen-derived mip selection. CPU proofs check original foliage hashes, exact alpha-chain identity, normal/channel mapping and chart endpoints. Near/far seam, low-light and memory-pressure appearance still require the coordinated visual preview. This single bark selection does not complete the two simultaneous bark variants in issue #44 or the installed acceptance matrix.

The opt-in visual recipe v2 replaces the single foliage cone with three overlapping tapered whorls, offset centres and a bounded asymmetric outline. Both LODs retain the same three crown tips and footprint envelope: 28 near and 16 far triangles (84/48 expanded GWVA vertices), within the existing 4.5m model sphere and unchanged 22/28m LOD hysteresis. Ordinary untextured trees and canonical placement identities remain unchanged. Bark remains the first7/4 trunk triangles, so all remaining triangles use the existing foliage half of the same atlas. Winding is outward. Corners are duplicated for complete normals/UV/tangent handedness and the atlas seam. Continuous angular charts use the same material regions across LODs. Model/material3 stays in the full uint prop domain. One atlas and one draw per visible tree LOD avoid a new material registry or submesh submission path. Fully attributed trees use neutral vertex/instance tint so the atlas is not multiplied by legacy green a second time.

The first nine appearance targets remain unchanged; three immutable tree targets extend the same atomic appearance to twelve. Logical full-mip RGBA8 bytes total262,140 for the three new maps; actual aligned GPU/upload/retiring backing must be observed separately. No new approved performance or residency budget is claimed.

The opaque `--tree-uv-preview` retains the stylized solid crown. The existing `--tree-cutout-preview` and explicit world tree-cutout route retain their authored needle mask at cutoff0.5. This bark change adds neither separate foliage material slots/submeshes nor prop shadow casting. Existing terrain depth, opacity, publication, lifetime and fence guards remain authoritative.

## Reproduce the assets

From the repository root, use the exact verified 495240 package feed and required SDK with the three fixed Pine Bark GWTX candidates prepared by PR #185. Set `$candidates` to their existing directory. Cook both atlases, rebuild the embedded resources, then run both CPU proofs in this order:

```powershell
$candidates = 'D:/ChatGPT/GroundworkEngine/artifacts/bark-cooker-20261215/cooked'
dotnet run --project scripts/TreeAtlasCooker -c Release -p:TreeAtlasBootstrap=true -p:TreeCutoutAtlasBootstrap=true -- src/WorldsYetUnseen.Client/Assets/TreeAtlas --pine-bark $candidates
dotnet run --project scripts/TreeCutoutAtlasCooker -c Release -p:TreeAtlasBootstrap=true -p:TreeCutoutAtlasBootstrap=true -- src/WorldsYetUnseen.Client/Assets/TreeAtlas/base.tga src/WorldsYetUnseen.Client/Assets/TreeCutoutAtlas --pine-bark
dotnet build src/WorldsYetUnseen.Client -c Release
dotnet artifacts/bin/WorldsYetUnseen.Client/release/WorldsYetUnseen.Client.dll --tree-material-contract-proof
dotnet artifacts/bin/WorldsYetUnseen.Client/release/WorldsYetUnseen.Client.dll --tree-cutout-material-contract-proof
```

The producer-only bootstrap switches omit both atlas resource sets while generating them. The final normal build requires their complete source/cooked/manifest files and embeds the regenerated Pine Bark assets. The two CPU modes verify source hashes, cooked formats/mips, foliage and alpha preservation, geometry/TBN, uint identities and atomic target generations. Production never runs the cooker or downloads assets.

Historical reproduction only: the one-argument `TreeAtlasCooker` invocation still generates the original authored stripe atlas. Use a separate artifact output directory for that comparison; its old recipe is not accepted by the current Pine Bark runtime loaders or proofs. The default two-argument cutout cooker similarly expects the original authored albedo source.

Native/visual evidence and required CI must cover the final commit before technical approval. These content checks do not establish installed or performance qualification. The existing Boulder, terrain, Night Sky, R09 and installed qualifications keep their original scope.
