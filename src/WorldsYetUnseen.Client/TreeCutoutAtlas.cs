using System.Security.Cryptography;
using System.Text.Json;
using Groundwork.Rendering.Textures;

namespace WorldsYetUnseen.Client;

/// <summary>One bounded authored alpha albedo; existing normal and roughness maps are reused unchanged.</summary>
internal static class TreeCutoutAtlas
{
    internal static string Recipe => TreeBarkSelection.Brown ? "wyu-brown-bark-authored-cutout-needles-v1" : "wyu-pine-bark-authored-cutout-needles-v3";
    internal const string MipPolicy = "coverage-preserving-alpha-at-0.5-nearest-reachable-no-dither-v2";
    private static string Prefix => TreeBarkSelection.Brown ? "WorldsYetUnseen.Client.Assets.TreeBrownCutoutAtlas." : "WorldsYetUnseen.Client.Assets.TreeCutoutAtlas.";
    private static readonly Lazy<CookedTexture[]> Cached = new(Load);
    internal static ReadOnlySpan<CookedTexture> Maps => Cached.Value;

    internal static void VerifySourceHash()
    {
        _ = Maps;
        using var manifest = ReadManifest();
        using var source = Open("base.tga");
        if (source.Length != 18 + 128 * 128 * 4 || Convert.ToHexStringLower(SHA256.HashData(source)) !=
            manifest.RootElement.GetProperty("sourceSha256").GetString())
            throw new InvalidDataException("Cutout atlas source differs from its bounded manifest.");
    }

    private static CookedTexture[] Load()
    {
        using var manifest = ReadManifest();
        var root = manifest.RootElement;
        if (root.GetProperty("recipe").GetString() != Recipe || root.GetProperty("file").GetString() != "base.gwtx" ||
            root.GetProperty("width").GetInt32() != 128 || root.GetProperty("height").GetInt32() != 128 ||
            root.GetProperty("mipCount").GetInt32() != 8 || root.GetProperty("mipPolicy").GetString() != MipPolicy || root.GetProperty("cutoff").GetSingle() != TreeCutoutMaterials.Cutoff)
            throw new InvalidDataException("Unexpected cutout atlas recipe.");
        var hash = root.GetProperty("cookedSha256").GetString();
        var sourceHash = root.GetProperty("sourceSha256").GetString();
        if (!ValidHash(hash) || !ValidHash(sourceHash)) throw new InvalidDataException("Malformed cutout atlas digest.");
        using var stream = Open("base.gwtx");
        if (stream.Length is <= 0 or > 131072) throw new InvalidDataException("Cutout atlas is out of bounds.");
        var bytes = new byte[(int)stream.Length]; stream.ReadExactly(bytes);
        var error = TextureCooker.ReadCooked(bytes, "sha256:" + hash, new(131072, 131072, 131072, 128, 8), out var map);
        if (error != TextureCookError.None || map is not { Width: 128, Height: 128, Format: TextureFormat.Rgba8,
                Semantic: TextureSemantic.Color, ColorSpace: TextureColorSpace.Srgb } || map.Mips.Length != 8 ||
            map.SourceDigest != "sha256:" + sourceHash || map.AlphaMaskCutoff != TreeCutoutMaterials.Cutoff)
            throw new InvalidDataException($"Invalid cutout atlas ({error}).");
        // The atomic appearance still has exactly three tree maps and the same twelve slots overall.
        var opaque = TreeAtlas.OpaqueMaps;
        return [map, opaque[1], opaque[2]];
    }
    private static JsonDocument ReadManifest()
    {
        using var stream = Open("manifest.json");
        if (stream.Length is <= 0 or > 4096) throw new InvalidDataException("Cutout atlas manifest is out of bounds.");
        return JsonDocument.Parse(stream);
    }
    private static bool ValidHash(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigit);
    private static Stream Open(string name) => typeof(TreeCutoutAtlas).Assembly.GetManifestResourceStream(Prefix + name)
        ?? throw new InvalidDataException($"Missing cutout atlas resource: {name}.");
}
