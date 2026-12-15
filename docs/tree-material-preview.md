# Opaque tree material preview

Refs #67 and #44. This opt-in content slice reuses the exact pinned Groundwork package, existing GWVA/material readers, one shared texture owner and the atomic terrain-plus-prop appearance handoff. It depends on the reviewed #150/#151 integration chain; it does not change package pins.

## Run

After the ordinary verified consumer build, start the apphost with `--tree-uv-preview`. This opens a new Orbit Demo world with seed42 and creates worlds/settings only under `%LOCALAPPDATA%/WorldsYetUnseen/TreeMaterialPreview`, preserving ordinary worlds. Normal exploration controls apply. The mode explicitly selects cooked Boulder/PBR and tree materials before any static prop factory is initialized.

`--tree-material-contract-proof` runs CPU contract checks. `--tree-uv-lod-proof warp|hardware <empty-output-directory>` runs a bounded native correctness fixture and records actual LOD draws, images, uploads, immutable texture generations and shutdown diagnostics. It is not a timing or installed-reference campaign. Hardware runs require the shared exclusive window.

`WYU_TREE_UV_MATERIALS=1` remains rejected outside the supported tree modes and the explicit `--volume-aurora --preview-tree-cutouts` world route, including old R09/pressure modes. Existing six/nine-map receipts are not relabelled for this twelve-map preview.

## Content and limits

The embedded 128 by 128 atlas now places Poly Haven Pine Bark in the existing left bark chart and retains the original authored foliage in the right half. The three maps remain sRGB base colour, linear DX tangent normal and linear scalar roughness, with eight mips and no new material or texture slots. Pine Bark was chosen after viewing both prepared candidates: its reddish-gray flaky plates suit the conifer trunks and differ from the old authored stripes; Bark Brown02 remains an offline alternative. [Pine Bark](https://polyhaven.com/a/pine_bark), by Dimitrios Savva, is [CC0](https://polyhaven.com/license). Source/candidate/cooked SHA-256 hashes, package/tool identity and transformations are recorded in the embedded manifest; original downloaded/cooked candidate details remain in `docs/validation/bark-material-candidates-20261215.json`.

The offline composer reads only the three fixed SHA-verified PR #185 512-square GWTX candidates, area-averages in linear light for albedo, renormalizes DX normals without a green flip and averages linear roughness. It maps the full tile into the existing 48 by 112 usable chart, with periodic gutters matching the angular and vertical UV endpoints; foliage source bytes are unchanged. The published source tile is 2 m wide, fitted to the existing cone UVs rather than a claim of measured 1:1 physical scale. The existing 0.5 coverage recipe and complete alpha mip chain remain byte-identical. Coarse mips still mix atlas regions, and native prop sampling remains explicit level 0 within the selected resident texture; this does not add screen-derived mip selection. CPU proofs check original foliage hashes, exact alpha-chain identity, normal/channel mapping and chart endpoints. Near/far seam, low-light and memory-pressure appearance still require the coordinated visual preview. This single bark selection does not complete the two simultaneous bark variants in issue #44 or the installed acceptance matrix.

The opt-in visual recipe v2 replaces the single foliage cone with three overlapping tapered whorls, offset centres and a bounded asymmetric outline. Both LODs retain the same three crown tips and footprint envelope: 28 near and 16 far triangles (84/48 expanded GWVA vertices), within the existing 4.5m model sphere and unchanged 22/28m LOD hysteresis. Ordinary untextured trees and canonical placement identities remain unchanged. Bark remains the first7/4 trunk triangles, so all remaining triangles use the existing foliage half of the same atlas. Winding is outward. Corners are duplicated for complete normals/UV/tangent handedness and the atlas seam. Continuous angular charts use the same material regions across LODs. Model/material3 stays in the full uint prop domain. One atlas and one draw per visible tree LOD avoid a new material registry or submesh submission path. Fully attributed trees use neutral vertex/instance tint so the atlas is not multiplied by legacy green a second time.

The first nine appearance targets remain unchanged; three immutable tree targets extend the same atomic appearance to twelve. Logical full-mip RGBA8 bytes total262,140 for the three new maps; actual aligned GPU/upload/retiring backing must be observed separately. No new approved performance or residency budget is claimed.

The opaque `--tree-uv-preview` retains the stylized solid crown. The existing `--tree-cutout-preview` and explicit world tree-cutout route retain their authored needle mask at cutoff0.5. This bark change adds neither separate foliage material slots/submeshes nor prop shadow casting. Existing terrain depth, opacity, publication, lifetime and fence guards remain authoritative.

## Reproduce the assets

From the repository root using the verified package feed and required SDK:

```powershell
dotnet run --project scripts/TreeAtlasCooker -c Release -p:TreeAtlasBootstrap=true -- src/WorldsYetUnseen.Client/Assets/TreeAtlas
dotnet run --project scripts/TreeAtlasCooker -c Release -- --proof
```

The explicit producer-only bootstrap omits the not-yet-produced embedded atlas. Normal builds require all seven files. The second command builds normally and verifies source hashes, cooked formats/mips, layered geometry limits/landmarks, TBN, uint identities and atomic target generations. Production never runs the cooker.

Native/visual evidence and required CI must cover the final commit before technical approval. The existing Boulder, terrain, Night Sky, R09 and installed qualifications keep their original scope.

To reproduce the integrated Pine Bark atlas with the existing verified 495240 package, use the fixed candidates prepared by PR #185 (the default one-argument cooker still regenerates the historical authored atlas):

```powershell
dotnet run --project scripts/TreeAtlasCooker -c Release -- src/WorldsYetUnseen.Client/Assets/TreeAtlas --pine-bark D:/ChatGPT/GroundworkEngine/artifacts/bark-cooker-20261215/cooked
dotnet run --project scripts/TreeCutoutAtlasCooker -c Release -- src/WorldsYetUnseen.Client/Assets/TreeAtlas/base.tga src/WorldsYetUnseen.Client/Assets/TreeCutoutAtlas --pine-bark
```

Run the existing `--tree-material-contract-proof` and `--tree-cutout-material-contract-proof` CPU modes after rebuilding the embedded assets. Runtime remains fully offline. These are content checks, not installed or performance qualification.
