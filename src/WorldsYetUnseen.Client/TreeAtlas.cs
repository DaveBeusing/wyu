using System.Security.Cryptography;
using System.Text.Json;
using Groundwork.Rendering.Materials;
using Groundwork.Rendering.Textures;

namespace WorldsYetUnseen.Client;

/// <summary>Bounded embedded Pine Bark and original foliage atlas, cooked offline by scripts/TreeAtlasCooker.</summary>
internal static class TreeAtlas
{
    internal const int MapCount = 3;
    internal static string Recipe => TreeBarkSelection.Brown ? "wyu-brown-bark-authored-needles-v1" : "wyu-pine-bark-authored-needles-v2";
    private const int MaximumBytes = 131072;
    internal static string Prefix => TreeBarkSelection.Brown ? "WorldsYetUnseen.Client.Assets.TreeBrownAtlas." : "WorldsYetUnseen.Client.Assets.TreeAtlas.";
    private static readonly Lazy<CookedTexture[]> Cached = new(Load);
    internal static ReadOnlySpan<CookedTexture> Maps => TreeCutoutMaterials.Enabled ? TreeCutoutAtlas.Maps : Cached.Value;
    internal static ReadOnlySpan<CookedTexture> OpaqueMaps => Cached.Value;
    internal static PbrMaterialDescriptor Descriptor()
    {
        var maps = Maps;
        return new(System.Numerics.Vector3.One, 0, .85f, 1, System.Numerics.Vector3.Zero, 1,
            new MaterialTextureSet(baseColor: new(MaterialTextureSemantic.BaseColor, maps[0].AssetId),
                normal: new(MaterialTextureSemantic.Normal, maps[1].AssetId),
                roughness: new(MaterialTextureSemantic.Roughness, maps[2].AssetId)));
    }
    internal static void VerifySourceHashes()
    {
        _ = Maps;
        using var manifestStream = Open("manifest.json");
        using var manifest = JsonDocument.Parse(manifestStream);
        foreach (var entry in manifest.RootElement.GetProperty("assets").EnumerateArray())
        {
            var file = entry.GetProperty("file").GetString()!;
            // Names and size have already been admitted by Load; this is only an offline proof path.
            using var source = Open(file.Replace(".gwtx", ".tga", StringComparison.Ordinal));
            if (source.Length != 18 + 128 * 128 * 4) throw new InvalidDataException("Tree source atlas is out of bounds.");
            if (Convert.ToHexStringLower(SHA256.HashData(source)) != entry.GetProperty("sourceSha256").GetString())
                throw new InvalidDataException("Tree source atlas hash differs from its manifest.");
        }
    }
    private static CookedTexture[] Load()
    {
        using var manifestStream = Open("manifest.json");
        if (manifestStream.Length is <= 0 or > 8192) throw new InvalidDataException("Tree atlas manifest is out of bounds.");
        using var manifest = JsonDocument.Parse(manifestStream);
        var root = manifest.RootElement;
        if (root.GetProperty("recipe").GetString() != Recipe || root.GetProperty("width").GetInt32() != 128 ||
            root.GetProperty("height").GetInt32() != 128 || root.GetProperty("mipCount").GetInt32() != 8)
            throw new InvalidDataException("Unexpected tree atlas recipe.");
        var entries = root.GetProperty("assets");
        if (entries.GetArrayLength() != MapCount) throw new InvalidDataException("Unexpected tree atlas map count.");
        string[] names = ["base.gwtx", "normal.gwtx", "roughness.gwtx"];
        var maps = new CookedTexture[MapCount];
        var limits = new TextureLimits(MaximumBytes, MaximumBytes, MaximumBytes, 128, 8);
        for (int index = 0; index < MapCount; index++)
        {
            var entry = entries[index];
            if (entry.GetProperty("file").GetString() != names[index]) throw new InvalidDataException("Unexpected tree atlas map order.");
            var hash = entry.GetProperty("cookedSha256").GetString();
            var sourceHash = entry.GetProperty("sourceSha256").GetString();
            if (!ValidHash(hash) || !ValidHash(sourceHash)) throw new InvalidDataException("Tree atlas hash is malformed.");
            using var stream = Open(names[index]);
            if (stream.Length is <= 0 or > MaximumBytes) throw new InvalidDataException("Tree atlas map is out of bounds.");
            var bytes = new byte[(int)stream.Length]; stream.ReadExactly(bytes);
            var error = TextureCooker.ReadCooked(bytes, "sha256:" + hash, limits, out var texture);
            var semantic = index == 0 ? TextureSemantic.Color : index == 1 ? TextureSemantic.Normal : TextureSemantic.Data;
            var space = index == 0 ? TextureColorSpace.Srgb : TextureColorSpace.Linear;
            if (error != TextureCookError.None || texture is not { Width: 128, Height: 128, Format: TextureFormat.Rgba8 } ||
                texture.Semantic != semantic || texture.ColorSpace != space || texture.Mips.Length != 8 ||
                texture.SourceDigest != "sha256:" + sourceHash)
                throw new InvalidDataException($"Invalid tree atlas map {names[index]} ({error}).");
            maps[index] = texture;
        }
        return maps;
    }
    private static bool ValidHash(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigit);
    private static Stream Open(string name) => typeof(TreeAtlas).Assembly.GetManifestResourceStream(Prefix + name)
        ?? throw new InvalidDataException($"Missing tree atlas resource: {name}.");
}
