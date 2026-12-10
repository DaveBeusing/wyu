using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;
using Groundwork.Rendering.Textures;

if (args is ["--proof"])
{
    WorldsYetUnseen.Client.TreeMaterialProof.Run();
    return;
}
if (args.Length != 1) throw new ArgumentException("Supply the TreeAtlas output directory.");
Directory.CreateDirectory(args[0]);
var entries = new List<object>();
foreach (var map in new[] { "base", "normal", "roughness" })
{
    var tga = Source(map);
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
File.WriteAllText(Path.Combine(args[0], "manifest.json"), JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }) + "\n");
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
