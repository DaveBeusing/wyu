using Groundwork.Rendering.Textures;

// Offline only: fixed, verified PR185 candidates; no downloads or runtime texture owner.
internal static class BrownBarkAtlasSource
{
    internal const string Recipe = "wyu-brown-bark-authored-needles-v1";
    internal static readonly string[] CandidateHashes =
    [
        "c1a7b4f8d42b32b70c0fa4f5dd9c51223300116743eeb7a165bf0693643d8943",
        "afaa51c23628c6f5997dcee3a9748dfd64e70913a26c2a8962fd3a0caf40b3a8",
        "5d7c149aa80727a724df4c90a7e145e8e1736e21be2af73e51a1c664f464cc09"
    ];
    internal static readonly string[] SourceHashes =
    [
        "22144dbe0e9f1cfd44de3f3c8311c898fe672f087c1e81a18baab77476dc046f",
        "927eebec151c2316e8b6dbdb8f20afa8d28275d6beac2fcee02e8e031eb78a61",
        "346e756131c7409fef357f6aa391f1d8b2db815fd965f0f5529fe76a2baf26ae"
    ];
    internal static CookedTexture[] Load(string directory)
    {
        string[] names = ["bark_brown_02_diff.gwtx", "bark_brown_02_normal.gwtx", "bark_brown_02_rough.gwtx"];
        var result = new CookedTexture[3];
        var limits = new TextureLimits(2 * 1024 * 1024, 2 * 1024 * 1024, 2 * 1024 * 1024, 512, 10);
        for (int i = 0; i < names.Length; i++)
        {
            using var stream = File.OpenRead(Path.Combine(directory, names[i]));
            if (stream.Length is <= 0 or > 2 * 1024 * 1024)
                throw new InvalidDataException("Brown bark candidate exceeds its fixed input bound.");
            var bytes = new byte[(int)stream.Length]; stream.ReadExactly(bytes);
            var error = TextureCooker.ReadCooked(bytes, "sha256:" + CandidateHashes[i], limits, out var map);
            var semantic = i == 0 ? TextureSemantic.Color : i == 1 ? TextureSemantic.Normal : TextureSemantic.Data;
            var space = i == 0 ? TextureColorSpace.Srgb : TextureColorSpace.Linear;
            if (error != TextureCookError.None || map is not { Width: 512, Height: 512, Format: TextureFormat.Rgba8 } ||
                map.Mips.Length != 10 || map.Semantic != semantic || map.ColorSpace != space || map.AlphaMaskCutoff is not null)
                throw new InvalidDataException($"Invalid verified brown bark candidate {names[i]} ({error}).");
            result[i] = map;
        }
        return result;
    }

}
