using System.Text;

namespace WorldsYetUnseen.Interface;

/// <param name="Text">Lines, separated by line feeds or " | ".</param>
/// <param name="BelowCompass">The compass is visible, so a small page starts below it.</param>
public readonly record struct SidebarState(string Text, bool BelowCompass = false);

/// <summary>The words of a screen that has no view of its own yet. The panel stands at the upper right and grows before it
/// loses a line.</summary>
public sealed class SidebarView(ITextMeasure measure) : InterfaceView<SidebarState>(measure)
{
    private const float NarrowWidth = 380, WidthStep = 120, Padding = Metrics.Step * 1.5f;
    private static readonly TextStyle Small = TextStyle.Body with { Size = Metrics.SmallestText };

    protected override void Draw(SidebarState state, in InterfacePage page, Sketch sketch)
    {
        var room = page.Content;
        // On a wide page the panel stands beside the compass.
        if (state.BelowCompass && CompassView.Area(page) is var compass && room.Right - NarrowWidth < compass.Right)
            room = room with { Top = compass.Bottom + Metrics.Step };
        var text = state.Text.Replace(" | ", "\n", StringComparison.Ordinal);
        var (style, width) = (TextStyle.Body, MathF.Min(NarrowWidth, room.Width));
        float height;
        while ((height = sketch.Measure(text, style, width - 2 * Padding).Height + 2 * Padding) > room.Height)
        {
            if (width < room.Width)
                width = MathF.Min(width + WidthStep, room.Width);
            else if (style == TextStyle.Body)
                (style, width) = (Small, MathF.Min(NarrowWidth, room.Width));
            else
                break;
        }
        var panel = new Box(room.Right - width, room.Top, room.Right, room.Top + MathF.Min(height, room.Height));
        sketch.Fill(panel, page.Palette.Panel, Metrics.Corner);
        var inside = panel.Inset(Padding);
        // Longer than the largest page only with a broken text. The mirror keeps all of it.
        sketch.Write(inside, text, style with { MaximumLines = Math.Max(1, (int)(inside.Height / sketch.Measure("X", style).Height + 0.01f)) }, page.Palette.Paper);
    }

    protected override void Describe(SidebarState state, StringBuilder text) => text.Append(state.Text);
}

/// <summary>Four arms around the free point that the player aims at. They need no panel, because each arm has a dark edge.</summary>
public sealed class ReticleView(ITextMeasure measure) : InterfaceView<bool>(measure)
{
    private const float Free = 4, Length = 6, Half = 1, Edge = 1;

    protected override void Draw(bool state, in InterfacePage page, Sketch sketch)
    {
        if (!state)
            return;
        var (x, y) = (page.Width / 2, page.Height / 2);
        var palette = page.Palette;
        ReadOnlySpan<Box> arms =
        [
            new(x - Half, y - Free - Length, x + Half, y - Free), new(x - Half, y + Free, x + Half, y + Free + Length),
            new(x - Free - Length, y - Half, x - Free, y + Half), new(x + Free, y - Half, x + Free + Length, y + Half),
        ];
        foreach (var arm in arms)
            sketch.Fill(arm.Inset(-Edge), palette.Ink);
        foreach (var arm in arms)
            sketch.Fill(arm, palette.Paper);
    }

    protected override void Describe(bool state, StringBuilder text) => text.Append(state ? "Aim" : "");
}
