using System.Numerics;
using Groundwork.Rendering.UserInterface;
using WorldsYetUnseen.Interface;

namespace WorldsYetUnseen.Client;

/// <summary>
/// Turns the marks of a view into quads of the engine and measures text with the fonts that draw it. It is the only place
/// that knows both sides. One instance belongs to one thread.
/// </summary>
internal sealed class InterfaceDrawing : ITextMeasure
{
    private readonly InterfaceArt _art;
    private readonly InterfaceFont _text, _condensed, _fixed;
    private readonly InterfaceIcon?[] _icons = new InterfaceIcon?[Icons.All.Max(icon => (int)icon) + 1];
    private readonly InterfaceText _measured = new(), _drawn = new();
    // Views measure all their text again when one word changes. Most of it was measured before.
    private const int MaximumSizes = 1024;
    private readonly Dictionary<(string Text, TextStyle Style, float Width), TextSize> _sizes = new(MaximumSizes);
    private InterfaceQuad[] _quads = new InterfaceQuad[256];
    private int _count;

    /// <param name="art">Assets/Interface/interface.gwui.</param>
    /// <exception cref="InvalidDataException">A font or an icon of the design is missing.</exception>
    internal InterfaceDrawing(InterfaceArt art)
    {
        _art = art;
        _text = Font("text");
        _condensed = Font("condensed");
        _fixed = Font("fixed");
        foreach (var icon in Icons.All)
            _icons[(int)icon] = art.TryGetIcon(icon.ToString(), out var found) ? found : throw new InvalidDataException($"The icon {icon} is missing.");

        InterfaceFont Font(string name) => art.TryGetFont(name, out var font) ? font : throw new InvalidDataException($"The font {name} is missing.");
    }

    public TextSize Measure(string text, in TextStyle style, float maximumWidth = float.PositiveInfinity)
    {
        var key = (text, style, maximumWidth);
        if (_sizes.TryGetValue(key, out var size))
            return size;
        _measured.Set(text, Style(style, 1), Math.Max(0, maximumWidth));
        // Texts with numbers never end.
        if (_sizes.Count == MaximumSizes)
            _sizes.Clear();
        return _sizes[key] = new(_measured.Width, _measured.Height);
    }

    /// <summary>Quads for all marks, in pixels. They stay valid until the next call.</summary>
    internal ReadOnlySpan<InterfaceQuad> Draw(ReadOnlySpan<Mark> marks, float scale)
    {
        Begin();
        Add(marks, scale);
        return _quads.AsSpan(0, _count);
    }

    /// <summary>Starts a new list of quads.</summary>
    internal void Begin() => _count = 0;

    /// <summary>Puts the marks of one view over all earlier ones.</summary>
    internal void Add(ReadOnlySpan<Mark> marks, float scale)
    {
        var count = _count;
        foreach (ref readonly var mark in marks)
        {
            InterfaceRectangle box = Pixels(mark.Box, scale);
            InterfaceRectangle? clip = mark.Clip is { } limit ? Pixels(limit, scale) : null;
            var opacity = mark.Tone.Alpha / 255f;
            Vector4 color = InterfaceQuad.Premultiply(new Vector3(mark.Tone.Red, mark.Tone.Green, mark.Tone.Blue) / 255, opacity);
            switch (mark.Kind)
            {
                case MarkKind.Rectangle:
                    Reserve(count, 1);
                    _quads[count++] = InterfaceQuad.Rectangle(box, color) with
                    {
                        // A thin line must not vanish between two pixels.
                        CornerRadius = mark.Corner * scale, Border = mark.Border > 0 ? Math.Max(1, MathF.Round(mark.Border * scale)) : 0, Clip = clip,
                    };
                    break;
                case MarkKind.Icon:
                    Reserve(count, 1);
                    _quads[count++] = _icons[(int)mark.Icon]!.Draw(box.Left, box.Top, box.Width, color) with { Clip = clip };
                    break;
                default:
                    // The exact width. A rounded one could break a line that was measured to fit.
                    _drawn.Set(mark.Text, Style(mark.Style, scale), mark.Box.Width * scale);
                    Reserve(count, _drawn.QuadCount);
                    count += _drawn.Draw(_quads.AsSpan(count), mark.Box.Left * scale, mark.Box.Top * scale, color, clip);
                    break;
            }
        }
        _count = count;
    }

