using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using Groundwork.Rendering.UserInterface;
using WorldsYetUnseen.Client;

namespace WorldsYetUnseen.Interface.Tests;

/// <summary>Pictures of views without a graphics card. The tests of the game pages use them too.</summary>
internal static class Pictures
{
    /// <summary>How a person without one kind of cone sees the colors.</summary>
    internal enum Sight { Full, Protanopia, Deuteranopia, Tritanopia }

    private static readonly (int Width, int Height, float Player, bool HighContrast, Sight Sight)[] Pages =
    [
        (1920, 1080, 1, false, Sight.Full), (1920, 1080, 2, false, Sight.Full), (1920, 1080, 2, true, Sight.Full), (960, 540, 1, false, Sight.Full), (960, 540, 1, true, Sight.Full),
        (1920, 1080, 1, false, Sight.Protanopia), (1920, 1080, 1, false, Sight.Deuteranopia), (1920, 1080, 1, false, Sight.Tritanopia),
    ];

    // G. M. Machado, M. M. Oliveira and L. A. F. Fernandes, "A Physiologically-based Model for Simulation of Color Vision
    // Deficiency", 2009, severity 1.0. Rows of red, green and blue for linear light.
    private static readonly float[][] Sights =
    [
        [1, 0, 0, 0, 1, 0, 0, 0, 1],
        [0.152286f, 1.052583f, -0.204868f, 0.114503f, 0.786281f, 0.099216f, -0.003882f, -0.048116f, 1.051998f],
        [0.367322f, 0.860646f, -0.227968f, 0.280085f, 0.672501f, 0.047413f, -0.011820f, 0.042940f, 0.968881f],
        [1.255528f, -0.076749f, -0.178779f, -0.078411f, 0.930809f, 0.147602f, 0.004733f, 0.691367f, 0.303900f],
    ];
    private static readonly float[] Linear = [.. Enumerable.Range(0, 256).Select(static value => value / 255f is var part && part <= 0.04045f ? part / 12.92f : MathF.Pow((part + 0.055f) / 1.055f, 2.4f))];

    /// <summary>Writes one picture for each kind of window and sight.</summary>
    /// <param name="draw">Draws on top of the pixels.</param>
    internal static void Write(string directory, string name, Action<byte[], int, int, InterfacePage> draw)
    {
        foreach (var page in Pages.GroupBy(static page => (page.Width, page.Height, page.Player, page.HighContrast)))
        {
            var (width, height, player, contrast) = page.Key;
            var pixels = Scene(width, height);
            draw(pixels, width, height, InterfacePage.Fit(width, height, 1, player, contrast));
            foreach (var (_, _, _, _, sight) in page)
            {
                var file = Path.Combine(directory, string.Create(CultureInfo.InvariantCulture,
                    $"{name}-{width}x{height}-{player * 100:F0}{(contrast ? "-contrast" : "")}{(sight == Sight.Full ? "" : $"-{sight.ToString().ToLowerInvariant()}")}.png"));
                File.WriteAllBytes(file, EncodePng(See(pixels, sight), width, height));
                Console.WriteLine(file);
            }
        }
    }

    internal static void Write(string directory, InterfaceDrawing drawing, string name, Func<ITextMeasure, InterfacePage, IInterfaceView> show) =>
        Write(directory, name, (pixels, width, height, page) => InterfaceRasterizer.Draw(drawing.CreateList(show(drawing, page).Marks, page.Scale), pixels, width, height));

    internal static string ArtPath => Path.Combine(AppContext.BaseDirectory, "interface.gwui");

    internal static InterfaceArt ReadArt() => InterfaceArt.Read(File.ReadAllBytes(ArtPath));

    /// <summary>The same picture with other eyes.</summary>
    internal static byte[] See(byte[] pixels, Sight sight)
    {
        if (sight == Sight.Full)
            return pixels;
        var (seen, rows) = ((byte[])pixels.Clone(), Sights[(int)sight]);
        // An interface has few colors, and most neighbors are equal.
        var (before, after) = ((-1, 0, 0), ((byte)0, (byte)0, (byte)0));
        for (var at = 0; at < pixels.Length; at += 4)
        {
            var color = ((int)pixels[at], (int)pixels[at + 1], (int)pixels[at + 2]);
            if (color != before)
            {
                var (red, green, blue) = (Linear[color.Item1], Linear[color.Item2], Linear[color.Item3]);
                (before, after) = (color, (Encode(rows, 0, red, green, blue), Encode(rows, 3, red, green, blue), Encode(rows, 6, red, green, blue)));
            }
            (seen[at], seen[at + 1], seen[at + 2]) = after;
        }
        return seen;

        static byte Encode(float[] rows, int row, float red, float green, float blue)
        {
            var light = Math.Clamp(rows[row] * red + rows[row + 1] * green + rows[row + 2] * blue, 0, 1);
            return (byte)MathF.Round(255 * (light <= 0.0031308f ? light * 12.92f : 1.055f * MathF.Pow(light, 1 / 2.4f) - 0.055f));
        }
    }

    internal static byte[] Scene(int width, int height)
    {
        var pixels = new byte[width * height * 4];
        // Bright sky above dark ground stands for the hardest scenes.
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            var shade = (byte)(y < height / 2 ? 235 - 60 * y / height : 70 - 50 * y / height);
            pixels.AsSpan((y * width + x) * 4, 3).Fill(shade);
            pixels[(y * width + x) * 4 + 3] = 255;
        }
        return pixels;
    }

    private static byte[] EncodePng(byte[] pixels, int width, int height)
    {
        using var file = new MemoryStream();
        file.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A]);
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        (header[8], header[9]) = (8, 6);
        Chunk("IHDR"u8, header);
        using var data = new MemoryStream();
        using (var packed = new ZLibStream(data, CompressionLevel.Optimal, leaveOpen: true))
            for (var y = 0; y < height; y++)
            {
                packed.WriteByte(0);
                packed.Write(pixels, y * width * 4, width * 4);
            }
        Chunk("IDAT"u8, data.ToArray());
        Chunk("IEND"u8, []);
        return file.ToArray();

        void Chunk(ReadOnlySpan<byte> name, ReadOnlySpan<byte> content)
        {
            Span<byte> number = stackalloc byte[4];
            BinaryPrimitives.WriteInt32BigEndian(number, content.Length);
            file.Write(number);
            file.Write(name);
            file.Write(content);
            BinaryPrimitives.WriteUInt32BigEndian(number, ~Checksum(content, Checksum(name, uint.MaxValue)));
            file.Write(number);
        }

        static uint Checksum(ReadOnlySpan<byte> bytes, uint value)
        {
            foreach (var part in bytes)
            {
                value ^= part;
                for (var bit = 0; bit < 8; bit++)
                    value = (value & 1) != 0 ? value >> 1 ^ 0xEDB88320 : value >> 1;
            }
            return value;
        }
    }
}
