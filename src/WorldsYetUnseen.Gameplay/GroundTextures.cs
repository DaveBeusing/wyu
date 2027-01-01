using System.Numerics;

namespace WorldsYetUnseen.Gameplay;

/// <summary>One computed ground texture of <see cref="GroundTextures.Size"/> texels along each edge.</summary>
/// <param name="Pixels">Red and green are the slope along both edges, blue the lightness. 128 is zero there. Alpha is the height.</param>
/// <param name="Tone">Relative change of red, green and blue at the full lightness.</param>
/// <param name="Slope">Rise per metre at the full red or green.</param>
/// <param name="Structure">Strength of the coarse noise over the texture, from 0 to 1.</param>
/// <param name="Repeats">Repeats in <see cref="GroundTextures.PeriodMeters"/>.</param>
/// <param name="Larger">Size of the copy that stands for the texture at a distance. 1 is none.</param>
public sealed record GroundTexture(byte[] Pixels, Vector3 Tone, float Slope, float Structure, int Repeats, int Larger = 1);

/// <summary>
/// Textures for the six kinds of ground. They come from arithmetic alone, so they need no file and no license, and every start
/// gives the same ones. They hold no color: the ground keeps that of its climate. Each texture continues at its own edges.
/// </summary>
public static partial class GroundTextures
{
    public const int Kinds = 6;
    public const int Size = 512;
    public const int PeriodMeters = 256;
    private const int Mask = Size - 1, Texels = Size * Size;

    /// <summary>Computes all textures, one kind per task.</summary>
    public static GroundTexture[] Create(CancellationToken cancellation = default)
    {
        var textures = new GroundTexture[Kinds];
        Parallel.For(0, Kinds, new ParallelOptions { CancellationToken = cancellation }, kind => textures[kind] = Create((GroundKind)kind));
        return textures;
    }

