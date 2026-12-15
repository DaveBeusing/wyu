# Original cutout tree albedo

From the repository root, after verifying the pinned engine packages:

```powershell
dotnet run --project scripts/TreeCutoutAtlasCooker -c Release -p:TreeCutoutAtlasBootstrap=true -- src/WorldsYetUnseen.Client/Assets/TreeAtlas/base.tga src/WorldsYetUnseen.Client/Assets/TreeCutoutAtlas
```

The recipe requires the exact original WYU opaque albedo source digest, changes only the alpha channel of its needle half, and cooks a bounded 128² RGBA8 sRGB image with eight mips. Bark alpha remains 255 at source resolution. The manifest binds both original/source and cooked bytes. The existing original normal/roughness maps are reused byte-for-byte; the atomic appearance retains twelve targets.

The integer comb mask is independently authored from the existing original WYU atlas. It is an opt-in stylized material pilot, not a scan or final foliage art. Recipe v2 requests the verified engine cooker's alpha-coverage adjustment at the same0.5 cutoff as the native tree mask. RGB retains the existing semantic filter. Each mip selects the nearest reachable passing-texel count without spatial dithering; equal-alpha groups and very small mips can prevent exact base-level coverage. Fine holes can still merge. The CPU cutout contract proof prints actual passing counts and checks error against the unadjusted box-filter baseline and finite texel/tie bounds. No shadow or submesh capability is added.

Regeneration requires a regular verified engine package supporting `TextureCookRecipe.AlphaMaskCutoff` and cooked recipe v2. Keep the source, cooked image and manifest together. Run `WorldsYetUnseen.Client.exe --tree-cutout-material-contract-proof` after the ordinary consumer build. Native visual and performance evidence remains tied to its exact candidate; old captures do not qualify this new asset.
