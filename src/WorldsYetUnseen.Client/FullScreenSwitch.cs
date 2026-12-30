namespace WorldsYetUnseen.Client;

/// <summary>What the player chose for the window. The size applies again when full screen ends.</summary>
internal readonly record struct WindowLayout((int Width, int Height) Size, bool FullScreen);

internal readonly record struct WindowArea(int Left, int Top, int Right, int Bottom)
{
    internal int Width => Right - Left;
    internal int Height => Bottom - Top;

    // Windows rounds coordinates when it enlarges the picture of a process that is not DPI aware.
    internal bool Matches(WindowArea other) => Math.Abs(Left - other.Left) <= 1 && Math.Abs(Top - other.Top) <= 1 &&
        Math.Abs(Right - other.Right) <= 1 && Math.Abs(Bottom - other.Bottom) <= 1;
}

/// <param name="Outer">The window with its frame.</param>
/// <param name="Border">The size of the frame: outer minus client size.</param>
/// <param name="Monitor">The whole monitor that shows most of the window, including the taskbar.</param>
internal readonly record struct WindowState(nint Style, WindowArea Outer, (int Width, int Height) Border, WindowArea Monitor);

/// <summary>The native window. Every method returns false when Windows refuses.</summary>
internal interface IWindowFrame
{
    /// <summary>Reads the window. False while it is minimized or gone.</summary>
    bool TryRead(out WindowState state);

    /// <summary>Remembers place and maximized state for <see cref="TryRestorePlace"/>.</summary>
    bool TryKeepPlace();

    /// <summary>Returns to the kept place, as a normal window or also maximized if it was.</summary>
    bool TryRestorePlace(bool maximized);
    bool TrySetStyle(nint style);
    bool TryCover(WindowArea area);
}

/// <summary>
/// Switches one window between its frame and a borderless picture on the whole monitor.
/// A failed switch returns to the state before it. Not thread-safe.
/// </summary>
internal sealed class FullScreenSwitch(IWindowFrame frame)
{
    internal const nint FrameStyle = 0x00cf0000; // WS_OVERLAPPEDWINDOW
    internal const nint MaximizedStyle = 0x01000000; // WS_MAXIMIZE
    private WindowState? _windowed;
    private (WindowArea Outer, WindowArea Monitor)? _refused;

    internal bool Active => _windowed is not null;

    /// <summary>The frame that the window gets back, or null while it has one.</summary>
    internal (int Width, int Height)? Border => _windowed?.Border;

    internal bool TryEnter()
    {
        if (Active)
            return true;
        if (!frame.TryRead(out var windowed) || !frame.TryKeepPlace())
            return false;
        _refused = null;
        // A maximized window would keep its own size rules, so it becomes a normal window first.
        if (((windowed.Style & MaximizedStyle) == 0 || frame.TryRestorePlace(maximized: false)) && TryFill(windowed))
        {
            _windowed = windowed;
            return true;
        }
        Restore(windowed, maximized: true);
        return false;
    }

    /// <summary>Returns the frame. The window is not maximized then, so that it can take the chosen size.</summary>
    internal bool TryLeave()
    {
        if (_windowed is not { } windowed)
            return true;
        if (!frame.TryRead(out _))
            return false;
        if (Restore(windowed, maximized: false))
        {
            _windowed = null;
            return true;
        }
        TryFill(windowed);
        return false;
    }

    /// <summary>
    /// Covers the monitor again after its resolution or scale changed, or after Windows moved the window to another one.
    /// </summary>
    internal void Follow()
    {
        if (!Active || !frame.TryRead(out var state) || state.Outer.Matches(state.Monitor))
            return;
        // A refused change is not repeated until something changes.
        if (_refused == (state.Outer, state.Monitor))
            return;
        if (!frame.TryCover(state.Monitor) || !frame.TryRead(out var after) || !after.Outer.Matches(after.Monitor))
            _refused = (state.Outer, state.Monitor);
    }

    private bool TryFill(WindowState windowed) =>
        frame.TrySetStyle(windowed.Style & ~(FrameStyle | MaximizedStyle)) && frame.TryRead(out var bare) &&
        frame.TryCover(bare.Monitor) && frame.TryRead(out var filled) &&
        filled.Outer.Matches(filled.Monitor) && filled.Border == default;

    private bool Restore(WindowState windowed, bool maximized)
    {
        // Both steps run even if the first one fails, so the window gets back as much as possible.
        var styled = frame.TrySetStyle(windowed.Style & ~MaximizedStyle);
        return frame.TryRestorePlace(maximized) && styled;
    }
}