    public static GroundTexture Create(GroundKind kind) => kind switch
    {
        GroundKind.Grass => Grass(),
        GroundKind.Soil => Soil(),
        GroundKind.Rock => Rock(),
        GroundKind.Sand => Sand(),
        GroundKind.Snow => Snow(),
        GroundKind.Gravel => Gravel(),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    /// <summary>Bark for trunks. It is no kind of ground. One metre along the trunk is one repeat, and the cracks follow it.</summary>
    public static GroundTexture CreateBark()
    {
        const float texel = 1f / Size;
        float[] long0 = Noise(61, 4, 3, .55f), across = Noise(62, 5, 3, .55f), fine = Noise(63, 48, 3, .6f), stain = Noise(64, 4, 3, .5f);
        float[] height = new float[Texels], light = new float[Texels];
        for (var y = 0; y < Size; y++)
        for (var x = 0; x < Size; x++)
        {
            var at = y * Size + x;
            // The same noise read faster around the trunk gives long plates. Its zero lines are the cracks between them.
            var plate = MathF.Abs(long0[At(4 * x, y)] + .10f * fine[at]);
            var split = MathF.Abs(across[At(2 * x + 90, 3 * y)] + .10f * fine[at]);
            var crack = 1 - Smooth(5.5f * plate);
            var gap = (1 - Smooth(8 * split)) * .6f;
            var fiber = fine[At(3 * x, y)];
            height[at] = -.012f * crack - .006f * gap + .005f * plate + .0012f * fiber;
            light[at] = .30f * stain[at] + .30f * fiber + .35f * plate - .55f * crack - .25f * gap;
        }
        return Finish(height, light, texel, new(.60f, .56f, .52f), 2.2f, 0, cavity: 7, 3);
    }

    // Heights are in metres, lightness is relative.
    private static GroundTexture Grass()
    {
        const float texel = 2f / Size;
        float[] height = Noise(1, 8, 4, .5f), light = new float[Texels];
        var tufts = Noise(2, 12, 2, .5f);
        for (var index = 0; index < Texels; index++)
            (height[index], light[index]) = (.006f * height[index], -.55f + .12f * tufts[index]);
        var random = new Random(0x6721);
        for (var blade = 0; blade < 13_000; blade++)
        {
            float x = Next(random) * Size, y = Next(random) * Size;
            var tuft = tufts[At((int)x, (int)y)];
            // Blades of one tuft lean apart, those of a gap are short.
            var angle = Next(random) * MathF.Tau;
            var length = (.05f + .07f * Next(random)) * (1 + .5f * tuft) / texel;
            var bend = (Next(random) - .5f) * 1.6f / length;
            var top = (.014f + .02f * Next(random)) * (1 + .5f * tuft);
            var width = 1.1f + .9f * Next(random);
            // Some old blades are pale.
            var shade = Next(random) < .07f ? .75f : -.22f + .5f * Next(random);
            for (var step = 0f; step < length; step += .7f)
            {
                var along = step / length;
                angle += .7f * bend;
                (x, y) = (x + .7f * MathF.Cos(angle), y + .7f * MathF.Sin(angle));
                Stamp(height, light, x, y, width * (1 - .75f * along * along), top * (1.9f * along - .9f * along * along), .0022f, shade + .3f * along);
            }
        }
        return Finish(height, light, texel, new(.62f, .52f, .40f), 2.2f, .9f, cavity: 9, .8f);
    }

    private static GroundTexture Soil()
    {
        const float texel = 2f / Size;
        float[] clods = Noise(11, 10, 5, .62f), fine = Noise(12, 90, 2, .6f), height = new float[Texels], light = new float[Texels];
        for (var index = 0; index < Texels; index++)
            (height[index], light[index]) = (.016f * clods[index] + .0035f * fine[index], -.25f + .25f * clods[index] + .22f * fine[index]);
        var random = new Random(0x5011);
        // Needles and thin twigs, then dead leaves above them.
        for (var twig = 0; twig < 1_500; twig++)
        {
            float x = Next(random) * Size, y = Next(random) * Size, angle = Next(random) * MathF.Tau;
            var thick = twig % 50 == 0;
            var length = (thick ? .10f + .15f * Next(random) : .02f + .035f * Next(random)) / texel;
            var (width, shade, lift) = (thick ? 2.2f : .8f, -.3f + .9f * Next(random), height[At((int)x, (int)y)] + .004f);
            for (var step = 0f; step < length; step += .7f)
            {
                angle += (Next(random) - .5f) * (thick ? .12f : .02f);
                (x, y) = (x + .7f * MathF.Cos(angle), y + .7f * MathF.Sin(angle));
                Stamp(height, light, x, y, width, lift, .0025f * width, shade);
            }
        }
        for (var leaf = 0; leaf < 420; leaf++)
            Leaf(random, height, light, texel);
        return Finish(height, light, texel, new(.95f, .86f, .74f), 1.6f, .8f, cavity: 9, .7f);
    }

    private static void Leaf(Random random, float[] height, float[] light, float texel)
    {
        float x = Next(random) * Size, y = Next(random) * Size, angle = Next(random) * MathF.Tau;
        var length = (.018f + .024f * Next(random)) / texel;
        var width = length * (.38f + .22f * Next(random));
        var (sine, cosine) = MathF.SinCos(angle);
        var (tiltX, tiltY, curl) = ((Next(random) - .5f) * .5f * texel, (Next(random) - .5f) * .5f * texel, (.1f + .35f * Next(random)) * texel / width);
        var ground = height[At((int)x, (int)y)] + .005f;
        var shade = -.35f + 1.1f * Next(random);
        var reach = (int)length + 1;
        for (var row = -reach; row <= reach; row++)
        for (var column = -reach; column <= reach; column++)
        {
            float u = (column * cosine + row * sine) / length, v = column * -sine + row * cosine;
            if (MathF.Abs(u) >= 1)
                continue;
            // Widest before the middle, pointed at the end.
            var edge = width * (1 - u * u) * (1 - .35f * u);
            if (MathF.Abs(v) >= edge)
                continue;
            var at = At((int)x + column, (int)y + row);
            var level = ground + tiltX * column + tiltY * row + curl * v * v;
            if (level <= height[at])
                continue;
            // The rib and its side veins.
            var vein = MathF.Abs(v) < .9f ? .35f : .12f * MathF.Max(0, MathF.Cos((u * length - MathF.Abs(v)) * 1.1f));
            height[at] = level + .0008f * vein;
            light[at] = shade + vein - .25f * (MathF.Abs(v) / edge);
        }
    }

    /// <summary>The middle of the texel that changes the ground least, for a smooth face in a model with this texture.</summary>
    public static Vector2 FindEven(GroundTexture texture)
    {
        var (best, least) = (0, int.MaxValue);
        for (var at = 0; at < Texels && least > 0; at++)
        {
            var change = Math.Abs(texture.Pixels[4 * at] - 128) + Math.Abs(texture.Pixels[4 * at + 1] - 128) + Math.Abs(texture.Pixels[4 * at + 2] - 128);
            if (change < least)
                (best, least) = (at, change);
        }
        return new Vector2(best % Size + .5f, best / Size + .5f) / Size;
    }

    private static GroundTexture Rock()
    {
        const float texel = 4f / Size;
        float[] broad = Noise(21, 3, 7, .52f), fine = Noise(22, 64, 3, .6f), bendX = Noise(23, 4, 5, .5f), bendY = Noise(24, 4, 5, .5f),
            open = Noise(27, 3, 3, .5f), stain = Noise(28, 5, 4, .55f);
        float[] height = new float[Texels], light = new float[Texels];
        Cells large = new(25, 5), middle = new(26, 13), small = new(29, 37);
        for (var y = 0; y < Size; y++)
        for (var x = 0; x < Size; x++)
        {
            var at = y * Size + x;
            float px = x / (float)Size + .07f * bendX[at], py = y / (float)Size + .07f * bendY[at];
            // Broken faces of three sizes. Each one leans its own way, so the edges between them catch the light.
            var face = large.Read(px, py);
            var chip = middle.Read(px + .02f * fine[at], py);
            var flake = small.Read(px, py + .01f * fine[at]);
            // Only some of the edges have opened into a crack.
            var crack = (1 - Smooth((face.Second - face.Near) * 14)) * Smooth(2.2f * open[at]);
            height[at] = .10f * broad[at] + .16f * face.Lean / 5 + .22f * chip.Lean / 13 + .16f * flake.Lean / 37 + .006f * fine[at] - .03f * crack;
            light[at] = .10f * (face.Value - .5f) + .14f * (chip.Value - .5f) + .12f * (flake.Value - .5f) + .22f * stain[at] + .24f * fine[at] -
                .35f * crack;
        }
        // Pale grains.
        var random = new Random(0x80C4);
        for (var spot = 0; spot < 6_000; spot++)
            light[random.Next(Texels)] += .4f;
        return Finish(height, light, texel, new(.55f, .55f, .54f), 1.6f, 1, cavity: 11, 1.8f) with { Larger = 8 };
    }

    private static GroundTexture Sand()
    {
        const float texel = 4f / Size;
        float[] bend = Noise(31, 4, 3, .4f), fine = Noise(32, 170, 2, .7f), lumps = Noise(33, 14, 4, .55f), turn = Noise(34, 4, 2, .5f),
            calm = Noise(35, 5, 2, .5f);
        float[] height = new float[Texels], light = new float[Texels];
        for (var y = 0; y < Size; y++)
        for (var x = 0; x < Size; x++)
        {
            var at = y * Size + x;
            float u = x / (float)Size, v = y / (float)Size;
            // Two sets of ripples of 16 to 20 cm. Where one gives way to the other they fork and end, as real ones do.
            // Whole numbers along both edges keep them closed.
            var share = Smooth(.5f + 2.2f * turn[at]);
            var wave = Ripple(24 * v + 4 * u + 1.5f * bend[at]) * (1 - share) + Ripple(19 * v - 7 * u - 1.3f * bend[at] + .15f * lumps[at]) * share;
            // The ripples are faint and fade out in places. Even ripples everywhere look like a weave from a distance.
            var strength = (.12f + .60f * Smooth(.5f + .9f * calm[at])) * (.8f + .35f * lumps[at]);
            height[at] = .0075f * strength * wave + .0045f * lumps[at] + .0011f * fine[at];
            light[at] = .16f * strength * (wave - .5f) + .32f * fine[at] + .12f * lumps[at];
        }
        var random = new Random(0x5A4D);
        for (var shell = 0; shell < 520; shell++)
        {
            float x = Next(random) * Size, y = Next(random) * Size, size = .7f + 1.1f * Next(random) * Next(random);
            Stamp(height, light, x, y, size, height[At((int)x, (int)y)] + .003f, .004f * size, Next(random) < .5f ? 1f : -.8f);
        }
        return Finish(height, light, texel, new(.40f, .42f, .46f), 1, .55f, cavity: 5, 5);

        // A gentle and a steep side.
        static float Ripple(float phase)
        {
            phase = Fraction(phase);
            return phase < .68f ? Smooth(phase / .68f) : 1 - Smooth((phase - .68f) / .32f);
        }
    }

    private static GroundTexture Snow()
    {
        const float texel = 4f / Size;
        float[] drift = Noise(41, 3, 3, .42f), crust = Noise(42, 24, 3, .5f), fine = Noise(43, 200, 1, .5f), bend = Noise(44, 4, 2, .5f);
        float[] height = new float[Texels], light = new float[Texels];
        for (var y = 0; y < Size; y++)
        for (var x = 0; x < Size; x++)
        {
            var at = y * Size + x;
            // Wind cuts low ridges into the crust.
            var ridge = MathF.Abs(2 * Fraction(7f * x / Size - 2f * y / Size + .8f * bend[at] + .25f * crust[at]) - 1);
            height[at] = .060f * drift[at] + .012f * Smooth(ridge) * (.6f + .6f * drift[at]) + .0055f * crust[at] + .0006f * fine[at];
            light[at] = .10f * drift[at] + .10f * crust[at] + .12f * fine[at];
        }
        var random = new Random(0x5307);
        for (var glint = 0; glint < 2_600; glint++)
            light[random.Next(Texels)] += 1.1f;
        // Shade in snow is blue.
        return Finish(height, light, texel, new(.22f, .19f, .14f), .7f, .5f, cavity: 13, 3) with { Larger = 4 };
    }

    private static GroundTexture Gravel()
    {
        const float texel = 2f / Size;
        float[] fine = Noise(51, 128, 2, .6f), ground = Noise(52, 9, 4, .5f), height = new float[Texels], light = new float[Texels];
        for (var index = 0; index < Texels; index++)
            (height[index], light[index]) = (.006f * ground[index] + .002f * fine[index], -.45f + .2f * ground[index] + .25f * fine[index]);
        var random = new Random(0x6243);
        // Many small stones first. Large ones lie between them, sunk to a third.
        for (var stone = 0; stone < 14_000; stone++)
        {
            var scale = stone < 9_000 ? .004f + .004f * Next(random) : stone < 13_400 ? .008f + .010f * Next(random) : .018f + .022f * Next(random);
            Stone(random, height, light, fine, scale / texel, texel);
        }
        return Finish(height, light, texel, new(.52f, .50f, .47f), 1.6f, .9f, cavity: 9, 6);
    }

    private static void Stone(Random random, float[] height, float[] light, float[] fine, float radius, float texel)
    {
        float x = Next(random) * Size, y = Next(random) * Size, flat = .6f + .4f * Next(random);
        var (sine, cosine) = MathF.SinCos(Next(random) * MathF.Tau);
        // Three flat cuts make a broken stone out of an ellipse.
        Span<(float X, float Y, float End)> cuts = stackalloc (float, float, float)[3];
        for (var cut = 0; cut < cuts.Length; cut++)
        {
            var (cutY, cutX) = MathF.SinCos(Next(random) * MathF.Tau);
            cuts[cut] = (cutX, cutY, .55f + .4f * Next(random));
        }
        var (tiltX, tiltY) = ((Next(random) - .5f) * .7f, (Next(random) - .5f) * .7f);
        var ground = .7f * height[At((int)x, (int)y)] - .1f * radius * texel;
        var shade = .9f * (Next(random) - .42f);
        var reach = (int)radius + 1;
        for (var row = -reach; row <= reach; row++)
        for (var column = -reach; column <= reach; column++)
        {
            float u = (column * cosine + row * sine) / radius, v = (column * -sine + row * cosine) / (radius * flat);
            var edge = u * u + v * v;
            foreach (var cut in cuts)
                edge = MathF.Max(edge, (u * cut.X + v * cut.Y) / cut.End);
            if (edge >= 1)
                continue;
            var at = At((int)x + column, (int)y + row);
            var dome = MathF.Sqrt(1 - edge * edge);
            var level = ground + radius * texel * (.75f * dome + tiltX * u * .5f + tiltY * v * .5f);
            if (level <= height[at])
                continue;
            height[at] = level + .0004f * fine[at];
            light[at] = shade + .22f * fine[at];
        }
    }

    // A round dot that shows where it is higher than what lies there.
    private static void Stamp(float[] height, float[] light, float x, float y, float radius, float top, float dome, float shade)
    {
        var reach = (int)MathF.Ceiling(radius);
        int cx = (int)MathF.Floor(x), cy = (int)MathF.Floor(y);
        for (var row = -reach; row <= reach; row++)
        for (var column = -reach; column <= reach; column++)
        {
            float dx = cx + column + .5f - x, dy = cy + row + .5f - y;
            var away = (dx * dx + dy * dy) / (radius * radius);
            if (away >= 1)
                continue;
            var level = top + dome * (1 - away);
            var at = At(cx + column, cy + row);
            if (level <= height[at])
                continue;
            (height[at], light[at]) = (level, shade - .18f * away);
        }
    }

    /// <param name="slopeEnd">Rise per metre of the full byte. Steeper places are cut.</param>
    /// <param name="cavity">Half width in texels of the surroundings that shade a hollow.</param>
    /// <param name="cavityShade">Loss of lightness for each 10 cm below the surroundings.</param>
    private static GroundTexture Finish(float[] height, float[] light, float texel, Vector3 tone, float slopeEnd, float structure, int cavity,
        float cavityShade)
    {
        // Hollows get less light from the sky than their surroundings.
        var around = Blur(height, cavity);
        for (var index = 0; index < Texels; index++)
            light[index] += Math.Clamp((height[index] - around[index]) * 10 * cavityShade, -.8f, .35f);
        // Broad light and dark areas show the repeat first.
        var broad = Blur(light, Size / 8);
        for (var index = 0; index < Texels; index++)
            light[index] -= .85f * broad[index];
        var (low, high) = Range(height);
        float[] slopeX = new float[Texels], slopeY = new float[Texels];
        for (var y = 0; y < Size; y++)
        for (var x = 0; x < Size; x++)
        {
            slopeX[y * Size + x] = Math.Clamp((height[At(x + 1, y)] - height[At(x - 1, y)]) / (2 * texel * slopeEnd), -1, 1);
            slopeY[y * Size + x] = Math.Clamp((height[At(x, y + 1)] - height[At(x, y - 1)]) / (2 * texel * slopeEnd), -1, 1);
            light[y * Size + x] = Math.Clamp(light[y * Size + x], -1, 1);
        }
        Center(slopeX);
        Center(slopeY);
        Center(light);
        var pixels = new byte[Texels * 4];
        for (var index = 0; index < Texels; index++)
        {
            pixels[index * 4] = Signed(slopeX[index]);
            pixels[index * 4 + 1] = Signed(slopeY[index]);
            pixels[index * 4 + 2] = Signed(light[index]);
            pixels[index * 4 + 3] = (byte)(255 * Math.Clamp((height[index] - low) / (high - low), 0, 1) + .5f);
        }
        return new(pixels, tone, slopeEnd, structure, (int)MathF.Round(PeriodMeters / (texel * Size)));

        static byte Signed(float value) => (byte)(128.5f + 127 * Math.Clamp(value, -1, 1));
    }

    private static void Center(float[] values)
    {
        double sum = 0;
        foreach (var value in values)
            sum += value;
        var mean = (float)(sum / Texels);
        for (var index = 0; index < Texels; index++)
            values[index] -= mean;
    }

    // Single stones and blades must not flatten the height of all others.
    private static (float Low, float High) Range(float[] values)
    {
        double sum = 0, squares = 0;
        foreach (var value in values)
            (sum, squares) = (sum + value, squares + (double)value * value);
        var mean = sum / Texels;
        var spread = Math.Sqrt(Math.Max(1e-12, squares / Texels - mean * mean));
        return ((float)(mean - 2 * spread), (float)(mean + 2 * spread));
    }

    // Three box filters in each direction come close to a round one.
    private static float[] Blur(float[] values, int width)
    {
        var source = (float[])values.Clone();
        var target = new float[Texels];
        for (var pass = 0; pass < 2; pass++)
        {
            Box(source, target, 1, Size, width);
            Box(target, source, Size, 1, width);
        }
        return source;
    }

    private static void Box(float[] source, float[] target, int step, int line, int width)
    {
        var part = 1f / (2 * width + 1);
        for (var row = 0; row < Size; row++)
        {
            var start = row * line;
            double sum = 0;
            for (var offset = -width; offset <= width; offset++)
                sum += source[start + (offset & Mask) * step];
            for (var index = 0; index < Size; index++)
            {
                target[start + index * step] = (float)sum * part;
                sum += source[start + ((index + width + 1) & Mask) * step] - source[start + ((index - width) & Mask) * step];
            }
        }
    }

    // Octaves of gradient noise around zero. The first one has this many cells along an edge.
    private static float[] Noise(uint seed, int cells, int octaves, float gain)
    {
        var values = new float[Texels];
        var strength = 1.5f;
        for (var octave = 0; octave < octaves; octave++, cells *= 2, strength *= gain)
        {
            var directions = new Vector2[cells * cells];
            for (var index = 0; index < directions.Length; index++)
            {
                var (sine, cosine) = MathF.SinCos(Hash(seed + (uint)octave * 101, (uint)index) * MathF.Tau);
                directions[index] = new(cosine, sine);
            }
            var scale = cells / (float)Size;
            for (var y = 0; y < Size; y++)
            {
                var v = (y + .5f) * scale;
                var row = (int)v;
                v -= row;
                var (upper, lower, blendY) = (row * cells, (row + 1) % cells * cells, Ease(v));
                for (var x = 0; x < Size; x++)
                {
                    var u = (x + .5f) * scale;
                    var column = (int)u;
                    u -= column;
                    var next = column + 1 == cells ? 0 : column + 1;
                    Vector2 a = directions[upper + column], b = directions[upper + next], c = directions[lower + column], d = directions[lower + next];
                    float blendX = Ease(u), top = a.X * u + a.Y * v, bottom = c.X * u + c.Y * (v - 1);
                    top += (b.X * (u - 1) + b.Y * v - top) * blendX;
                    bottom += (d.X * (u - 1) + d.Y * (v - 1) - bottom) * blendX;
                    values[y * Size + x] += strength * (top + (bottom - top) * blendY);
                }
            }
        }
        return values;
    }

    // One random point in each cell of a closed grid.
    private sealed class Cells
    {
        private readonly int _count;
        private readonly (float X, float Y, float Value)[] _points;

        internal Cells(uint seed, int count)
        {
            _count = count;
            _points = new (float, float, float)[count * count];
            for (var index = 0; index < _points.Length; index++)
                _points[index] = (Hash(seed, (uint)index * 3), Hash(seed, (uint)index * 3 + 1), Hash(seed, (uint)index * 3 + 2));
        }

        /// <summary>Distances to the nearest two points in cells, a value of the nearest one, and the height of a plane that leans through it.</summary>
        internal (float Near, float Second, float Value, float Lean) Read(float x, float y)
        {
            (x, y) = (x * _count, y * _count);
            int cellX = (int)MathF.Floor(x), cellY = (int)MathF.Floor(y);
            float near = 9, second = 9, value = 0, lean = 0;
            for (var row = cellY - 1; row <= cellY + 1; row++)
            for (var column = cellX - 1; column <= cellX + 1; column++)
            {
                ref readonly var point = ref _points[(row + _count) % _count * _count + (column + _count) % _count];
                float dx = column + point.X - x, dy = row + point.Y - y, distance = dx * dx + dy * dy;
                if (distance < near)
                    {
                    (near, second, value) = (distance, near, point.Value);
                    var (sine, cosine) = MathF.SinCos(point.Value * 40);
                    lean = dx * cosine + dy * sine;
                }
                else if (distance < second)
                    second = distance;
            }
            return (MathF.Sqrt(near), MathF.Sqrt(second), value, lean);
        }
    }

    private static int At(int x, int y) => (y & Mask) * Size + (x & Mask);

    private static float Next(Random random) => random.NextSingle();

    private static float Fraction(float value) => value - MathF.Floor(value);

    private static float Ease(float t) => t * t * t * (t * (t * 6 - 15) + 10);

    private static float Smooth(float t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * (3 - 2 * t);
    }

    private static float Hash(uint seed, uint index)
    {
        unchecked
        {
            var hash = (index ^ seed * 0x9E3779B1) * 0x2C1B3C6D;
            hash = (hash ^ (hash >> 15)) * 0x297A2D39;
            return ((hash ^ (hash >> 14)) >> 8) / 16777216f;
        }
    }
}
