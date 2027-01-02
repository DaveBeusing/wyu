using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using Groundwork.Rendering.UserInterface;
using WorldsYetUnseen.Client;
using static WorldsYetUnseen.Interface.Tests.Program;

namespace WorldsYetUnseen.Interface.Tests;

/// <summary>Draws every view into pictures without starting the game.</summary>
internal static class Previews
{
    private static readonly (int Width, int Height, float Player, bool HighContrast)[] Pages =
        [(1920, 1080, 1, false), (1920, 1080, 2, false), (960, 540, 1, false), (960, 540, 1, true)];
    private static readonly JsonSerializerOptions RecipeOptions = new() { WriteIndented = true, NewLine = "\n" };

    internal static int Write(string directory)
    {
        Directory.CreateDirectory(directory);
        var drawing = new InterfaceDrawing(ReadArt());
        foreach (var entry in ViewTests.All)
        foreach (var (width, height, player, contrast) in Pages)
        {
            var name = string.Create(CultureInfo.InvariantCulture, $"{entry.Name}-{width}x{height}-{player * 100:F0}{(contrast ? "-contrast" : "")}.png");
            File.WriteAllBytes(Path.Combine(directory, name), EncodePng(Render(drawing, entry, width, height, player, contrast), width, height));
            Console.WriteLine(Path.Combine(directory, name));
        }
        // All parts together, as the game shows them.
        var composer = new InterfaceComposer(ReadArt());
        foreach (var (name, content) in ComposerTests.Examples())
        foreach (var (width, height, player, contrast) in Pages.Where(page => !page.HighContrast))
        {
            var pixels = Scene(width, height);
            composer.Compose(content, InterfacePage.Fit(width, height, 1, player, contrast));
            if (composer.List is { } list)
                InterfaceRasterizer.Draw(list, pixels, width, height);
            File.WriteAllBytes(Path.Combine(directory, string.Create(CultureInfo.InvariantCulture, $"game-{name}-{width}x{height}-{player * 100:F0}.png")), EncodePng(pixels, width, height));
        }
        return 0;
    }

    /// <summary>The recipe of the atlas. Icons come from the code, so both never differ.</summary>
    internal static string Recipe()
    {
        const string revision = "https://github.com/google/fonts/tree/d50d12f162efc7bde4ce60f64b03949c56c9f317/ofl/";
        string[] characters = ["0020-007E", "00A0-00AC", "00AE-00FF", "0152-0153", "0160-0161", "0178", "017D-017E", "2013-2014", "2018-201A", "201C-201E", "2022", "20AC", "2212"];
        (string Name, string Path)[] arrows =
        [
            ("2190", "M20 12 H4 M10 6 L4 12 L10 18"), ("2191", "M12 20 V4 M6 10 L12 4 L18 10"),
            ("2192", "M4 12 H20 M14 6 L20 12 L14 18"), ("2193", "M12 4 V20 M6 14 L12 20 L18 14"),
        ];
        // The console shows a difference in height with it. DM Mono has no Greek letters.
        (string Name, string Path) delta = ("0394", "M12 3 L21 21 H3 Z");
        object Font(string name, string file, string folder, params (string Name, string Path)[] more) => new
        {
            name, file, source = revision + folder, license = "OFL-1.1", characters, symbols = arrows.Concat(more).Select(symbol => Shape(symbol.Name, symbol.Path)),
        };
        object Shape(string name, string path) => new
        {
            name, path, box = Icons.Field, stroke = Icons.Stroke, source = "https://github.com/DaveBeusing/wyu", license = "LicenseRef-WYU",
        };
        return JsonSerializer.Serialize(new
        {
            texelsPerEm = 48, distanceRange = 6, width = 1024,
            fonts = new[] { Font("text", "Barlow-Medium.ttf", "barlow"), Font("condensed", "BarlowCondensed-Medium.ttf", "barlowcondensed"), Font("fixed", "DMMono-Medium.ttf", "dmmono", delta) },
            icons = Icons.All.Select(icon => Shape(icon.ToString(), Icons.Path(icon))),
        }, RecipeOptions).Replace("\r\n", "\n", StringComparison.Ordinal) + "\n";
    }

    internal static void TheAtlasHasTheIconsOfTheCode()
    {
        // A checkout on Windows may turn line ends.
        var recipe = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "recipe.json")).Replace("\r\n", "\n", StringComparison.Ordinal);
        Check(recipe == Recipe(), "Write the recipe again and cook the atlas: scripts/InterfaceArt/README.md");
        using var manifest = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "manifest.json")));
        var expected = manifest.RootElement.GetProperty("recipeSha256").GetString();
        Check(expected == Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(recipe))), "The atlas belongs to another recipe");
        var art = File.ReadAllBytes(ArtPath);
        Check(manifest.RootElement.GetProperty("outputSha256").GetString() == Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(art)), "The atlas is damaged");
    }

    internal static void PicturesAreFixedAndUseEveryGlyph()
    {
        foreach (var entry in ViewTests.All)
        {
            var first = Render(new(ReadArt()), entry, 960, 540, 1, false);
            var drawing = new InterfaceDrawing(ReadArt());
            Render(drawing, entry, 1920, 1080, 2, true);
            Check(first.AsSpan().SequenceEqual(Render(drawing, entry, 960, 540, 1, false)), $"{entry.Name} depends on an earlier picture");

            var page = InterfacePage.Fit(1920, 1080);
            var text = new InterfaceText();
            var art = ReadArt();
            foreach (ref readonly var mark in entry.Show(drawing, page).Marks)
            {
                Check(art.TryGetFont(mark.Style.Font.ToString().ToLowerInvariant(), out var font), "The font is missing");
                text.Set(mark.Text, new(font!, 22));
                Check(text.MissingCharacters == 0, $"{entry.Name} needs the character {text.FirstMissingCharacter}");
            }
        }
    }

    internal static void TextKeepsItsLinesAtEveryScale()
    {
        var drawing = new InterfaceDrawing(ReadArt());
        foreach (var scale in new[] { 1f, 1.25f, 4 / 3f, 1.5f, 2f, 4f })
        {
            var sketch = new Sketch(drawing);
            var size = sketch.Measure("Sauerstoff-Flasche 87 %", TextStyle.Body);
            sketch.Write(Box.At(0, 0, size.Width, 100), "Sauerstoff-Flasche 87 %", TextStyle.Body, Palette.Standard.Paper);
            var bottom = 0f;
            foreach (ref readonly var quad in drawing.Draw(sketch.Marks, scale))
                bottom = Math.Max(bottom, quad.Bounds.Bottom);
            Check(bottom <= size.Height * scale * 1.1f, $"The text broke at scale {scale}");
        }
    }

    private static string ArtPath => Path.Combine(AppContext.BaseDirectory, "interface.gwui");

    internal static InterfaceArt ReadArt() => InterfaceArt.Read(File.ReadAllBytes(ArtPath));

    private static byte[] Render(InterfaceDrawing drawing, ViewCatalogue.Entry entry, int width, int height, float player, bool contrast)
    {
        var page = InterfacePage.Fit(width, height, 1, player, contrast);
        var pixels = Scene(width, height);
        InterfaceRasterizer.Draw(drawing.CreateList(entry.Show(drawing, page).Marks, page.Scale), pixels, width, height);
        return pixels;
    }

    private static byte[] Scene(int width, int height)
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
