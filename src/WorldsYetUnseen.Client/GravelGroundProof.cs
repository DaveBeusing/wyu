using Groundwork.Rendering.Textures;

namespace WorldsYetUnseen.Client;

/// <summary>CPU checks of the derived gravel ground: it swaps three maps, tiles without a seam and repeats less visibly.</summary>
internal static class GravelGroundProof
{
    private const int Size = 512;

    internal static void Verify(OrbitTerrainMaterials baseline)
    {
        Require(!OrbitTerrainMaterials.IsGravelRequested(null) && !OrbitTerrainMaterials.IsGravelRequested("on") &&
            OrbitTerrainMaterials.IsGravelRequested("1"), "The gravel ground must stay an explicit startup selection.");
        var gravel = OrbitTerrainMaterials.LoadWithPropMaterials(true, true, gravel: true);
        gravel.VerifyFilteredTierBudgets();
        Require(gravel.Targets.Length == baseline.Targets.Length, "The gravel ground changed the number of texture targets.");
        for (var index = 0; index < gravel.Targets.Length; index++)
        {
            var changed = index is >= 3 and < 6;
            Require(gravel.Targets[index].Slot == baseline.Targets[index].Slot &&
                gravel.Targets[index] == baseline.Targets[index] != changed, "The gravel ground must replace exactly the ochre stone maps.");
            Require(gravel.Maps[index].CanonicalBytes.Length == baseline.Maps[index].CanonicalBytes.Length,
                "The gravel ground changed the size of a map.");
        }
        for (var index = 3; index < 6; index++)
        {
            var pixels = Top(gravel.Maps[index]);
            var (inside, border) = Steps(pixels);
            Require(border < 1.25 * inside, $"Gravel map {index} shows a seam where it repeats ({border:F2} against {inside:F2}).");
        }
        double before = BroadContrast(Top(baseline.Maps[3])), after = BroadContrast(Top(gravel.Maps[3]));
        Require(after < before / 4, $"Gravel keeps broad light and dark areas ({after:F3} against {before:F3}).");
        Console.WriteLine($"PASS: gravel ground swaps three of {gravel.Targets.Length} maps at equal size, repeats without a seam and " +
            $"lowers broad contrast from {before:P1} to {after:P1}.");
    }

    private static ReadOnlySpan<byte> Top(CookedTexture map) => map.Payload.Slice(map.Mips[0].Offset, map.Mips[0].ByteLength);

    // Mean difference between neighbours, inside the tile and across its edges.
    private static (double Inside, double Border) Steps(ReadOnlySpan<byte> pixels)
    {
        double inside = 0, border = 0;
        for (var y = 0; y < Size; y++)
        for (var x = 0; x < Size; x++)
        for (var channel = 0; channel < 3; channel++)
        {
            var value = pixels[(y * Size + x) * 4 + channel];
            var right = Math.Abs(value - pixels[(y * Size + (x + 1) % Size) * 4 + channel]);
            var down = Math.Abs(value - pixels[((y + 1) % Size * Size + x) * 4 + channel]);
            if (x == Size - 1) border += right; else inside += right;
            if (y == Size - 1) border += down; else inside += down;
        }
        return (inside / (2 * Size * (Size - 1) * 3), border / (2 * Size * 3));
    }

    // Relative spread of the mean brightness of half-metre squares. This is what the eye finds first in a repeating tile.
    private static double BroadContrast(ReadOnlySpan<byte> pixels)
    {
        const int block = 64, blocks = Size / block;
        var means = new double[blocks * blocks];
        for (var y = 0; y < Size; y++)
        for (var x = 0; x < Size; x++)
        for (var channel = 0; channel < 3; channel++)
            means[y / block * blocks + x / block] += pixels[(y * Size + x) * 4 + channel];
        var mean = means.Average();
        return Math.Sqrt(means.Average(value => (value - mean) * (value - mean))) / mean;
    }

    private static void Require(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
}
