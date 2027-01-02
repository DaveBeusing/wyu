using System.Numerics;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay.Tests;

internal static class GroundTextureTests
{
    private const double Radius = ReferencePlanet.RadiusMeters;
    private const int Size = GroundTextures.Size;

    internal static void TexturesRepeatWithoutASeamOrABroadPattern()
    {
        var textures = GroundTextures.Create();
        var again = GroundTextures.Create();
        for (var kind = 0; kind < GroundTextures.Kinds; kind++)
        {
            var name = (GroundKind)kind;
            var pixels = textures[kind].Pixels;
            Require(pixels.Length == Size * Size * 4 && pixels.AsSpan().SequenceEqual(again[kind].Pixels), $"{name} changed from run to run.");
            Require(textures[kind].Repeats % textures[kind].Larger == 0, $"The larger copy of {name} does not fit into the period.");
            for (var channel = 0; channel < 3; channel++)
            {
                double sum = 0, squares = 0;
                for (var at = channel; at < pixels.Length; at += 4)
                    (sum, squares) = (sum + pixels[at], squares + (pixels[at] - 128) * (pixels[at] - 128));
                // A mean other than zero would change the color of distant ground.
                Require(Math.Abs(sum / (Size * Size) - 128) < 1, $"{name} has a mean of {sum / (Size * Size):F2} in channel {channel}.");
                Require(Math.Sqrt(squares / (Size * Size)) > 8, $"{name} is flat in channel {channel}.");
                var (inside, border) = Steps(pixels, channel);
                Require(border < 1.25 * inside, $"{name} shows a seam in channel {channel}: {border:F2} against {inside:F2}.");
            }
            var broad = BroadContrast(pixels);
            Require(broad < .06, $"{name} keeps broad light and dark areas: {broad:F3}.");
            HeightsShowStonesAndCracks(name, pixels);
        }
        // Even ripples showed as stripes on the sea floor: the slope matched itself to 18 % some ripples further.
        var sand = StrongestRepeat(textures[(int)GroundKind.Sand].Pixels);
        Require(sand < .10, $"The ripples in the sand repeat like stripes: {sand:F3}.");
        Rejects(() => GroundTextures.Create((GroundKind)GroundTextures.Kinds));
    }

    // The height decides which of two kinds shows at a place.
    private static void HeightsShowStonesAndCracks(GroundKind name, byte[] pixels)
    {
        var heights = new int[256];
        for (var at = 3; at < pixels.Length; at += 4)
            heights[pixels[at]]++;
        Require(heights[0] + heights[255] == 0, $"{name} cuts {heights[0]} low and {heights[255]} high places.");
        int middle = 0, below = heights[0];
        while (below < Size * Size / 2)
            below += heights[++middle];
        Require(middle is >= 126 and <= 129, $"{name} would cover more or less ground than its share: middle {middle}.");
        var (inside, border) = Steps(pixels, 3);
        Require(border < 1.25 * inside, $"{name} shows a seam in the height: {border:F2} against {inside:F2}.");
        // Hills of half a metre would hide every crack and stone.
        var hills = BroadContrast(pixels, 3);
        Require(hills < .32, $"{name} keeps hills in the height: {hills:F3}.");
        if (name != GroundKind.Rock)
            return;
        // Cracks are the darkest places of rock.
        var dark = Enumerable.Range(0, Size * Size).OrderBy(index => pixels[index * 4 + 2]).Take(Size * Size / 50).Average(index => pixels[index * 4 + 3] / 255d);
        Require(dark < .15, $"Cracks in rock are not low: {dark:F2}.");
    }

