using System.Globalization;
using System.Text;

namespace WorldsYetUnseen.Interface;

/// <summary>A strip at the top center with the directions and the places that the player looks for.</summary>
public sealed class CompassView(ITextMeasure measure) : InterfaceView<CompassState>(measure)
{
    private const double Span = 120, LetterStep = 45, TickStep = 15;
    /// <summary>A target straight behind keeps its edge until it is this far past the middle.</summary>
    private const double BehindHold = 8;
    private const float WideWidth = 720, CompactWidth = 560, LettersHeight = 34, RowHeight = 30, Gap = 4, FadeWidth = 48, TickHeight = 6;
    private static readonly string[] Letters = ["N", "NE", "E", "SE", "S", "SW", "W", "NW"];
    private static readonly TextStyle LetterStyle = TextStyle.Label with { Alignment = TextAlignment.Center };

    private struct Placed
    {
        internal Icon Icon;
        internal Tone Tone;
        internal string Text;
        internal float Left, Right, TextWidth;
        internal bool TextFirst;
        internal int Row;
    }

    private struct Label
    {
        internal CompassMarker? Marker;
        internal int Side;
        internal string Text;
    }

    private readonly Placed[] _placed = new Placed[4];
    private readonly Label[] _labels = new Label[4];
    private int _count;

    /// <summary>The room of the strip with two rows of markers, which is enough for four targets in nearly every direction.</summary>
    public static Box Area(in InterfacePage page)
    {
        var width = page.IsCompact ? CompactWidth : WideWidth;
        return Box.At((page.Width - width) / 2, page.Margin, width, LettersHeight + 2 * RowHeight);
    }

    protected override void Draw(CompassState state, in InterfacePage page, Sketch sketch)
    {
        if (!state.IsVisible)
            return;
        var palette = page.Palette;
        var width = page.IsCompact ? CompactWidth : WideWidth;
        var strip = Box.At((page.Width - width) / 2, page.Margin, width, LettersHeight);
        _count = 0;
        // The chosen target comes first and keeps the upper row.
        Place(0, state.Waypoint, Icon.Waypoint, palette.Signal, palette.Muted, strip, sketch);
        Place(1, state.Bundle, Icon.Bundle, palette.Paper, palette.Muted, strip, sketch);
        Place(2, state.Home, Icon.Home, palette.Paper, palette.Muted, strip, sketch);
        Place(3, state.Mark, Icon.Hint, palette.Paper, palette.Muted, strip, sketch);

        var rows = 0;
        foreach (ref readonly var placed in _placed.AsSpan(0, _count))
            rows = Math.Max(rows, placed.Row + 1);
        var panel = strip with { Bottom = strip.Bottom + rows * RowHeight };
        sketch.Fill(panel, palette.Panel, Metrics.Corner);
        if (state.Heading is { } heading)
            DrawDirections(heading, state.Letters, strip, palette, sketch);
        // The view itself. Signal stays with the chosen target.
        sketch.Fill(Box.At((strip.Left + strip.Right) / 2 - Metrics.Line / 2, strip.Bottom - TickHeight * 2, Metrics.Line, TickHeight * 2), palette.Paper);

        foreach (ref readonly var placed in _placed.AsSpan(0, _count))
        {
            var top = strip.Bottom + placed.Row * RowHeight + Gap / 2;
            var icon = placed.TextFirst ? placed.Right - Metrics.Icon : placed.Left;
            var text = placed.TextFirst ? placed.Left : placed.Left + Metrics.Icon + Gap;
            sketch.Draw(placed.Icon, icon, top, placed.Tone);
            sketch.Write(Box.At(text, top, placed.TextWidth, RowHeight), placed.Text, TextStyle.Number, placed.Tone);
        }
    }

    private static void DrawDirections(double heading, float opacity, Box strip, Palette palette, Sketch sketch)
    {
        if (opacity <= 0)
            return;
        for (var tick = Math.Ceiling((heading - Span / 2) / TickStep) * TickStep; tick <= heading + Span / 2; tick += TickStep)
        {
            var x = Position(tick - heading, strip);
            // Letters and lines appear softly at both ends.
            var visible = opacity * Math.Clamp(Math.Min(x - strip.Left, strip.Right - x) / FadeWidth, 0, 1);
            if (visible <= 0)
                continue;
            var index = (int)Math.Round(tick / LetterStep);
            if (index * LetterStep != tick)
            {
                sketch.Fill(Box.At(x - Metrics.Line / 2, strip.Bottom - TickHeight, Metrics.Line, TickHeight), palette.Muted.WithOpacity(visible));
                continue;
            }
            var letters = Letters[(index % Letters.Length + Letters.Length) % Letters.Length];
            var half = sketch.Measure(letters, LetterStyle).Width / 2 + 1;
            if (x - half >= strip.Left && x + half <= strip.Right)
                sketch.Write(new(x - half, strip.Top + Gap / 2, x + half, strip.Bottom), letters, LetterStyle, palette.Paper.WithOpacity(visible));
        }
    }

