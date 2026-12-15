using System.Security.Cryptography;
using System.Text.Json;
using Groundwork.Rendering.Textures;

if (args.Length != 2) throw new ArgumentException("Supply the existing original TreeAtlas base.tga and TreeCutoutAtlas output directory.");
var source = File.ReadAllBytes(args[0]);
if (source.Length != 18 + 128 * 128 * 4 || Convert.ToHexStringLower(SHA256.HashData(source)) !=
    "c9ccfa62427c626939202c5b6dc68862297ab40613241a7a409493e0cc1b9fa3")
    throw new InvalidDataException("The cutout recipe requires the exact original opaque WYU albedo source.");
// Original integer alpha recipe. RGB/bark remain byte-identical to the existing authored atlas.
// Two broad diagonal needle/branch combs keep visible apertures in the near/far LOD views.
for (int y = 0; y < 128; y++)
for (int x = 64; x < 128; x++)
{
    int local = x - 64;
    bool needle = ((local + (y / 8) * 3) & 15) < 10 && ((y + local / 2) & 31) < 24;
    source[18 + (y * 128 + x) * 4 + 3] = needle ? (byte)255 : (byte)0;
}
var limits = new TextureLimits(131072, 131072, 131072, 128, 8);
var error = TextureCooker.CookTga32(source, new(TextureColorSpace.Srgb, TextureSemantic.Color, 8) { AlphaMaskCutoff = .5f }, limits, out var map);
if (error != TextureCookError.None || map is null) throw new InvalidDataException($"Cutout cook failed: {error}.");
error = TextureCooker.ReadCooked(map.CanonicalBytes, map.AssetId, limits, out var checkedMap);
if (error != TextureCookError.None || checkedMap is null || checkedMap.Mips.Length != 8 || checkedMap.AlphaMaskCutoff != .5f)
    throw new InvalidDataException("Cutout cooked roundtrip failed.");
Directory.CreateDirectory(args[1]);
File.WriteAllBytes(Path.Combine(args[1], "base.tga"), source);
File.WriteAllBytes(Path.Combine(args[1], "base.gwtx"), map.CanonicalBytes);
var manifest = new
{
    recipe = "wyu-authored-cutout-bark-needles-v2",
    provenance = "Original deterministic WYU integer alpha recipe over original authored WYU RGB; no external source images.",
    width = 128, height = 128, mipCount = 8, cutoff = .5f, file = "base.gwtx",
    sourceSha256 = Convert.ToHexStringLower(SHA256.HashData(source)),
    cookedSha256 = Convert.ToHexStringLower(SHA256.HashData(map.CanonicalBytes)),
    opaqueRgbSourceSha256 = "c9ccfa62427c626939202c5b6dc68862297ab40613241a7a409493e0cc1b9fa3",
    mipPolicy = "coverage-preserving-alpha-at-0.5-nearest-reachable-no-dither-v2"
};
File.WriteAllText(Path.Combine(args[1], "manifest.json"),
    JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }) + "\n");
Console.WriteLine("PASS: original bounded tree cutout albedo cooked and roundtripped; existing normal/roughness maps unchanged.");