    internal static void EveryGroundShowsItsKind()
    {
        var plain = new ReferenceClimate(42, Radius);
        // The top byte holds the stronger kind alone.
        var climate = plain.WithGroundKinds((first, second, share) => (byte)(share < .5f ? first : second));
        PlanetVector equator = new(0, Radius + 20, 0), pole = new(Radius + 30, 0, 0);
        Require(Kind(pole) == GroundKind.Snow, "The pole has no snow.");
        Require(Kind(pole, .3) == GroundKind.Rock && Kind(equator, .3) == GroundKind.Rock, "A wall is not rock.");
        Require(Kind(new(0, Radius + .2, 0)) == GroundKind.Sand && Kind(new(0, Radius - 15, 0)) == GroundKind.Sand, "A warm shore is not sand.");

        var found = new HashSet<GroundKind>();
        var wrong = 0;
        for (var index = 0; index < 20_000; index++)
        {
            double z = 1 - (2 * index + 1) / 20_000d, angle = index * 2.399963, side = Math.Sqrt(1 - z * z);
            var height = index % 5 == 0 ? .5 : 6 + index % 40;
            PlanetVector place = new((Radius + height) * z, (Radius + height) * side * Math.Cos(angle), (Radius + height) * side * Math.Sin(angle));
            found.Add(Kind(place));
            // Kinds leave the color and the climate alone.
            Require((climate.Surface(place, 1) & 0xffffff) == (plain.Surface(place, 1) & 0xffffff) && climate.Color(place, 1) == plain.Color(place, 1) &&
                climate.WideColor(place, 1) == plain.WideColor(place, 1), "The kinds changed the color of the ground.");
            var sample = climate.Evaluate(place);
            if (height > 5 && sample is { Dominant: ClimateZone.Desert, Snow: 0 } && sample.Weights[(int)ClimateZone.Desert] > 200 && Kind(place) != GroundKind.Sand)
                wrong++;
            if (height > 5 && sample is { Dominant: ClimateZone.Meadow, Snow: 0 } && sample.Weights[(int)ClimateZone.Meadow] > 200 && Kind(place) == GroundKind.Sand)
                wrong++;
        }
        Require(wrong == 0, $"{wrong} places in a desert or a meadow have the wrong ground.");
        Require(found.Count == GroundTextures.Kinds - 1 && !found.Contains(GroundKind.Rock), $"Level ground shows {string.Join(", ", found)}.");

        // Far Horizon has no climate, and its color must stay as it is.
        var planet = new ReferencePlanet(new Guid("87ac32eb-b206-4aa9-8a58-c066e950e678"), 42);
        var (flat, biomes) = (new ReferenceBiomes(planet), new ReferenceBiomes(planet, (first, second, share) => (byte)(share < .5f ? first : second)));
        for (var index = 0; index < 20_000; index++)
        {
            double z = 1 - (2 * index + 1) / 20_000d, angle = index * 2.399963, side = Math.Sqrt(1 - z * z);
            PlanetVector place = new(Radius * z, Radius * side * Math.Cos(angle), Radius * side * Math.Sin(angle));
            Vector3 up = new((float)z, (float)(side * Math.Cos(angle)), (float)(side * Math.Sin(angle))), wall = Vector3.Cross(up, Vector3.UnitX);
            var color = biomes.Surface(place, up, 1);
            Require((color & 0xffffff) == (flat.Color(place, 1) & 0xffffff) && flat.Surface(place, up, 1) >> 24 == 255, "The kinds changed Far Horizon.");
            Require(biomes.Evaluate(place) is not { Meadow: > 200 } || color >> 24 == (int)GroundKind.Grass, "A meadow shows no grass.");
            Require(biomes.Surface(place, wall, 1) >> 24 == (int)GroundKind.Rock, "A wall of Far Horizon shows no rock.");
        }

        // Neighbours share their kinds, so a triangle never blends across unrelated ones.
        var strength = plain.WithGroundKinds((first, second, share) => (byte)(200 * (first == (int)GroundKind.Sand ? 1 - share : second == (int)GroundKind.Sand ? share : 0)));
        uint last = strength.Surface(new(0, Radius - 3, 0), 1) >> 24;
        for (var height = -3d; height < 4; height += .05)
        {
            var next = strength.Surface(new(0, Radius + height, 0), 1) >> 24;
            Require(Math.Abs((double)next - last) <= 45, $"The sand jumped from {last} to {next} at {height:F2} m.");
            last = next;
        }

        GroundKind Kind(PlanetVector place, double level = 1) => (GroundKind)(climate.Surface(place, 1, level) >> 24);
    }

    // Mean difference between neighbours, inside the texture and across its edges.
    private static (double Inside, double Border) Steps(byte[] pixels, int channel)
    {
        double inside = 0, border = 0;
        for (var y = 0; y < Size; y++)
        for (var x = 0; x < Size; x++)
        {
            var value = pixels[(y * Size + x) * 4 + channel];
            var right = Math.Abs(value - pixels[(y * Size + (x + 1) % Size) * 4 + channel]);
            var down = Math.Abs(value - pixels[((y + 1) % Size * Size + x) * 4 + channel]);
            if (x == Size - 1) border += right; else inside += right;
            if (y == Size - 1) border += down; else inside += down;
        }
        return (inside / (2 * Size * (Size - 1)), border / (2 * Size));
    }

    // Spread of the mean of squares an eighth of the texture wide. The eye finds a repeat there first.
    private static double BroadContrast(byte[] pixels, int channel = 2)
    {
        const int block = Size / 8;
        var means = new double[64];
        for (var y = 0; y < Size; y++)
        for (var x = 0; x < Size; x++)
            means[y / block * 8 + x / block] += (pixels[(y * Size + x) * 4 + channel] - 128) / 127d / (block * block);
        return Math.Sqrt(means.Average(value => value * value));
    }

    /// <summary>Largest match of the slope along y with itself 8 pixels to half a texture further.</summary>
    private static double StrongestRepeat(byte[] pixels)
    {
        double strongest = 0, all = 0;
        for (var shift = 0; shift <= Size / 2; shift += shift == 0 ? 8 : 1)
        {
            long sum = 0;
            for (var y = 0; y < Size; y++)
            for (var x = 0; x < Size; x += 4)
                sum += (pixels[(y * Size + x) * 4 + 1] - 128) * (pixels[((y + shift) % Size * Size + x) * 4 + 1] - 128);
            if (shift == 0)
                all = sum;
            else
                strongest = Math.Max(strongest, sum / all);
        }
        return strongest;
    }

    private static void Rejects(Action action)
    {
        try { action(); }
        catch (ArgumentException) { return; }
        throw new InvalidOperationException("An invalid kind was accepted.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
