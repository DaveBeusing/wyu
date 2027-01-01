namespace WorldsYetUnseen.Interface;

public enum TextFont : byte
{
    /// <summary>Barlow Medium for sentences.</summary>
    Text,
    /// <summary>Barlow Condensed Medium for short labels and numbers.</summary>
    Condensed,
    /// <summary>A font in which all characters have the same width, for the console.</summary>
    Fixed
}

public enum TextAlignment : byte { Left, Center, Right }

/// <summary>Font and size in units. The roles below are the only sizes of the design.</summary>
public readonly record struct TextStyle(TextFont Font, float Size)
{
    public TextAlignment Alignment { get; init; }

    /// <summary>Ends the text with an ellipsis after this many lines. Zero sets no limit.</summary>
    public int MaximumLines { get; init; }

    /// <summary>Gives all digits the same width, so a changing number does not move.</summary>
    public bool EqualDigits { get; init; }

    public static TextStyle Body => new(TextFont.Text, 22);
    public static TextStyle Secondary => new(TextFont.Text, 20);
    /// <summary>Short labels. Write them in capitals, but keep the case of units such as km and kW.</summary>
    public static TextStyle Label => new(TextFont.Condensed, 22);
    public static TextStyle Number => new(TextFont.Condensed, 22) { EqualDigits = true };
    /// <summary>Console text. 80 characters fit into the smallest window.</summary>
    public static TextStyle Console => new(TextFont.Fixed, 20);
    public static TextStyle CompactConsole => Console with { Size = Metrics.SmallestText };
    public static TextStyle Heading => new(TextFont.Text, 32);
}

/// <summary>Size of a text in units.</summary>
public readonly record struct TextSize(float Width, float Height);

/// <summary>Measures text with the fonts that will draw it.</summary>
public interface ITextMeasure
{
    /// <param name="text">Lines end at a line feed or before the maximum width.</param>
    /// <param name="style">Font and size.</param>
    /// <param name="maximumWidth">Width of the box in units, or infinity.</param>
    TextSize Measure(string text, in TextStyle style, float maximumWidth = float.PositiveInfinity);
}
