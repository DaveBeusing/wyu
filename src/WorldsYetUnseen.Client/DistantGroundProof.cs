using Groundwork.Rendering.Textures;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

/// <summary>CPU checks of the filtered ground textures: their levels fit the credits and keep distant ground calm.</summary>
internal static class DistantGroundProof
{
    // Ground seen from 155 m at a view of 1.05 radians and 810 rows, 270 m away. The maps repeat every 4 m.
    private const double PixelsAcross = 700, HeightMeters = 155, DistanceMeters = 270, RepeatMeters = 4;
    // The globe stays at this level of the maps.
    private const int OrbitLevel = 2, Pixels = 128;

    internal static void Verify(OrbitTerrainMaterials materials)
    {
        Require(OrbitTerrainMaterials.IsFilteringRequested(null) && OrbitTerrainMaterials.IsFilteringRequested("") &&
            OrbitTerrainMaterials.IsFilteringRequested("1") && !OrbitTerrainMaterials.IsFilteringRequested("off") &&
            !OrbitTerrainMaterials.IsFilteringRequested("0"), "Ground textures must be filtered unless WYU_TERRAIN_FILTERING=off.");
        materials.VerifyFilteredTierBudgets();
        for (var index = 0; index < materials.Targets.Length; index++)
        {
            var slot = materials.Targets[index].Slot;
            if (slot.IsProp || slot.Semantic != Groundwork.Rendering.Materials.MaterialTextureSemantic.BaseColor)
                continue;
            var (before, after) = Flicker(materials.Maps[index]);
            Require(after < before / 4, $"Distant {(ReferenceTerrainMaterial)slot.Material} flickers ({after:F1} against {before:F1} without filtering).");
            Console.WriteLine($"PASS: distant {(ReferenceTerrainMaterial)slot.Material} changes by {after:F1} instead of {before:F1} of 255 when the view moves by half a pixel.");
        }
    }

    /// <summary>Mean change of the brightness when the view moves by half a pixel, with a single level and filtered.</summary>
    private static (double Single, double Filtered) Flicker(CookedTexture map)
    {
        const double across = DistanceMeters / PixelsAcross / RepeatMeters, down = across * DistanceMeters / HeightMeters;
        // The shader takes the level of the longer side of a pixel.
        var level = Math.Clamp(Math.Log2(down * map.Mips[0].Width), OrbitLevel, map.Mips.Length - 1);
        var fine = (int)level;
        double single = 0, filtered = 0;
        for (var y = 0; y < Pixels; y++)
        for (var x = 0; x < Pixels; x++)
        {
            double u = x * across, v = y * down, next = u + across / 2;
            single += Square(Nearest(u, v) - Nearest(next, v));
            filtered += Square(Trilinear(u, v) - Trilinear(next, v));
        }
        return (Math.Sqrt(single) / Pixels, Math.Sqrt(filtered) / Pixels);

        double Nearest(double u, double v) => Texel(OrbitLevel, (int)(u * map.Mips[OrbitLevel].Width), (int)(v * map.Mips[OrbitLevel].Height));

        double Trilinear(double u, double v) => double.Lerp(Bilinear(fine, u, v), Bilinear(Math.Min(fine + 1, map.Mips.Length - 1), u, v), level - fine);

        double Bilinear(int mip, double u, double v)
        {
            var (x, y) = (u * map.Mips[mip].Width - .5, v * map.Mips[mip].Height - .5);
            var (left, top) = ((int)Math.Floor(x), (int)Math.Floor(y));
            return double.Lerp(double.Lerp(Texel(mip, left, top), Texel(mip, left + 1, top), x - left),
                double.Lerp(Texel(mip, left, top + 1), Texel(mip, left + 1, top + 1), x - left), y - top);
        }

        // The edges of every level are powers of two.
        double Texel(int mip, int x, int y)
        {
            var size = map.Mips[mip];
            var pixel = map.Payload.Slice(size.Offset + ((y & size.Height - 1) * size.Width + (x & size.Width - 1)) * 4, 3);
            return .2126 * pixel[0] + .7152 * pixel[1] + .0722 * pixel[2];
        }

        static double Square(double value) => value * value;
    }

    private static void Require(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
}
