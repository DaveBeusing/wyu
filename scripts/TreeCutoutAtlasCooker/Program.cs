using System.Security.Cryptography;
using System.Text.Json;
using Groundwork.Rendering.Textures;

bool brownBark = args is [_, _, "--bark-brown"];
bool pineBark = brownBark || args is [_, _, "--pine-bark"];
if (args.Length != 2 && !pineBark) throw new ArgumentException("Supply TreeAtlas base.tga and TreeCutoutAtlas output directory [--pine-bark].");
using var input = File.OpenRead(args[0]);
if (input.Length != 18 + 128 * 128 * 4) throw new InvalidDataException("The opaque albedo source exceeds the fixed atlas bounds.");
var source = new byte[(int)input.Length]; input.ReadExactly(source);
string opaqueHash = Convert.ToHexStringLower(SHA256.HashData(source));
if (pineBark)
{
    using var manifestStream = File.OpenRead(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[0]))!, "manifest.json"));
    if (manifestStream.Length is <= 0 or > 8192) throw new InvalidDataException("Opaque bark manifest exceeds its fixed bound.");
    using var opaqueManifest = JsonDocument.Parse(manifestStream);
    var root = opaqueManifest.RootElement;
    if (root.GetProperty("recipe").GetString() != (brownBark ? "wyu-brown-bark-authored-needles-v1" : "wyu-pine-bark-authored-needles-v2") ||
        root.GetProperty("assets")[0].GetProperty("sourceSha256").GetString() != opaqueHash)
        throw new InvalidDataException("The cutout requires the matching offline pine bark atlas recipe.");
}
else if (opaqueHash != "c9ccfa62427c626939202c5b6dc68862297ab40613241a7a409493e0cc1b9fa3")
    throw new InvalidDataException("The default cutout recipe requires the exact original opaque WYU albedo source.");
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
    recipe = brownBark ? "wyu-brown-bark-authored-cutout-needles-v1" : pineBark ? "wyu-pine-bark-authored-cutout-needles-v3" : "wyu-authored-cutout-bark-needles-v2",
    provenance = brownBark ? "Original WYU foliage/alpha over Poly Haven bark_brown_02 CC0-1.0; exact source/cooked identities in sibling opaque atlas manifest." : pineBark ? "Original WYU foliage/alpha over Poly Haven pine_bark CC0-1.0; source/cooked channel provenance in sibling TreeAtlas manifest." : "Original deterministic WYU integer alpha recipe over original authored WYU RGB; no external source images.",
    width = 128, height = 128, mipCount = 8, cutoff = .5f, file = "base.gwtx",
    sourceSha256 = Convert.ToHexStringLower(SHA256.HashData(source)),
    cookedSha256 = Convert.ToHexStringLower(SHA256.HashData(map.CanonicalBytes)),
    opaqueRgbSourceSha256 = opaqueHash,
    mipPolicy = "coverage-preserving-alpha-at-0.5-nearest-reachable-no-dither-v2"
};
File.WriteAllText(Path.Combine(args[1], "manifest.json"),
    JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }) + "\n");
Console.WriteLine("PASS: original bounded tree cutout albedo cooked and roundtripped; existing normal/roughness maps unchanged.");
