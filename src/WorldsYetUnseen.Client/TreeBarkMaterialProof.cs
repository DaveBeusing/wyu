using System.Security.Cryptography;
using Groundwork.Rendering.Textures;

namespace WorldsYetUnseen.Client;

/// <summary>CPU regressions against the original atlas's foliage and complete alpha chain.</summary>
internal static class TreeBarkMaterialProof
{
    internal static void VerifyOpaque()
    {
        string[] names = ["base", "normal", "roughness"];
        // Captured from the original embedded v1 TGA right halves before bark replacement.
        string[] foliageHashes =
        [
            "94f9ee7b2ba757556f90f8c2c2ca7d269a2bbe7f43b45f37ef0c0d385cd0e97e",
            "0bafdbb000a1e87698dfae59254e20716e200a8e0ee7fc75c73ffd6ce4de9342",
            "d83a0c66779c0013bf425d834f7c83d06dc393fe000e8b94bfd023a4d4255b8b"
        ];
        var maps = TreeAtlas.OpaqueMaps;
        for (int index = 0; index < names.Length; index++)
        {
            using var stream = typeof(TreeAtlas).Assembly.GetManifestResourceStream(
                "WorldsYetUnseen.Client.Assets.TreeAtlas." + names[index] + ".tga")
                ?? throw new InvalidOperationException("Missing embedded bark atlas source.");
            Require(stream.Length == 18 + 128 * 128 * 4, "Bark source escaped the existing atlas bound.");
            var bytes = new byte[(int)stream.Length]; stream.ReadExactly(bytes);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            for (int y = 0; y < 128; y++) hash.AppendData(bytes.AsSpan(18 + (y * 128 + 64) * 4, 64 * 4));
            Require(Convert.ToHexStringLower(hash.GetHashAndReset()) == foliageHashes[index],
                "Pine Bark changed original foliage RGB/normal/roughness/alpha bytes.");
            var pixels = maps[index].Payload.Slice(maps[index].Mips[0].Offset, 128 * 128 * 4);
            var colors = new HashSet<int>();
            for (int y = 0; y < 128; y++)
            for (int x = 0; x < 64; x++)
            {
                int p = (y * 128 + x) * 4;
                Require(pixels[p + 3] == 255, "Pine Bark must remain opaque.");
                Require(pixels[p] == bytes[18 + p + 2] && pixels[p + 1] == bytes[18 + p + 1] &&
                    pixels[p + 2] == bytes[18 + p], "Atlas channel order/orientation changed while cooking.");
                if (index == 0) colors.Add(pixels[p] << 16 | pixels[p + 1] << 8 | pixels[p + 2]);
                if (index == 1)
                {
                    double nx = pixels[p] / 127.5 - 1, ny = pixels[p + 1] / 127.5 - 1, nz = pixels[p + 2] / 127.5 - 1;
                    double length = Math.Sqrt(nx * nx + ny * ny + nz * nz);
                    Require(length is > .99 and < 1.01 && nz > 0, "Bark DX normals are not quantized unit upper-hemisphere vectors.");
                }
                if (index == 2) Require(pixels[p] == pixels[p + 1] && pixels[p] == pixels[p + 2],
                    "Bark roughness no longer uses the existing linear scalar channel.");
            }
            for (int y = 0; y < 128; y++)
                Require(pixels.Slice((y * 128 + 8) * 4, 4).SequenceEqual(pixels.Slice((y * 128 + 56) * 4, 4)),
                    "Bark trunk angular UV endpoints lost their matching periodic gutter texels.");
            for (int x = 0; x < 64; x++)
                Require(pixels.Slice((8 * 128 + x) * 4, 4).SequenceEqual(pixels.Slice((120 * 128 + x) * 4, 4)),
                    "Bark vertical chart endpoints lost their periodic gutter texels.");
            if (index == 0) Require(colors.Count > 128, "Pine Bark did not replace the authored stripe palette with scan variation.");
        }
        Console.WriteLine("PASS: Pine Bark source/cooked channel mapping, normalized DX normals and original foliage source hashes.");
    }

    internal static void VerifyCutout(CookedTexture albedo)
    {
        // Exact alpha bytes of all eight original coverage-adjusted mips, captured before this change.
        var alpha = new byte[21845]; int cursor = 0;
        foreach (var mip in albedo.Mips)
        {
            var pixels = albedo.Payload.Slice(mip.Offset, mip.ByteLength);
            for (int p = 3; p < pixels.Length; p += 4) alpha[cursor++] = pixels[p];
        }
        Require(cursor == alpha.Length && Convert.ToHexStringLower(SHA256.HashData(alpha)) ==
            "298f4c30e3687f8d7eeda8a1056c5e1a2658719e55537382fe956f50a1845063",
            "Bark replacement changed the existing .5 coverage alpha chain.");
        var opaque = TreeAtlas.OpaqueMaps[0];
        var cutoutPixels = albedo.Payload.Slice(albedo.Mips[0].Offset, 128 * 128 * 4);
        var opaquePixels = opaque.Payload.Slice(opaque.Mips[0].Offset, 128 * 128 * 4);
        for (int p = 0; p < cutoutPixels.Length; p += 4)
            Require(cutoutPixels.Slice(p, 3).SequenceEqual(opaquePixels.Slice(p, 3)),
                "Cutout changed Pine Bark or original foliage base RGB.");
        Console.WriteLine("PASS: unchanged complete cutout alpha chain at0.5 and unchanged top-mip RGB.");
    }
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
