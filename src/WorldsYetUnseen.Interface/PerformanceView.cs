using System.Globalization;
using System.Text;

namespace WorldsYetUnseen.Interface;

/// <summary>Time that the interface itself takes for one update.</summary>
public readonly record struct InterfaceCost(TimeSpan Average, TimeSpan Worst)
{
    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"Interface {Average.TotalMilliseconds:F2} ms, worst {Worst.TotalMilliseconds:F2} ms");
}

/// <summary>Collects the time of every update and gives a new value once per second, so the numbers can be read.</summary>
public sealed class InterfaceCostMeter(TimeProvider clock)
{
    private static readonly TimeSpan Period = TimeSpan.FromSeconds(1);
    private long _start = clock.GetTimestamp();
    private TimeSpan _sum, _worst;
    private int _count;

    /// <summary>The last complete second, or null before it.</summary>
    public InterfaceCost? Last { get; private set; }

    /// <returns>True when <see cref="Last"/> is new.</returns>
    public bool Add(TimeSpan time)
    {
        _sum += time;
        _count++;
        if (time > _worst)
            _worst = time;
        var now = clock.GetTimestamp();
        if (clock.GetElapsedTime(_start, now) < Period)
            return false;
        Last = new(_sum / _count, _worst);
        (_start, _sum, _worst, _count) = (now, default, default, 0);
        return true;
    }
}

/// <param name="Text">Facts of the game, separated by line feeds or " | ".</param>
/// <param name="Interface">Cost of the interface, or null while nobody measured it.</param>
public sealed record PerformanceState(string Text, InterfaceCost? Interface = null)
{
    /// <summary>Everything in the form that the present panel and the scripts read.</summary>
    public string FullText => Interface is { } cost ? $"{Text}\n{cost}" : Text;
}

/// <summary>Diagnostics at the upper left. The panel is as narrow as possible and grows before it loses a line.</summary>
public sealed class PerformanceView(ITextMeasure measure) : InterfaceView<PerformanceState>(measure)
{
    private const float NarrowWidth = 420, WidthStep = 120, Padding = Metrics.Step * 1.5f;
    private static readonly TextStyle Large = TextStyle.Number with { Size = 20 }, Small = TextStyle.Number with { Size = Metrics.SmallestText };
    private string[] _lines = [];

    protected override void Draw(PerformanceState state, in InterfacePage page, Sketch sketch)
    {
        var room = page.Content;
        _lines = Lines(state);
        var (style, width) = (Large, MathF.Min(NarrowWidth, room.Width));
        float height;
        while ((height = Measure(sketch, style, width)) > room.Height)
        {
            if (width < room.Width)
                width = MathF.Min(width + WidthStep, room.Width);
            else if (style == Large)
                (style, width) = (Small, MathF.Min(NarrowWidth, room.Width));
            else
                break;
        }

        var panel = Box.At(room.Left, room.Top, width, MathF.Min(height, room.Height));
        sketch.Fill(panel, page.Palette.Panel, Metrics.Corner);
        using var clip = sketch.Clip(panel);
        var y = panel.Top + Padding;
        for (var index = 0; index < _lines.Length; index++)
        {
            var place = new Box(panel.Left + Padding, y, panel.Right - Padding, panel.Bottom - Padding);
            var line = sketch.Measure(_lines[index], style, place.Width).Height;
            if (y + line > place.Bottom + 0.01f)
                break; // Longer than any text of the game. The mirror keeps all of it.
            sketch.Write(place, _lines[index], style, page.Palette.Paper);
            y += line;
        }
    }

    private float Measure(Sketch sketch, in TextStyle style, float width)
    {
        var height = 2 * Padding;
        foreach (var line in _lines)
            height += sketch.Measure(line, style, width - 2 * Padding).Height;
        return height;
    }

    private static string[] Lines(PerformanceState state) =>
        state.FullText.Split(["\r\n", "\n", " | "], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    protected override void Describe(PerformanceState state, StringBuilder text)
    {
        foreach (var line in Lines(state))
            text.Append(line).Append('\n');
    }
}
