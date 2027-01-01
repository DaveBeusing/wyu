namespace WorldsYetUnseen.Interface;

/// <summary>
/// The room of the interface in units. One unit is one pixel at 100 % Windows scaling in a window of up to 1080 lines.
/// </summary>
/// <param name="Width">Width of the window in units.</param>
/// <param name="Height">Height of the window in units.</param>
/// <param name="Scale">Pixels for one unit.</param>
/// <param name="HighContrast">Solid panels from the settings.</param>
/// <param name="Opacity">Opacity of the panels in percent, from the settings.</param>
public readonly record struct InterfacePage(float Width, float Height, float Scale, bool HighContrast = false, int Opacity = Palette.MinimumOpacity)
{
    public const float MinimumWidth = 960, MinimumHeight = 540;
    private const float WideWidth = 1280, WideHeight = 720, StandardLines = 1080;

    /// <summary>True when there is room for only one list at a time.</summary>
    public bool IsCompact => Width < WideWidth || Height < WideHeight;

    /// <summary>Free space between the content and the edge of the window.</summary>
    public float Margin => IsCompact ? Metrics.CompactMargin : Metrics.WideMargin;

    public Palette Palette => HighContrast ? Palette.HighContrast : Palette.WithOpacity(Opacity);

    /// <summary>Everything inside the margin.</summary>
    public Box Content => new Box(0, 0, Width, Height).Inset(Margin);

    /// <param name="width">Width of the window in pixels.</param>
    /// <param name="height">Height of the window in pixels.</param>
    /// <param name="displayScale">Windows scaling, 1 for 100 %.</param>
    /// <param name="playerScale">Size from the settings, 1 to 2.</param>
    /// <param name="highContrast">Solid panels from the settings.</param>
    /// <param name="opacity">Opacity of the panels in percent, from the settings.</param>
    public static InterfacePage Fit(int width, int height, float displayScale = 1, float playerScale = 1, bool highContrast = false,
        int opacity = Palette.MinimumOpacity)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        if (!(displayScale is > 0 and <= 10))
            throw new ArgumentOutOfRangeException(nameof(displayScale));
        var wanted = Math.Max(displayScale, height / StandardLines) * Math.Clamp(playerScale, 1, 2);
        // A screen keeps its smallest room before the text gets its full size.
        var scale = Math.Min(wanted, Math.Min(width / MinimumWidth, height / MinimumHeight));
        return new(width / scale, height / scale, scale, highContrast, opacity);
    }
}

/// <summary>Lengths in units and times that all screens share.</summary>
public static class Metrics
{
    public const float Step = 8, WideMargin = 48, CompactMargin = 24, Corner = 3, Line = 2, Icon = 24;
    /// <summary>No text is smaller.</summary>
    public const float SmallestText = 18;
    /// <summary>Longest line of running text.</summary>
    public const int LineCharacters = 80;
    public static readonly TimeSpan Appear = TimeSpan.FromMilliseconds(120), Leave = TimeSpan.FromMilliseconds(200);
}

/// <summary>Edges in units. Y grows downwards.</summary>
public readonly record struct Box(float Left, float Top, float Right, float Bottom)
{
    public float Width => Right - Left;
    public float Height => Bottom - Top;

    public static Box At(float left, float top, float width, float height) => new(left, top, left + width, top + height);

    public Box Inset(float distance) => new(Left + distance, Top + distance, Right - distance, Bottom - distance);

    public bool Contains(Box other) =>
        other.Left >= Left && other.Top >= Top && other.Right <= Right && other.Bottom <= Bottom;

    public Box Intersect(Box other) =>
        new(Math.Max(Left, other.Left), Math.Max(Top, other.Top), Math.Min(Right, other.Right), Math.Min(Bottom, other.Bottom));
}
