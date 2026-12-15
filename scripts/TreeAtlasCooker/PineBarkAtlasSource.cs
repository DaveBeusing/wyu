using Groundwork.Rendering.Textures;

// Offline only: fixed, verified PR185 candidates; no downloads or runtime texture owner.
internal static class PineBarkAtlasSource
{
    internal const string Recipe = "wyu-pine-bark-authored-needles-v2";
    internal static readonly string[] CandidateHashes =
    [
        "a78a09b4817f74fa61e8f80cd85d5feb4b3b419a7229eb219457a76fc2a7dd0c",
        "8af9e726f15a6ef6b6729a76c75a4e6fc036baddcd60865e10b3d97b40973737",
        "8f475c2ebe7ef329f206c7758ae7aa129ec67d2804343d59d0ccad98db361a0f"
    ];
    internal static readonly string[] SourceHashes =
    [
        "8496fcea72b809f95d0091fb93da74ef5944033eec33ea0b58101a9bf755f042",
        "2ebfb0253eb241dc3f5315f8c83ff1da140013131945710f144b581c00b90cb6",
        "1da08baf755375ce7c4b2594fca51d3b1985f4ffce8172cc134218e2796bfa92"
    ];
    internal static CookedTexture[] Load(string directory)
    {
        string[] names = ["pine_bark_diff.gwtx", "pine_bark_normal.gwtx", "pine_bark_rough.gwtx"];
        var result = new CookedTexture[3];
        var limits = new TextureLimits(2 * 1024 * 1024, 2 * 1024 * 1024, 2 * 1024 * 1024, 512, 10);
        for (int i = 0; i < names.Length; i++)
        {
            using var stream = File.OpenRead(Path.Combine(directory, names[i]));
            if (stream.Length is <= 0 or > 2 * 1024 * 1024)
                throw new InvalidDataException("Pine bark candidate exceeds its fixed input bound.");
            var bytes = new byte[(int)stream.Length]; stream.ReadExactly(bytes);
            var error = TextureCooker.ReadCooked(bytes, "sha256:" + CandidateHashes[i], limits, out var map);
            var semantic = i == 0 ? TextureSemantic.Color : i == 1 ? TextureSemantic.Normal : TextureSemantic.Data;
            var space = i == 0 ? TextureColorSpace.Srgb : TextureColorSpace.Linear;
            if (error != TextureCookError.None || map is not { Width: 512, Height: 512, Format: TextureFormat.Rgba8 } ||
                map.Mips.Length != 10 || map.Semantic != semantic || map.ColorSpace != space || map.AlphaMaskCutoff is not null)
                throw new InvalidDataException($"Invalid verified pine bark candidate {names[i]} ({error}).");
            result[i] = map;
        }
        return result;
    }

    internal static void Compose(byte[] tga, CookedTexture map)
    {
        // Integer area boxes map the whole512 tile into the existing48x112 usable UV chart.
        // Periodic gutters make endpoint texels match atU8/56 andV8/120. Top-left DX channels,
        // no green inversion, UV/TBN/geometry changes or adjustments to the authored foliage half.
        var pixels = map.Payload.Slice(map.Mips[0].Offset, map.Mips[0].ByteLength);
        for (int y = 0; y < 128; y++)
        for (int x = 0; x < 64; x++)
        {
            double r = 0, g = 0, b = 0;
            int u = (x - 8 + 48) % 48, v = (y - 8 + 112) % 112;
            int x0 = u * 512 / 48, x1 = (u + 1) * 512 / 48;
            int y0 = v * 512 / 112, y1 = (v + 1) * 512 / 112;
            int count = (x1 - x0) * (y1 - y0);
            for (int sy = y0; sy < y1; sy++)
            for (int sx = x0; sx < x1; sx++)
            {
                int p = (sy * 512 + sx) * 4;
                if (pixels[p + 3] != 255) throw new InvalidDataException("Bark must remain opaque.");
                if (map.Semantic == TextureSemantic.Color)
                { r += Linear(pixels[p]); g += Linear(pixels[p + 1]); b += Linear(pixels[p + 2]); }
                else
                { r += pixels[p] / 255d; g += pixels[p + 1] / 255d; b += pixels[p + 2] / 255d; }
            }
            r /= count; g /= count; b /= count;
            if (map.Semantic == TextureSemantic.Normal)
            {
                r = 2 * r - 1; g = 2 * g - 1; b = 2 * b - 1;
                double length = Math.Sqrt(r * r + g * g + b * b);
                if (length <= 1e-12) { r = 0; g = 0; b = 1; }
                else { r /= length; g /= length; b /= length; }
                r = r * .5 + .5; g = g * .5 + .5; b = b * .5 + .5;
            }
            if (map.Semantic == TextureSemantic.Color) { r = Srgb(r); g = Srgb(g); b = Srgb(b); }
            int output = 18 + (y * 128 + x) * 4;
            tga[output] = Quantize(b); tga[output + 1] = Quantize(g); tga[output + 2] = Quantize(r);
            tga[output + 3] = 255;
        }
    }
    private static double Linear(byte value) => value / 255d <= .04045 ? value / 255d / 12.92 : Math.Pow((value / 255d + .055) / 1.055, 2.4);
    private static double Srgb(double value) => value <= .0031308 ? 12.92 * value : 1.055 * Math.Pow(value, 1 / 2.4) - .055;
    private static byte Quantize(double value) => (byte)Math.Round(Math.Clamp(value, 0, 1) * 255);
}