    private void Place(int slot, in CompassMarker? found, Icon icon, Tone tone, Tone muted, Box strip, Sketch sketch)
    {
        if (found is not { } marker)
        {
            _labels[slot] = default;
            return;
        }
        // A target outside of the strip waits at the nearer edge.
        var side = marker.Degrees is { } degrees && Math.Abs(degrees) > Span / 2 ? Math.Sign(degrees) : 0;
        if (side != 0 && _labels[slot].Side == -side && Math.Abs(marker.Degrees!.Value) > 180 - BehindHold)
            side = -side;
        var text = TextOf(slot, marker, side);
        var width = MathF.Ceiling(sketch.Measure(text, TextStyle.Number).Width) + 1;
        var room = Metrics.Icon + Gap + width;
        float least = strip.Left + Gap, most = strip.Right - Gap;
        // The icon stands at the bearing and the text beside it, on the side with more room.
        // Out of range no bearing is known, so the marker stays away from the middle, which means straight ahead.
        var x = marker.Meters is null ? least + Metrics.Icon / 2 : side != 0 ? side < 0 ? least + Metrics.Icon / 2 : most - Metrics.Icon / 2
            : Math.Clamp(Position(marker.Degrees ?? 0, strip), least + Metrics.Icon / 2, most - Metrics.Icon / 2);
        var textFirst = x - Metrics.Icon / 2 + room > most;
        var left = textFirst ? x + Metrics.Icon / 2 - room : x - Metrics.Icon / 2;
        var placed = new Placed
        {
            Icon = icon, Tone = marker.Meters is null ? muted : tone, Text = text, TextWidth = width, TextFirst = textFirst, Left = left, Right = left + room,
        };
        while (Overlaps(placed))
            placed.Row++;
        _placed[_count++] = placed;
    }

    private bool Overlaps(in Placed placed)
    {
        foreach (ref readonly var other in _placed.AsSpan(0, _count))
            if (other.Row == placed.Row && placed.Left < other.Right + Metrics.Step && other.Left < placed.Right + Metrics.Step)
                return true;
        return false;
    }

    // While the player turns, the words stay the same. Only another rounded distance builds a new text.
    private string TextOf(int index, in CompassMarker marker, int side)
    {
        ref var label = ref _labels[index];
        if (label.Text is not null && label.Side == side && label.Marker is { } before && before.Meters is null == marker.Meters is null &&
            Rounded(before.Meters) == Rounded(marker.Meters) && before.Climb == marker.Climb && before.Degrees is null == marker.Degrees is null)
            return label.Text;
        label = new() { Marker = marker, Side = side, Text = Format(marker, side) };
        return label.Text;
    }

    private static string Format(in CompassMarker marker, int side)
    {
        if (marker.Meters is not { } meters)
            return "OUT OF RANGE";
        var distance = Distance(meters);
        var climb = marker.Climb switch { > 0 => " ↑", < 0 => " ↓", _ => "" };
        return side switch { < 0 => $"← {distance}{climb}", > 0 => $"{distance}{climb} →", _ => distance + climb };
    }

    // Metres below one kilometre, then steps of 100 m, as they are written.
    private static double? Rounded(double? meters) => meters is not { } value ? null : Math.Round(value) < 1000 ? Math.Round(value) : Math.Round(value / 100) * 100;

    private static string Distance(double meters) => Rounded(meters)!.Value is var rounded && rounded < 1000
        ? string.Create(CultureInfo.InvariantCulture, $"{rounded:0} m") : string.Create(CultureInfo.InvariantCulture, $"{rounded / 1000:0.0} km");

    private static float Position(double degrees, Box strip) => (float)((strip.Left + strip.Right) / 2 + degrees / Span * strip.Width);

    protected override void Describe(CompassState state, StringBuilder text)
    {
        if (state.Heading is { } heading && state.Letters > 0 && state.IsVisible)
            text.Append("Heading ").Append(Letters[(int)Math.Round(heading / LetterStep) % Letters.Length]).Append('\n');
        Line(state.Waypoint);
        Line(state.Bundle);
        Line(state.Home);
        Line(state.Mark);

        void Line(in CompassMarker? found)
        {
            if (found is not { } marker)
                return;
            text.Append(marker.Name);
            if (marker.Meters is not { } meters)
            {
                text.Append(" out of range\n");
                return;
            }
            text.Append(' ').Append(Distance(meters));
            if (marker.Degrees is { } degrees)
                text.Append(CultureInfo.InvariantCulture, $", bearing {degrees:+0;-0;0}°");
            text.Append(marker.Climb switch { > 0 => ", above", < 0 => ", below", _ => "" }).Append('\n');
        }
    }
}
