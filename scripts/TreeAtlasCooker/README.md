# Original opaque tree atlas

`TreeAtlasCooker` authors the bark/needle atlas entirely from the versioned integer pixel recipe in Program.cs. There are no external source images. The left 64 pixels are bark, the right 64 pixels opaque needles. UV charts retain an eight-pixel gutter at native mip zero and two pixels at the existing coarse mip two. Both polygonal LODs preserve all existing triangle positions and winding and use the same chart regions. The tree remains the existing joined opaque cone model; cutout, submeshes and prop shadows are not implemented.

From the repository root, using the verified consumer SDK/package feed:

```powershell
dotnet run --project scripts/TreeAtlasCooker -c Release -p:TreeAtlasBootstrap=true -- src/WorldsYetUnseen.Client/Assets/TreeAtlas
dotnet run --project scripts/TreeAtlasCooker -c Release -- --proof
```

Ordinary Client builds reject any missing source, map or manifest. The explicit `TreeAtlasBootstrap=true` property is required only for the initial offline producer build before its output exists. Runtime never accepts missing assets.

The first command writes three original 128×128 32-bit RGBA8 TGA sources, three bounded GWTX resources with all eight mips and their SHA256 manifest. The second rebuild includes those resources and runs the public CPU-only `TreeMaterialProof.Run()` entry. Runtime only decodes the checked embedded cooked resources once; it never authors/cooks textures. Geometry attributes are generated once and cached in the existing GWVA route, as with the Boulder mapping.

Enable with `WYU_TREE_UV_MATERIALS=1` together with the existing compatible `WYU_PROP_UV_MATERIALS=1` setup. This adds full uint prop material key 3 and three targets to the existing nine, using the shared texture owner and atomic palette publication. It does not change legacy six-target or Boulder nine-target protocols or qualify their recorded results for the twelve-target configuration. Source-only implementation requires functional/visual/LOD verification before delivery.
