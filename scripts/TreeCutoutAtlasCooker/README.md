# Original cutout tree albedo

From the repository root, after verifying the pinned engine packages:

```powershell
dotnet run --project scripts/TreeCutoutAtlasCooker -c Release -p:TreeCutoutAtlasBootstrap=true -- src/WorldsYetUnseen.Client/Assets/TreeAtlas/base.tga src/WorldsYetUnseen.Client/Assets/TreeCutoutAtlas
```

The recipe requires the exact original WYU opaque albedo source digest, changes only the alpha channel of its needle half, and cooks a bounded 128² RGBA8 sRGB image with eight mips. Bark alpha remains 255 at source resolution. The manifest binds both original/source and cooked bytes. The existing original normal/roughness maps are reused byte-for-byte; the atomic appearance retains twelve targets.

The integer comb mask is independently authored from the existing original WYU atlas. It is an opt-in stylized material pilot, not a scan or final foliage art. Existing semantic mip filtering is used; fine holes can merge at coarse mips. No coverage-preserving mip, shadow or submesh capability is claimed.
