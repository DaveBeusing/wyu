using static WorldsYetUnseen.Interface.Tests.Program;

namespace WorldsYetUnseen.Interface.Tests;

internal static class PaletteTests
{
    internal static void EveryTextIsReadableOverWhiteAndBlack()
    {
        foreach (var (palette, limit) in Enumerable.Range(Palette.MinimumOpacity, 15).Select(opacity => (Palette.WithOpacity(opacity), 4.5)).Append((Palette.HighContrast, 7.0)))
        {
            foreach (var (name, text) in new[]
            {
                ("Paper", palette.Paper), ("Muted", palette.Muted), ("Signal", palette.Signal), ("Danger", palette.Danger),
                ("Cold", palette.Cold), ("Heat", palette.Heat), ("Good", palette.Good),
            })
            foreach (var panel in new[] { palette.Panel, palette.Menu })
            foreach (var scene in new[] { Tone.FromHex(0), Tone.FromHex(0xFFFFFF) })
            {
                var contrast = Contrast(text, panel.Over(scene));
                Check(contrast >= limit, $"{name} on {panel} over {scene} has {contrast:F2}:1, not {limit}:1");
            }
            Check(Contrast(palette.Ink, palette.Signal) >= limit, "Text on a selected row");
        }
    }

    // WCAG 2.2, relative luminance and contrast ratio.
    private static double Contrast(Tone first, Tone second)
    {
        double a = Luminance(first), b = Luminance(second);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);

        static double Luminance(Tone tone) => 0.2126 * Linear(tone.Red) + 0.7152 * Linear(tone.Green) + 0.0722 * Linear(tone.Blue);

        static double Linear(byte channel) =>
            channel / 255.0 is var value && value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
    }
}
