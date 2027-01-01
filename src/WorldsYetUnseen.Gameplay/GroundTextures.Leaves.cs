using System.Numerics;

namespace WorldsYetUnseen.Gameplay;

public static partial class GroundTextures
{
    // The left half holds a sprig of broad leaves, the right half a twig of needles. A strip without a gap follows each of them.
    private const int OutlineWidth = 232, OutlineMargin = 4;
    // Alpha changes by its whole range over this distance, in lengths of a sprig. That keeps near edges sharp and smooth.
    private const float OutlineRamp = 0.06f;

    /// <summary>Places of the two feet and the tip of a triangle that shows a whole sprig of leaves or a twig of needles.</summary>
    public static (Vector2 Left, Vector2 Right, Vector2 Tip) Outline(bool needles)
    {
        float first = needles ? Size / 2 : 0;
        return (new((first + OutlineMargin) / Size, OutlineMargin / (float)Size), new((first + OutlineWidth - OutlineMargin) / Size, OutlineMargin / (float)Size),
            new((first + OutlineWidth / 2) / Size, 1 - OutlineMargin / (float)Size));
    }

    /// <summary>A place without an outline, for leaves that stay whole.</summary>
    public static readonly Vector2 Whole = new((OutlineWidth + Size / 2) / 2f / Size, 0.5f);

    /// <summary>Leaves and needles for crowns. Alpha is no height here but the outline: below 128 there is a gap. Around the
    /// triangle the picture goes on with the same share of gaps, so that its small copies stay whole.</summary>
    public static GroundTexture CreateLeaves()
    {
        float[] height = new float[Texels], light = new float[Texels], outline = new float[Texels];
        var fine = Noise(71, 64, 2, .5f);
        for (var y = 0; y < Size; y++)
        for (var x = 0; x < Size; x++)
        {
            var at = y * Size + x;
            var needles = x >= Size / 2;
            var column = needles ? x - Size / 2 : x;
            if (column >= OutlineWidth)
            {
                outline[at] = 1;
                continue;
            }
            float across = (column + .5f) / OutlineWidth - .5f, along = (y + .5f) / Size;
            // Half a turn around the middle of an edge leads back into the triangle.
            if (MathF.Abs(across) > .5f * (1 - along))
                (across, along) = (MathF.CopySign(.5f, across) - across, 1 - along);
            (outline[at], height[at], light[at]) = needles ? Needles(across, 2.2f * along) : Sprig(1.24f * across, 1.6f * along);
            light[at] += .10f * fine[at];
        }
        var texture = Finish(height, light, .004f, new(.42f, .40f, .30f), 1.2f, 0, cavity: 4, 1);
        for (var index = 0; index < Texels; index++)
            texture.Pixels[4 * index + 3] = (byte)Math.Clamp(128 + 255 * outline[index] / OutlineRamp, 0, 255);
        return texture;
    }

    // Foot and angle of each leaf, its length, half its width and its shade, from the lowest to the topmost.
    private static readonly (float Foot, float Angle, float Length, float Width, float Shade)[] SprigLeaves =
    [
        (.02f, -1.38f, .60f, .125f, -.30f), (.02f, 1.38f, .60f, .125f, -.20f), (.10f, -.92f, .62f, .145f, .05f), (.14f, .88f, .62f, .145f, -.10f),
        (.42f, -.80f, .52f, .135f, .20f), (.48f, .78f, .50f, .130f, .10f), (.74f, -.62f, .44f, .115f, -.05f), (.80f, .60f, .42f, .110f, .25f),
        (.96f, .03f, .62f, .115f, .15f),
    ];

    private static (float Outline, float Height, float Light) Sprig(float x, float y)
    {
        // The stem.
        var (best, height, light) = (MathF.Min(.016f - MathF.Abs(x), 1.1f - y), .02f, -.35f);
        foreach (var leaf in SprigLeaves)
        {
            var (sine, cosine) = MathF.SinCos(leaf.Angle);
            var along = (x * sine + (y - leaf.Foot) * cosine) / leaf.Length;
            var side = MathF.Abs(x * cosine - (y - leaf.Foot) * sine);
            if (along is <= 0 or >= 1)
            {
                best = MathF.Max(best, -MathF.Max(side, MathF.Max(-along, along - 1) * leaf.Length));
                continue;
            }
            // Broad before the middle, with a pointed tip and small teeth.
            var half = leaf.Width * MathF.Pow(MathF.Sin(MathF.PI * MathF.Pow(along, .78f)), .85f) + .004f * MathF.Sin(95 * along);
            best = MathF.Max(best, half - side);
            if (half <= side)
                continue;
            var vein = MathF.Max(0, MathF.Cos((along * leaf.Length - .8f * side) * 95));
            height = .01f * leaf.Shade + .10f * side * side / leaf.Width + .004f * vein;
            light = leaf.Shade + (side < .007f ? .35f : .14f * vein) - .18f * (1 - along);
        }
        return (best, height, light);
    }

    private static (float Outline, float Height, float Light) Needles(float x, float y)
    {
        var side = MathF.Abs(x);
        var (best, height, light) = (MathF.Min(.022f - side, 2.1f - y), .03f, -.55f);
        // Two layers: short needles above longer ones.
        for (var layer = 0; layer < 2; layer++)
        {
            const float spacing = .085f;
            var place = (y - side * (layer == 0 ? .95f : 1.5f)) / spacing + .5f * layer + (x < 0 ? .35f : 0);
            var row = MathF.Floor(place);
            var seed = (uint)((int)row * 4 + layer * 2 + (x < 0 ? 1 : 0) + 4000) * 3;
            float reach = (.5f - .5f * MathF.Max(0, row * spacing) / 2.2f) * (layer == 0 ? .74f + .24f * Chance(seed) : .46f + .20f * Chance(seed));
            var shade = (layer == 0 ? -.25f : .15f) + .35f * (Chance(seed + 1) - .5f);
            var off = MathF.Abs(place - row - .5f) * spacing * .7f;
            var half = spacing * .7f * (.46f - .22f * side / MathF.Max(reach, .01f));
            var inside = MathF.Min(half - off, reach - side);
            best = MathF.Max(best, inside);
            if (inside <= 0)
                continue;
            height = .02f * layer - 1.2f * off * off / MathF.Max(half, .004f);
            light = shade + .35f * side / MathF.Max(reach, .01f);
        }
        return (best, height, light);
    }

    // The same value from 0 to 1 for the same number.
    private static float Chance(uint seed)
    {
        seed = (seed ^ 61 ^ seed >> 16) * 9;
        seed = (seed ^ seed >> 4) * 0x27d4eb2d;
        return (seed ^ seed >> 15) / (float)uint.MaxValue;
    }
}
