# Opaque tree material preview

Refs #67 and #44. This opt-in content slice reuses the exact pinned Groundwork package, existing GWVA/material readers, one shared texture owner and the atomic terrain-plus-prop appearance handoff. It depends on the reviewed #150/#151 integration chain; it does not change package pins.

## Run

After the ordinary verified consumer build, start the apphost with `--tree-uv-preview`. This opens a new Orbit Demo world with seed42 and creates worlds/settings only under `%LOCALAPPDATA%/WorldsYetUnseen/TreeMaterialPreview`, preserving ordinary worlds. Normal exploration controls apply. The mode explicitly selects cooked Boulder/PBR and tree materials before any static prop factory is initialized.

`--tree-material-contract-proof` runs CPU contract checks. `--tree-uv-lod-proof warp|hardware <empty-output-directory>` runs a bounded native correctness fixture and records actual LOD draws, images, uploads, immutable texture generations and shutdown diagnostics. It is not a timing or installed-reference campaign. Hardware runs require the shared exclusive window.

`WYU_TREE_UV_MATERIALS=1` is rejected outside these three isolated modes, including old R09/pressure modes. Existing six/nine-map receipts are not relabelled for this twelve-map preview.

## Content and limits

The original integer-pixel recipe in `scripts/TreeAtlasCooker` creates a 128 by128 bark/needle atlas with three maps: sRGB base colour, linear tangent normal and linear roughness. All eight mips remain opaque. Original TGA bytes and cooked GWTX bytes are embedded with a source/cooked SHA-256 manifest. This is authored procedural content, not a scan or Poly Haven asset; it does not satisfy the separate requested Poly Haven bark comparison.

The opt-in visual recipe v2 replaces the single foliage cone with three overlapping tapered whorls, offset centres and a bounded asymmetric outline. Both LODs retain the same three crown tips and footprint envelope: 28 near and 16 far triangles (84/48 expanded GWVA vertices), within the existing 4.5m model sphere and unchanged 22/28m LOD hysteresis. Ordinary untextured trees and canonical placement identities remain unchanged. Bark remains the first7/4 trunk triangles, so all remaining triangles use the existing foliage half of the same atlas. Winding is outward. Corners are duplicated for complete normals/UV/tangent handedness and the atlas seam. Continuous angular charts use the same material regions across LODs. Model/material3 stays in the full uint prop domain. One atlas and one draw per visible tree LOD avoid a new material registry or submesh submission path. Fully attributed trees use neutral vertex/instance tint so the atlas is not multiplied by legacy green a second time.

The first nine appearance targets remain unchanged; three immutable tree targets extend the same atomic appearance to twelve. Logical full-mip RGBA8 bytes total262,140 for the three new maps; actual aligned GPU/upload/retiring backing must be observed separately. No new approved performance or residency budget is claimed.

Needles are an opaque stylized crown. Alpha-test/cutout foliage, separately addressable material slots/submeshes and prop shadow casting remain unavailable in this content slice. Existing terrain depth, opacity, publication, lifetime and fence guards remain authoritative.

## Reproduce the assets

From the repository root using the verified package feed and required SDK:

```powershell
dotnet run --project scripts/TreeAtlasCooker -c Release -p:TreeAtlasBootstrap=true -- src/WorldsYetUnseen.Client/Assets/TreeAtlas
dotnet run --project scripts/TreeAtlasCooker -c Release -- --proof
```

The explicit producer-only bootstrap omits the not-yet-produced embedded atlas. Normal builds require all seven files. The second command builds normally and verifies source hashes, cooked formats/mips, layered geometry limits/landmarks, TBN, uint identities and atomic target generations. Production never runs the cooker.

Native/visual evidence and required CI must cover the final commit before technical approval. The existing Boulder, terrain, Night Sky, R09 and installed qualifications keep their original scope.