    private void Reserve(int count, int more)
    {
        if (_quads.Length - count < more)
            Array.Resize(ref _quads, Math.Max(count + more, _quads.Length * 2));
    }

    /// <summary>Puts the marks of one view over all earlier ones. Marks that the layer has from the last time keep their quads.</summary>
    internal void Add(ReadOnlySpan<Mark> marks, float scale, Layer layer)
    {
        var start = _count;
        for (var index = 0; index < marks.Length; index++)
        {
            if (layer.Find(index, marks[index], scale) is { IsEmpty: false } kept)
            {
                Reserve(_count, kept.Length);
                kept.CopyTo(_quads.AsSpan(_count));
                _count += kept.Length;
            }
            else
                Add(marks.Slice(index, 1), scale);
            layer.End(index, _count - start);
        }
        layer.Keep(marks, _quads.AsSpan(start, _count - start), scale);
    }

    /// <summary>The marks as the engine takes them.</summary>
    internal InterfaceList CreateList(ReadOnlySpan<Mark> marks, float scale)
    {
        Begin();
        Add(marks, scale);
        return CreateList();
    }

    /// <summary>Everything since <see cref="Begin"/> as the engine takes it.</summary>
    internal InterfaceList CreateList() =>
        InterfaceList.TryCreate(_quads.AsSpan(0, _count), _art.Atlas, out var list) ? list
            : throw new InvalidOperationException("A view has an invalid mark or more quads than the engine draws.");

    // Edges on whole pixels, so panels and rows are sharp at every scale and neighbours leave no gap.
    private static InterfaceRectangle Pixels(Box box, float scale) =>
        new(MathF.Round(box.Left * scale), MathF.Round(box.Top * scale), MathF.Round(box.Right * scale), MathF.Round(box.Bottom * scale));

    private InterfaceTextStyle Style(in TextStyle style, float scale) => new(style.Font switch { TextFont.Text => _text, TextFont.Condensed => _condensed, _ => _fixed }, style.Size * scale)
    {
        Alignment = (InterfaceTextAlignment)style.Alignment,
        EqualDigits = style.EqualDigits,
        MaximumLines = style.MaximumLines,
    };

    /// <summary>The marks of one view and their quads from the last picture that it changed.</summary>
    internal sealed class Layer
    {
        private Mark[] _marks = [];
        private InterfaceQuad[] _quads = [];
        // Where the quads of each mark end, in the last picture and in the one that is being made.
        private int[] _ends = [], _next = [];
        private int _count;
        private float _scale;

        /// <returns>Nothing when the mark at this place is another one now.</returns>
        internal ReadOnlySpan<InterfaceQuad> Find(int index, in Mark mark, float scale)
        {
            if (index >= _count || scale != _scale || _marks[index] != mark)
                return default;
            var start = index == 0 ? 0 : _ends[index - 1];
            return _quads.AsSpan(start, _ends[index] - start);
        }

        internal void End(int index, int end)
        {
            if (index >= _next.Length)
                Array.Resize(ref _next, Math.Max(16, 2 * _next.Length));
            _next[index] = end;
        }

        internal void Keep(ReadOnlySpan<Mark> marks, ReadOnlySpan<InterfaceQuad> quads, float scale)
        {
            Copy(marks, ref _marks);
            Copy(quads, ref _quads);
            (_ends, _next, _count, _scale) = (_next, _ends, marks.Length, scale);
        }

        private static void Copy<T>(ReadOnlySpan<T> from, ref T[] to)
        {
            if (to.Length < from.Length)
                to = new T[Math.Max(from.Length, 2 * to.Length)];
            from.CopyTo(to);
        }
    }
}
