using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using WorldsYetUnseen.Interface;

namespace WorldsYetUnseen.Client;

// The desktop compositor blends these click-through panels over the game window.
// Their native handles belong to a separate thread from the renderer and simulation.
internal sealed partial class AlphaOverlay : IDisposable
{
    private const byte PanelOpacity = 179;
    // Sizes are units of the display scale.
    private const int ReticleUnits = 21;
    private const int PanelLeft = 16, PanelRight = 12, PanelBottom = 10;
    private const uint PanelText = 0x00000810; // Word wrap, no mnemonic processing.
    private const uint CalculateText = 0x00000400;
    private const uint PopupStyle = 0x80000000;
    private const uint OverlayStyle = 0x080800A0; // No activate, layered, tool window, transparent.
    private readonly ManualResetEventSlim _stop = new();
    private readonly Thread _thread;
    private readonly nint _owner;
    private volatile string? _menu;
    private volatile string? _performance;
    private volatile bool _reticle;
    private volatile bool _consoleFits = true;

    /// <summary>Draws the same content inside the game, or null. These panels then stay away, and <see cref="TextMirror"/> has the text.</summary>
    internal GameInterface? Interface { get; }

    internal AlphaOverlay(bool activateOwner, GameInterface? gameInterface = null)
    {
        Interface = gameInterface;
        using var process = Process.GetCurrentProcess();
        var owner = process.MainWindowHandle;
        if (owner == 0)
            throw new InvalidOperationException("The game window is not available for the alpha overlay.");
        _owner = owner;
        if (activateOwner)
            _ = SetForegroundWindow(owner);

        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _thread = new Thread(() => Run(owner, ready)) { IsBackground = true, Name = "WYU overlays" };
        _thread.Start();
        try
        {
            ready.Task.GetAwaiter().GetResult();
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    internal string? Menu
    {
        set
        {
            _menu = Silent ? null : value;
            Interface?.SetSidebar(value);
        }
    }

    /// <summary>The words of a screen that <see cref="Interface"/> draws in another form.</summary>
    internal string? Mirror { set => _menu = Silent ? null : value; }
    internal string? Performance { set => _performance = Silent ? null : value; }
    /// <summary>Keeps the panels and the interface in the game empty from now on.</summary>
    internal bool Silent
    {
        get;
        set
        {
            field = value;
            if (value)
                (_menu, _performance) = (null, null);
            Interface?.SetSilent(value);
        }
    }
    /// <summary>The look from the settings. Only <see cref="Interface"/> has one.</summary>
    internal InterfaceSettings Look
    {
        set
        {
            if (Interface is not null)
                Interface.Look = value;
        }
    }
    internal bool Reticle
    {
        set
        {
            _reticle = value;
            Interface?.SetReticle(value);
        }
    }
    internal bool ConsoleFits => _consoleFits;

    internal bool AllowFocusHandoff() =>
        GetForegroundWindow() == _owner && AllowSetForegroundWindow((uint)Environment.ProcessId) != 0;

    public void Dispose()
    {
        _stop.Set();
        _thread.Join();
        if (Interface is not null)
            InterfaceTimes.Requested?.Write();
        _stop.Dispose();
    }

    private void Run(nint owner, TaskCompletionSource ready)
    {
        nint sidebar = 0, telemetry = 0, reticle = 0, terminal = 0;
        (Point Origin, int Size)? reticleDrawn = null;
        using var mirror = new TextMirror(owner);
        var cost = new InterfaceCostMeter(TimeProvider.System);
        PerformanceState? diagnostics = null;
        string? diagnosticsText = null;
        long started;
        try
        {
            sidebar = CreateWindowEx(OverlayStyle, "STATIC", "WYU sidebar", PopupStyle, 0, 0, 0, 0, owner, 0, 0, 0);
            telemetry = CreateWindowEx(OverlayStyle, "STATIC", "WYU performance", PopupStyle, 0, 0, 0, 0, owner, 0, 0, 0);
            terminal = CreateWindowEx(OverlayStyle, "STATIC", "WYU world console", PopupStyle, 0, 0, 0, 0, owner, 0, 0, 0);
            if (sidebar == 0 || telemetry == 0 || terminal == 0)
                throw new Win32Exception(Marshal.GetLastPInvokeError());

            var menu = new Panel(sidebar, "WYU sidebar", 18);
            var metrics = new Panel(telemetry, "WYU performance", 16, requireFit: true);
            var console = new ConsolePanel(terminal);
            ready.SetResult();
            do
            {
                started = Stopwatch.GetTimestamp();
                while (PeekMessage(out var message, 0, 0, 0, 1))
                    DispatchMessage(ref message);

                AlphaWindow.Follow();
                if (IsIconic(owner) != 0 || GetClientRect(owner, out var bounds) == 0)
                {
                    menu.Hide();
                    metrics.Hide();
                    console.Hide();
                    HideReticle();
                    mirror.Update();
                    _consoleFits = false;
                    continue;
                }
                var display = WindowDpi.Of(owner);
                var (unitWidth, unitHeight) = (display.Units(bounds.Right), display.Units(bounds.Bottom));
                _consoleFits = WorldConsole.Fits(unitWidth, unitHeight);
                Interface?.Update(Math.Max(1, bounds.Right), Math.Max(1, bounds.Bottom), display.Factor, _performance, cost.Last);
                if (Interface is { IsDrawing: true } drawn)
                {
                    menu.Hide();
                    metrics.Hide();
                    console.Hide();
                    HideReticle();
                    _consoleRoom = drawn.ConsoleRoom;
                    if (_console is not { } open)
                        mirror.Update(_menu, ReadDiagnostics());
                    else if (GetForegroundWindow() == owner && _consoleFits)
                        mirror.Update(console: open.Words(_consoleRoom));
                    else
                        mirror.Update();
                    continue;
                }
                mirror.Update();
                var origin = new Point();
                if (ClientToScreen(owner, ref origin) == 0 || bounds.Right <= 0 || bounds.Bottom <= 0)
                    continue;

                if (_console is { } view)
                {
                    menu.Hide();
                    metrics.Hide();
                    HideReticle();
                    if (GetForegroundWindow() == owner && _consoleFits)
                    {
                        var size = new Size(Math.Min(760, unitWidth), Math.Min(316, unitHeight));
                        _consoleRoom = MeasureConsole(view, size.Height);
                        console.Update(view, new Point(origin.X + (bounds.Right - display.Pixels(size.Width)) / 2, origin.Y),
                            size, display);
                    }
                    else
                        console.Hide();
                    continue;
                }
                console.Hide();

                // Recovery and navigation take precedence over optional diagnostics.
                var used = menu.Update(_menu, new(origin, new Size(bounds.Right, bounds.Bottom)), 18, 340, display);
                metrics.Update(ReadDiagnostics(), new(new Point(origin.X, origin.Y + used.Height),
                    new Size(bounds.Right, bounds.Bottom - used.Height)), 10, 540, display,
                    // A long sidebar leaves no room below it in a small window.
                    used.Width == 0 ? null : new Area(new Point(origin.X + used.Width, origin.Y),
                        new Size(bounds.Right - used.Width, bounds.Bottom)),
                    // The facts of the game matter more than the cost of the interface.
                    diagnostics?.Text);

                var reticleSize = display.Pixels(ReticleUnits);
                if (!_reticle || bounds.Right < reticleSize || bounds.Bottom < reticleSize)
                {
                    HideReticle();
                    continue;
                }
                if (reticle == 0)
                    reticle = CreateWindowEx(OverlayStyle, "STATIC", "WYU reticle | Aim", PopupStyle, 0, 0, 0, 0, owner, 0, 0, 0);
                var center = new Point(origin.X + bounds.Right / 2 - reticleSize / 2,
                    origin.Y + bounds.Bottom / 2 - reticleSize / 2);
                if (reticle != 0 && reticleDrawn != (center, reticleSize) && DrawReticle(reticle, center, display))
                {
                    if (reticleDrawn is null)
                        _ = ShowWindow(reticle, 4);
                    reticleDrawn = (center, reticleSize);
                }
            } while (!Pause());
        }
        catch (Exception error)
        {
            if (!ready.TrySetException(error))
                Debug.WriteLine(error);
        }
        finally
        {
            if (terminal != 0)
                _ = DestroyWindow(terminal);
            if (reticle != 0)
                _ = DestroyWindow(reticle);
            if (telemetry != 0)
                _ = DestroyWindow(telemetry);
            if (sidebar != 0)
                _ = DestroyWindow(sidebar);
        }

        bool Pause()
        {
            cost.Add(Stopwatch.GetElapsedTime(started));
            return _stop.Wait(32);
        }

        // A new text only when a fact or the measured second changed.
        string? ReadDiagnostics()
        {
            if (_performance is not { } text)
                return null;
            if (diagnostics?.Text != text || diagnostics.Interface != cost.Last)
                diagnosticsText = (diagnostics = new(text, cost.Last)).FullText;
            return diagnosticsText;
        }

        void HideReticle()
        {
            if (reticleDrawn is null)
                return;
            _ = ShowWindow(reticle, 0);
            reticleDrawn = null;
        }
    }

    private sealed class Panel(nint handle, string label, int fontSize, bool fitHeight = true, bool requireFit = false)
    {
        private (string Text, Area Area, int Top, int Width, DisplayScale Display, Area? Fallback)? _drawn;
        private Size _size;

        internal void Hide()
        {
            if (_drawn is null)
                return;
            _ = ShowWindow(handle, 0);
            _drawn = null;
            _size = default;
        }

        /// <summary>
        /// Draws the text in an area, or in the fallback when it must fit and does not, or there the shorter text.
        /// Returns the size of the panel.
        /// </summary>
        internal Size Update(string? text, Area area, int top, int preferredWidth, DisplayScale display, Area? fallback = null,
            string? shorter = null)
        {
            if (text is null || !HasRoom(area) && (fallback is not { } other || !HasRoom(other)))
            {
                Hide();
                return default;
            }
            var layout = (text, area, top, preferredWidth, display, fallback);
            var shown = text;
            if (_drawn == layout)
                return _size;
            var size = DrawSomewhere(text);
            if (size.Height < 0 && shorter is not null && shorter != text)
                size = DrawSomewhere(shorter);
            if (size.Height < 0)
            {
                Hide();
                return default;
            }
            if (size.Height == 0)
                return _size;
            SetWindowText(handle, label + " | " + shown);
            if (_drawn is null)
                _ = ShowWindow(handle, 4);
            _drawn = layout;
            _size = size;
            return size;

            bool HasRoom(Area place) =>
                place.Available.Width > display.Pixels(PanelLeft + PanelRight) && place.Available.Height > display.Pixels(top);

            Size DrawSomewhere(string wanted)
            {
                shown = wanted;
                var drawn = Draw(area);
                return drawn.Height < 0 && fallback is { } second ? Draw(second) : drawn;
            }

            Size Draw(Area place) => !HasRoom(place) ? new Size(0, -1) :
                DrawPanel(handle, shown.Replace(" | ", Environment.NewLine, StringComparison.Ordinal),
                    place, display.Pixels(top), display.Pixels(fontSize), fitHeight, display.Pixels(preferredWidth), requireFit, display);
        }
    }

    // A height of 0 means that nothing was drawn, and -1 that the text does not fit.
    private static Size DrawPanel(nint window, string text, Area area, int top, int fontSize, bool fitHeight,
        int preferredWidth, bool requireFit, DisplayScale display)
    {
        var available = area.Available;
        var font = CreateFont(-fontSize, 0, 0, 0, 400, 0, 0, 0, 1, 0, 0, 4, 0, "Segoe UI");
        if (font == 0)
            return default;
        try
        {
            var size = LayoutPanel(text, available, top, font, preferredWidth, display);
            var measured = MeasurePanelHeight(text, size, top, font, display);
            if (requireFit && measured > available.Height)
                return new Size(0, -1);
            var height = fitHeight ? Math.Min(available.Height, measured) : available.Height;
            if (height == 0)
                return default;
            size = size with { Height = height };
            return DrawLayer(window, area.Origin, size, PanelOpacity, 2, dc =>
            {
                if (SetBkMode(dc, 1) == 0 || SetTextColor(dc, 0x00FFFFFF) == uint.MaxValue)
                    return false;
                var oldFont = SelectObject(dc, font);
                if (oldFont == 0)
                    return false;
                try
                {
                    var rect = PanelTextBounds(size.Width, top, height, display);
                    var wrapped = BreakLongWords(dc, text, rect.Right - rect.Left);
                    return DrawText(dc, wrapped, wrapped.Length, ref rect, PanelText) != 0;
                }
                finally
                {
                    _ = SelectObject(dc, oldFont);
                }
            }) ? size : default;
        }
        finally
        {
            _ = DeleteObject(font);
        }
    }

    // Keep the familiar sidebar width when it fits. Expand only when wrapping would
    // hide the recovery instructions or navigation at the bottom of the client.
    private static Size LayoutPanel(string text, Size available, int top, nint font, int preferredWidth,
        DisplayScale display)
    {
        var width = Math.Min(preferredWidth, available.Width);
        while (width < available.Width && MeasurePanelHeight(text, available with { Width = width }, top, font, display) > available.Height)
            width = Math.Min(available.Width, width + 64);
        return available with { Width = width };
    }

    private static int MeasurePanelHeight(string text, Size available, int top, nint font, DisplayScale display)
    {
        var dc = GetDC(0);
        if (dc == 0)
            return 0;
        var oldFont = SelectObject(dc, font);
        try
        {
            if (oldFont == 0)
                return 0;
            var rect = PanelTextBounds(available.Width, top, top, display);
            var wrapped = BreakLongWords(dc, text, rect.Right - rect.Left);
            var measured = DrawText(dc, wrapped, wrapped.Length, ref rect, PanelText | CalculateText);
            return measured == 0 ? 0 : top + measured + display.Pixels(PanelBottom);
        }
        finally
        {
            if (oldFont != 0)
                _ = SelectObject(dc, oldFont);
            _ = ReleaseDC(0, dc);
        }
    }

    // DrawText wraps at spaces but lets an overlong path/identifier extend past
    // the rectangle. Insert breaks only in those tokens, preserving text elements.
    private static string BreakLongWords(nint dc, string text, int width)
    {
        var result = new StringBuilder(text.Length);
        for (var start = 0; start < text.Length;)
        {
            if (char.IsWhiteSpace(text[start]))
            {
                result.Append(text[start++]);
                continue;
            }
            var end = start + 1;
            while (end < text.Length && !char.IsWhiteSpace(text[end]))
                end++;
            var word = text[start..end];
            if (TextWidth(word) <= width)
                result.Append(word);
            else
            {
                var elements = StringInfo.ParseCombiningCharacters(word);
                var chunk = 0;
                for (var i = 1; i < elements.Length; i++)
                {
                    var next = i + 1 < elements.Length ? elements[i + 1] : word.Length;
                    if (TextWidth(word[chunk..next]) <= width)
                        continue;
                    result.Append(word.AsSpan(chunk, elements[i] - chunk));
                    result.Append('\n');
                    chunk = elements[i];
                }
                result.Append(word.AsSpan(chunk));
            }
            start = end;
        }
        return result.ToString();

        int TextWidth(string value)
        {
            var bounds = new Rect();
            _ = DrawText(dc, value, value.Length, ref bounds, CalculateText | 0x820); // Single line, no mnemonics.
            return bounds.Right - bounds.Left;
        }
    }

    private static Rect PanelTextBounds(int width, int top, int bottom, DisplayScale display) =>
        new() { Left = display.Pixels(PanelLeft), Top = top, Right = width - display.Pixels(PanelRight), Bottom = bottom };

    private static bool DrawReticle(nint window, Point origin, DisplayScale display)
    {
        var size = display.Pixels(ReticleUnits);
        // At custom scales such as 105 %, rounding must not remove the bright line or its outline.
        var line = Math.Min(display.Pixels(10), (size - 1) / 2);
        var outline = Math.Min(display.Pixels(9), line - 1);
        return DrawLayer(window, origin, new Size(size, size), byte.MaxValue, 1, dc =>
        {
            const uint Paint = 0x00F00021;
            const uint White = 0x00FF0062;
            var brush = CreateSolidBrush(0x002C2C2C);
            if (brush == 0)
                return false;
            var previous = SelectObject(dc, brush);
            try
            {
                // Black is transparent. The four outlined arms leave the aim point clear.
                return previous != 0 &&
                    DrawArms(1, 8, outline, Paint) && DrawArms(2, 7, line, White);
            }
            finally
            {
                if (previous != 0)
                    _ = SelectObject(dc, previous);
                _ = DeleteObject(brush);
            }

            // Measured from the near edges only, so the arms stay symmetrical after rounding.
            bool DrawArms(int from, int to, int left, uint raster)
            {
                var start = display.Pixels(from);
                var length = display.Pixels(to) - start;
                var width = size - 2 * left;
                var far = size - start - length;
                return PatBlt(dc, left, start, width, length, raster) != 0 && PatBlt(dc, left, far, width, length, raster) != 0 &&
                    PatBlt(dc, start, left, length, width, raster) != 0 && PatBlt(dc, far, left, length, width, raster) != 0;
            }
        });
    }

    private static bool DrawLayer(nint window, Point origin, Size size, byte opacity, uint flags, Func<nint, bool> paint)
    {
        var desktop = GetDC(0);
        if (desktop == 0)
            return false;
        var dc = CreateCompatibleDC(desktop);
        var bitmap = CreateCompatibleBitmap(desktop, size.Width, size.Height);
        var previous = dc != 0 && bitmap != 0 ? SelectObject(dc, bitmap) : 0;
        try
        {
            if (previous == 0 || PatBlt(dc, 0, 0, size.Width, size.Height, 0x00000042) == 0 || !paint(dc))
                return false;
            var source = new Point();
            var blend = new Blend { Opacity = opacity };
            return UpdateLayeredWindow(window, desktop, ref origin, ref size, dc, ref source, 0, ref blend, flags);
        }
        finally
        {
            if (previous != 0)
                SelectObject(dc, previous);
            if (bitmap != 0)
                _ = DeleteObject(bitmap);
            if (dc != 0)
                _ = DeleteDC(dc);
            _ = ReleaseDC(0, desktop);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Point(int X, int Y);
    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Size(int Width, int Height);
    private readonly record struct Area(Point Origin, Size Available);
    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { internal int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Blend { internal byte Operation, Flags, Opacity, Alpha; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Message
    {
        internal nint Window;
        internal uint Id;
        internal nuint WParam;
        internal nint LParam;
        internal uint Time;
        internal Point Point;
        internal uint Private;
    }

    [LibraryImport("user32.dll", EntryPoint = "CreateWindowExW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial nint CreateWindowEx(uint extended, string className, string title, uint style, int x, int y,
        int width, int height, nint owner, nint menu, nint instance, nint parameter);
    [LibraryImport("user32.dll")]
    private static partial int DestroyWindow(nint window);
    [LibraryImport("user32.dll")]
    private static partial int ShowWindow(nint window, int command);
    [LibraryImport("user32.dll")]
    private static partial nint GetForegroundWindow();
    [LibraryImport("user32.dll")]
    private static partial int AllowSetForegroundWindow(uint processId);
    [LibraryImport("user32.dll")]
    private static partial int SetForegroundWindow(nint window);
    [LibraryImport("user32.dll")]
    private static partial int IsIconic(nint window);
    [LibraryImport("user32.dll")]
    private static partial int GetClientRect(nint window, out Rect bounds);
    [LibraryImport("user32.dll")]
    private static partial int ClientToScreen(nint window, ref Point point);
    [LibraryImport("user32.dll", EntryPoint = "PeekMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PeekMessage(out Message message, nint window, uint min, uint max, uint remove);
    [LibraryImport("user32.dll", EntryPoint = "DispatchMessageW")]
    private static partial nint DispatchMessage(ref Message message);
    [LibraryImport("user32.dll", EntryPoint = "SetWindowTextW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial int SetWindowText(nint window, string text);
    [LibraryImport("user32.dll")]
    private static partial nint GetDC(nint window);
    [LibraryImport("user32.dll")]
    private static partial int ReleaseDC(nint window, nint dc);
    [LibraryImport("gdi32.dll")]
    private static partial nint CreateCompatibleDC(nint dc);
    [LibraryImport("gdi32.dll")]
    private static partial nint CreateCompatibleBitmap(nint dc, int width, int height);
    [LibraryImport("gdi32.dll")]
    private static partial nint SelectObject(nint dc, nint resource);
    [LibraryImport("gdi32.dll")]
    private static partial nint CreateSolidBrush(uint color);
    [LibraryImport("gdi32.dll")]
    private static partial int DeleteObject(nint resource);
    [LibraryImport("gdi32.dll")]
    private static partial int DeleteDC(nint dc);
    [LibraryImport("gdi32.dll", EntryPoint = "CreateFontW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateFont(int height, int width, int escapement, int orientation, int weight,
        uint italic, uint underline, uint strikeout, uint characterSet, uint outputPrecision, uint clipPrecision,
        uint quality, uint pitch, string face);
    [LibraryImport("gdi32.dll")]
    private static partial int SetBkMode(nint dc, int mode);
    [LibraryImport("gdi32.dll")]
    private static partial uint SetTextColor(nint dc, uint color);
    [LibraryImport("gdi32.dll")]
    private static partial int PatBlt(nint dc, int x, int y, int width, int height, uint raster);
    [LibraryImport("user32.dll", EntryPoint = "DrawTextW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int DrawText(nint dc, string text, int length, ref Rect rect, uint flags);
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UpdateLayeredWindow(nint window, nint desktop, ref Point origin, ref Size size,
        nint sourceDc, ref Point source, uint colorKey, ref Blend blend, uint flags);
}
