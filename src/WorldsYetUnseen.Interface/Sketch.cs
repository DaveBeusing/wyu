using System.Runtime.InteropServices;

namespace WorldsYetUnseen.Interface;

public enum MarkKind : byte { Rectangle, Text, Icon }

/// <summary>One thing to draw, in units.</summary>
/// <param name="Kind">Which of the other values count.</param>
/// <param name="Box">Place of the rectangle, the text or the icon.</param>
/// <param name="Tone">Color of the shape.</param>
/// <param name="Clip">Hides everything outside.</param>
public readonly record struct Mark(MarkKind Kind, Box Box, Tone Tone, Box? Clip)
{
    public float Corner { get; init; }
    /// <summary>Width of the outline inside the box. Zero fills the rectangle.</summary>
    public float Border { get; init; }
    public string Text { get; init; } = "";
    public TextStyle Style { get; init; }
    public Icon Icon { get; init; }
}

/// <summary>
/// The drawing surface of all views. It only records what to draw, from back to front, so a view knows no renderer and a
/// test can look at every mark.
/// </summary>
public sealed class Sketch(ITextMeasure measure)
{
    private readonly List<Mark> _marks = [];
    private Box? _clip;

    public ReadOnlySpan<Mark> Marks => CollectionsMarshal.AsSpan(_marks);

    public void Fill(Box box, Tone tone, float corner = 0) => Add(new(MarkKind.Rectangle, box, tone, _clip) { Corner = corner });

    public void Outline(Box box, Tone tone, float border = Metrics.Line, float corner = 0) =>
        Add(new(MarkKind.Rectangle, box, tone, _clip) { Border = border, Corner = corner });

    /// <summary>Writes text from the upper edge of the box. It breaks at the width of the box.</summary>
    /// <returns>The size that the text takes.</returns>
    public TextSize Write(Box box, string text, in TextStyle style, Tone tone)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (style.Size < Metrics.SmallestText)
            throw new ArgumentOutOfRangeException(nameof(style), "Text needs at least 18 units.");
        var size = measure.Measure(text, style, box.Width);
        if (text.Length > 0)
            Add(new(MarkKind.Text, box with { Bottom = box.Top + size.Height }, tone, _clip) { Text = text, Style = style });
        return size;
    }

    public TextSize Measure(string text, in TextStyle style, float maximumWidth = float.PositiveInfinity) =>
        measure.Measure(text, style, maximumWidth);

    public void Draw(Icon icon, float left, float top, Tone tone, float size = Metrics.Icon)
    {
        if (icon != Icon.None)
            Add(new(MarkKind.Icon, Box.At(left, top, size, size), tone, _clip) { Icon = icon });
    }

    /// <summary>Limits all marks until the result is disposed. Clips inside each other keep their common part.</summary>
    public ClipScope Clip(Box box)
    {
        var outer = _clip;
        _clip = outer is { } limit ? limit.Intersect(box) : box;
        return new(this, outer);
    }

    internal void Clear()
    {
        _marks.Clear();
        _clip = null;
    }

    private void Add(in Mark mark) => _marks.Add(mark);

    public readonly ref struct ClipScope(Sketch sketch, Box? outer)
    {
        public void Dispose() => sketch._clip = outer;
    }
}
