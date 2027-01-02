using System.Text.Json;
using Groundwork.Rendering.UserInterface;
using WorldsYetUnseen.Client;
using static WorldsYetUnseen.Interface.Tests.Program;

namespace WorldsYetUnseen.Interface.Tests;

/// <summary>Draws every view into pictures without starting the game.</summary>
internal static class Previews
{
    private static readonly JsonSerializerOptions RecipeOptions = new() { WriteIndented = true, NewLine = "\n" };

    internal static int Write(string directory)
    {
        Directory.CreateDirectory(directory);
        var drawing = new InterfaceDrawing(Pictures.ReadArt());
        foreach (var entry in ViewTests.All)
            Pictures.Write(directory, drawing, entry.Name, entry.Show);
        // All parts together, as the game shows them.
        var composer = new InterfaceComposer(Pictures.ReadArt());
        foreach (var (name, content) in ComposerTests.Examples())
            Pictures.Write(directory, $"game-{name}", (pixels, width, height, page) =>
            {
                composer.Compose(content, page);
                if (composer.List is { } list)
                    InterfaceRasterizer.Draw(list, pixels, width, height);
            });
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
        var art = File.ReadAllBytes(Pictures.ArtPath);
        Check(manifest.RootElement.GetProperty("outputSha256").GetString() == Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(art)), "The atlas is damaged");
    }

    internal static void PicturesAreFixedAndUseEveryGlyph()
    {
        foreach (var entry in ViewTests.All)
        {
            var first = Render(new(Pictures.ReadArt()), entry, 960, 540, 1, false);
            var drawing = new InterfaceDrawing(Pictures.ReadArt());
            Render(drawing, entry, 1920, 1080, 2, true);
            Check(first.AsSpan().SequenceEqual(Render(drawing, entry, 960, 540, 1, false)), $"{entry.Name} depends on an earlier picture");

            var page = InterfacePage.Fit(1920, 1080);
            var text = new InterfaceText();
            var art = Pictures.ReadArt();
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
        var drawing = new InterfaceDrawing(Pictures.ReadArt());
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

    /// <summary>Gray is gray for everybody, and nobody loses the brightness that carries the text.</summary>
    internal static void SimulatedSightKeepsGrayAndReadableText()
    {
        var palette = Palette.Standard;
        foreach (var sight in Enum.GetValues<Pictures.Sight>())
        {
            for (var shade = 0; shade < 256; shade++)
                Check(Pictures.See([(byte)shade, (byte)shade, (byte)shade, 255], sight).Take(3).All(value => Math.Abs(value - shade) <= 1), $"{sight} colors the gray {shade}");
            var ink = Light(palette.Ink);
            foreach (var tone in new[] { palette.Paper, palette.Muted, palette.Signal, palette.Danger, palette.Cold, palette.Heat, palette.Good })
                Check((Light(tone) + 0.05) / (ink + 0.05) >= 4.5, $"{tone} is too dark for {sight}");

            double Light(Tone tone)
            {
                var seen = Pictures.See([tone.Red, tone.Green, tone.Blue, 255], sight);
                return 0.2126 * Part(seen[0]) + 0.7152 * Part(seen[1]) + 0.0722 * Part(seen[2]);
                static double Part(byte value) => value / 255d is var part && part <= 0.04045 ? part / 12.92 : Math.Pow((part + 0.055) / 1.055, 2.4);
            }
        }
    }

    private static byte[] Render(InterfaceDrawing drawing, ViewCatalogue.Entry entry, int width, int height, float player, bool contrast)
    {
        var page = InterfacePage.Fit(width, height, 1, player, contrast);
        var pixels = Pictures.Scene(width, height);
        InterfaceRasterizer.Draw(drawing.CreateList(entry.Show(drawing, page).Marks, page.Scale), pixels, width, height);
        return pixels;
    }
}
