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
        _measured.Set(text, Style(style, 1), Math.Max(0, maximumWidth));
        return new(_measured.Width, _measured.Height);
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
                    Reserve(1);
                    _quads[count++] = InterfaceQuad.Rectangle(box, color) with
                    {
                        // A thin line must not vanish between two pixels.
                        CornerRadius = mark.Corner * scale, Border = mark.Border > 0 ? Math.Max(1, MathF.Round(mark.Border * scale)) : 0, Clip = clip,
                    };
                    break;
                case MarkKind.Icon:
                    Reserve(1);
                    _quads[count++] = _icons[(int)mark.Icon]!.Draw(box.Left, box.Top, box.Width, color) with { Clip = clip };
                    break;
                default:
                    // The exact width. A rounded one could break a line that was measured to fit.
                    _drawn.Set(mark.Text, Style(mark.Style, scale), mark.Box.Width * scale);
                    Reserve(_drawn.QuadCount);
                    count += _drawn.Draw(_quads.AsSpan(count), mark.Box.Left * scale, mark.Box.Top * scale, color, clip);
                    break;
            }
        }
        _count = count;

        void Reserve(int more)
        {
            if (_quads.Length - count < more)
                Array.Resize(ref _quads, Math.Max(count + more, _quads.Length * 2));
        }
    }

    /// <summary>Puts quads over all earlier ones that an earlier <see cref="Add(ReadOnlySpan{Mark}, float)"/> made.</summary>
    internal void Add(ReadOnlySpan<InterfaceQuad> quads)
    {
        if (_quads.Length - _count < quads.Length)
            Array.Resize(ref _quads, Math.Max(_count + quads.Length, _quads.Length * 2));
        quads.CopyTo(_quads.AsSpan(_count));
        _count += quads.Length;
    }

    /// <summary>The quads since <see cref="Begin"/>, from a place in them on. They stay valid until the next change.</summary>
    internal ReadOnlySpan<InterfaceQuad> From(int start) => _quads.AsSpan(start, _count - start);

    internal int Count => _count;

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
}
