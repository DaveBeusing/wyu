using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;
using Groundwork.Rendering.Textures;

if (args is ["--proof"])
{
    WorldsYetUnseen.Client.TreeMaterialProof.Run();
    return;
}
bool brownBark = args is [_, "--bark-brown", _];
bool pineBark = brownBark || args is [_, "--pine-bark", _];
if (args.Length != 1 && !pineBark) throw new ArgumentException("Supply output-directory [--pine-bark verified-candidate-directory].");
var bark = brownBark ? BrownBarkAtlasSource.Load(args[2]) : pineBark ? PineBarkAtlasSource.Load(args[2]) : null;
Directory.CreateDirectory(args[0]);
var entries = new List<object>();
foreach (var map in new[] { "base", "normal", "roughness" })
{
    var tga = Source(map);
    int mapIndex = map == "base" ? 0 : map == "normal" ? 1 : 2;
    if (bark is not null) PineBarkAtlasSource.Compose(tga, bark[mapIndex]);
    var semantic = map == "base" ? TextureSemantic.Color : map == "normal" ? TextureSemantic.Normal : TextureSemantic.Data;
    var space = map == "base" ? TextureColorSpace.Srgb : TextureColorSpace.Linear;
    var limits = new TextureLimits(131072, 131072, 131072, 128, 8);
    var error = TextureCooker.CookTga32(tga, new(space, semantic, 8), limits, out var cooked);
    if (error != TextureCookError.None || cooked is null) throw new InvalidDataException($"Tree atlas cook: {error}.");
    error = TextureCooker.ReadCooked(cooked.CanonicalBytes, cooked.AssetId, limits, out var checkedMap);
    if (error != TextureCookError.None || checkedMap is null || checkedMap.Mips.Length != 8)
        throw new InvalidDataException("Tree atlas cooked roundtrip failed.");
    File.WriteAllBytes(Path.Combine(args[0], map + ".tga"), tga);
    File.WriteAllBytes(Path.Combine(args[0], map + ".gwtx"), cooked.CanonicalBytes);
    entries.Add(new { file = map + ".gwtx", sourceSha256 = Hash(tga), cookedSha256 = Hash(cooked.CanonicalBytes) });
}
var manifest = new { recipe = "wyu-authored-opaque-bark-needles-v1", provenance = "Original deterministic WYU integer pixel recipe; no external source images.", width = 128, height = 128, mipCount = 8, assets = entries };
object selectedManifest = brownBark ? new { recipe = BrownBarkAtlasSource.Recipe, sourcePage = "https://polyhaven.com/a/bark_brown_02", license = "CC0-1.0", licenseUrl = "https://polyhaven.com/license", candidatePackage = "0.1.0-dev.49172614095.1", sourcePngSha256 = BrownBarkAtlasSource.SourceHashes, candidateCookedSha256 = BrownBarkAtlasSource.CandidateHashes, renderingAssemblySha256 = Hash(File.ReadAllBytes(typeof(TextureCooker).Assembly.Location)), width = 128, height = 128, mipCount = 8, assets = entries } : pineBark ? new
{
    recipe = PineBarkAtlasSource.Recipe,
    provenance = "Poly Haven pine_bark CC0-1.0 bark; original WYU foliage. Fixed PR185 verified512 GWTX to48x112 usable bark chart using integer area boxes and periodic gutters inside64x128 half, sRGB linearized, DX normals renormalized, no green inversion; source2m tile fitted to existing UV chart, no physical-scale equivalence claim.",
    sourcePage = "https://polyhaven.com/a/pine_bark", author = "Dimitrios Savva",
    publishedSourceTileWidthMeters = 2,
    sourceFiles = new[] { "pine_bark_diff_1k.png", "pine_bark_nor_dx_1k.png", "pine_bark_rough_1k.png" },
    sourceUrlPrefix = "https://dl.polyhaven.org/file/ph-assets/Textures/png/1k/pine_bark/",
    atlasCookPackage = "0.1.0-dev.49524031146.1",
    renderingAssemblySha256 = Hash(File.ReadAllBytes(typeof(TextureCooker).Assembly.Location)),
    importerVersion = TextureCooker.ImporterVersion, recipeVersion = TextureCooker.RecipeVersion,
    license = "CC0-1.0", licenseUrl = "https://polyhaven.com/license",
    candidatePackage = "0.1.0-dev.49172614095.1",
    sourcePngSha256 = PineBarkAtlasSource.SourceHashes,
    candidateCookedSha256 = PineBarkAtlasSource.CandidateHashes,
    width = 128, height = 128, mipCount = 8, assets = entries
} : manifest;
File.WriteAllText(Path.Combine(args[0], "manifest.json"),
    JsonSerializer.Serialize(selectedManifest, new JsonSerializerOptions { WriteIndented = true }) + "\n");
static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
static byte[] Source(string map)
{
    var tga = new byte[18 + 128 * 128 * 4];
    tga[2] = 2; tga[16] = 32; tga[17] = 0x28;
    BinaryPrimitives.WriteUInt16LittleEndian(tga.AsSpan(12), 128);
    BinaryPrimitives.WriteUInt16LittleEndian(tga.AsSpan(14), 128);
    for (int y = 0; y < 128; y++)
        for (int x = 0; x < 128; x++)
        {
            bool crown = x >= 64;
            int local = x & 63;
            // Integer coordinates and periodic details keep the recipe byte-stable.
            int ridge = crown ? ((local + (y & 15)) & 15) : (local & 7);
            int detail = crown ? (ridge < 3 ? 18 : -4) : (ridge < 2 ? -14 : ridge < 4 ? 8 : 0);
            int r, g, b;
            if (map == "base")
            {
                r = (crown ? 39 : 113) + detail;
                g = (crown ? 94 : 77) + detail;
                b = (crown ? 46 : 46) + detail;
            }
            else if (map == "normal")
            {
                r = 128 + (ridge < 2 ? -12 : ridge < 4 ? 12 : 0); g = 128; b = 254;
            }
            else r = g = b = (crown ? 218 : 231) + (ridge < 3 ? -5 : 3);
            int offset = 18 + (y * 128 + x) * 4;
            tga[offset] = (byte)b; tga[offset + 1] = (byte)g; tga[offset + 2] = (byte)r; tga[offset + 3] = 255;
        }
    return tga;
}
