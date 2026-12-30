using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace WorldsYetUnseen.PlayCheck;

/// <summary>The real game in its own process. Only this process is ever closed.</summary>
internal sealed class GameWindow : IGame
{
    private readonly Process _process;
    private readonly InputWatch _watch;
    private readonly StreamWriter _log;
    private readonly nint _window;

    internal GameWindow(string client, string[] arguments, Dictionary<string, string> environment, InputWatch watch, string log)
    {
        _watch = watch;
        _log = new StreamWriter(log, append: true) { AutoFlush = true };
        var start = new ProcessStartInfo(client)
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
            WorkingDirectory = Path.GetDirectoryName(client)!,
        };
        foreach (var argument in arguments)
            start.ArgumentList.Add(argument);
        // Options of the calling console must not change the checked game.
        foreach (var name in start.Environment.Keys.Where(static name => name.StartsWith("WYU_", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("GROUNDWORK_", StringComparison.OrdinalIgnoreCase)).ToArray())
            start.Environment.Remove(name);
        foreach (var (name, value) in environment)
            start.Environment[name] = value;
        _log.WriteLine($"{DateTime.Now:HH:mm:ss} start {string.Join(' ', arguments)}");
        _process = Process.Start(start) ?? throw new CheckFailedException("The game did not start.");
        _process.OutputDataReceived += (_, line) => Log(line.Data);
        _process.ErrorDataReceived += (_, line) => Log(line.Data);
        _process.BeginOutputReadLine();
        _process.BeginErrorReadLine();
        try
        {
            var clock = Stopwatch.StartNew();
            while (_window == 0)
            {
                Wait(30);
                _process.Refresh();
                _window = _process.HasExited ? throw new CheckFailedException("The game closed before it showed a window.") : _process.MainWindowHandle;
                if (clock.Elapsed.TotalSeconds > 20)
                    throw new CheckFailedException("The game showed no window within 20 s.");
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public string Sidebar => Native.ReadPanel(_window, "WYU sidebar | ");
    public string Performance => Native.ReadPanel(_window, "WYU performance | ");
    public string Console => Native.ReadPanel(_window, "WYU world console | ");

    public (int Width, int Height) ClientSize => Native.GetClientRect(_window, out var area)
        ? (area.Right, area.Bottom) : throw new CheckFailedException("The game window is gone.");

    public void Send(Key key, bool down)
    {
        _watch.ThrowIfForeign();
        if (down)
            Focus();
        var flags = key is >= Key.Left and <= Key.Down ? 0x01000001L : 1L;
        Native.PostMessage(_window, down ? 0x100u : 0x101u, (nint)key, (nint)(down ? flags : flags | 0xC0000000L));
    }

    public Picture Capture()
    {
        Focus();
        var (width, height) = ClientSize;
        var origin = new Native.Point();
        if (width <= 0 || height <= 0 || !Native.ClientToScreen(_window, ref origin))
            throw new CheckFailedException("The game window cannot be captured.");
        return new Picture(width, height, Native.ReadScreen(origin.X, origin.Y, width, height));
    }

    public void Wait(int milliseconds)
    {
        Thread.Sleep(milliseconds);
        _watch.ThrowIfForeign();
        if (_process.HasExited && _process.ExitCode != 0)
            throw new CheckFailedException($"The game closed with code {_process.ExitCode}.");
    }

    public int? WaitForExit(int milliseconds) => _process.WaitForExit(milliseconds) ? _process.ExitCode : null;

    public void RequestClose() => Native.PostMessage(_window, 0x10, 0, 0);

    public void Dispose()
    {
        try
        {
            if (!_process.HasExited)
            {
                RequestClose();
                if (!_process.WaitForExit(10_000))
                {
                    Log("PLAY CHECK: the game did not close and was stopped.");
                    _process.Kill();
                    _process.WaitForExit(10_000);
                }
            }
        }
        finally
        {
            // Drains the remaining output before the log closes.
            if (_process.HasExited)
                _process.WaitForExit();
            _process.Dispose();
            lock (_log)
                _log.Dispose();
        }
    }

    private void Log(string? line)
    {
        if (line is null)
            return;
        lock (_log)
            _log.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {line}");
    }

    private void Focus()
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            if (Native.GetForegroundWindow() == _window)
                return;
            Native.SetForegroundWindow(_window);
            Wait(100);
            if (Native.GetForegroundWindow() == _window)
                return;
            _watch.ClickTitle(_window);
            Wait(150);
        }
        throw new CheckFailedException("The game window did not get the keyboard focus.");
    }
}

/// <summary>Watches the computer for input from a person, from the start of the tool to its end.</summary>
internal sealed class InputWatch : IDisposable
{
    private const int OwnInputMilliseconds = 300;
    private readonly Thread _thread;
    private volatile bool _stop;
    private volatile string? _foreign;
    private long _ownUntil;
    private long _quietSince = Environment.TickCount64;

    internal InputWatch()
    {
        _thread = new Thread(Run) { IsBackground = true, Name = "Input watch" };
        _thread.Start();
    }

    internal void ThrowIfForeign()
    {
        if (_foreign is { } reason)
            throw new ForeignInputException(reason);
    }

    /// <summary>Waits for a computer that nobody uses. Returns false when the time limit passes first.</summary>
    internal bool WaitForQuiet(int seconds, int limitSeconds)
    {
        var limit = Environment.TickCount64 + limitSeconds * 1000L;
        while (Environment.TickCount64 - Volatile.Read(ref _quietSince) < seconds * 1000L)
        {
            if (Environment.TickCount64 > limit)
                return false;
            Thread.Sleep(100);
        }
        _foreign = null;
        return true;
    }

    /// <summary>A short click on the title bar, for the case that Windows does not hand over the focus.</summary>
    internal void ClickTitle(nint window)
    {
        if (!Native.GetWindowRect(window, out var bounds) || !Native.GetCursorPos(out var before))
            return;
        var target = new Native.Point { X = (bounds.Left + bounds.Right) / 2, Y = bounds.Top + 16 };
        if (Native.WindowFromPoint(target) != window)
            return;
        ThrowIfForeign();
        Volatile.Write(ref _ownUntil, Environment.TickCount64 + OwnInputMilliseconds);
        Native.SetCursorPos(target.X, target.Y);
        Native.mouse_event(2, 0, 0, 0, 0);
        Native.mouse_event(4, 0, 0, 0, 0);
        Native.SetCursorPos(before.X, before.Y);
    }

    public void Dispose()
    {
        _stop = true;
        _thread.Join();
    }

    private void Run()
    {
        var guard = NewGuard();
        while (!_stop)
        {
            Native.GetCursorPos(out var cursor);
            var now = Environment.TickCount64;
            guard.Observe(now, Native.LastInput(), Native.AnyKeyDown(), (cursor.X, cursor.Y),
                now <= Volatile.Read(ref _ownUntil), Native.IsForegroundCentre(cursor));
            if (guard.Foreign is { } reason)
            {
                _foreign = reason;
                Volatile.Write(ref _quietSince, now);
                guard = NewGuard();
            }
            Thread.Sleep(15);
        }
    }

    private static InputGuard NewGuard()
    {
        Native.GetCursorPos(out var cursor);
        return new InputGuard(Native.LastInput(), (cursor.X, cursor.Y));
    }
}

internal static partial class Native
{
    private const uint CopySource = 0x00CC0020, CaptureLayered = 0x40000000;

    [StructLayout(LayoutKind.Sequential)] internal struct Point { internal int X, Y; }
    [StructLayout(LayoutKind.Sequential)] internal struct Rect { internal int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct InputInfo { internal uint Size, Time; }
    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapHeader
    {
        internal int Size, Width, Height;
        internal short Planes, Bits;
        internal int Compression, ImageSize, XPixels, YPixels, Used, Important;
    }

    internal static uint LastInput()
    {
        var info = new InputInfo { Size = 8 };
        return GetLastInputInfo(ref info) ? info.Time : 0;
    }

    internal static bool AnyKeyDown()
    {
        for (var key = 1; key < 255; key++)
            if ((GetAsyncKeyState(key) & 0x8000) != 0)
                return true;
        return false;
    }

    internal static bool IsForegroundCentre(Point cursor)
    {
        var window = GetForegroundWindow();
        var origin = new Point();
        return GetClientRect(window, out var area) && ClientToScreen(window, ref origin) &&
            Math.Abs(cursor.X - origin.X - area.Right / 2) <= 12 && Math.Abs(cursor.Y - origin.Y - area.Bottom / 2) <= 12;
    }

    /// <summary>The text of a visible panel that belongs to the game window, or an empty string.</summary>
    internal static unsafe string ReadPanel(nint owner, string prefix)
    {
        Span<char> title = stackalloc char[4096];
        for (var window = GetTopWindow(0); window != 0; window = GetWindow(window, 2))
        {
            if (GetWindow(window, 4) != owner || !IsWindowVisible(window))
                continue;
            fixed (char* buffer = title)
            {
                var text = title[..GetWindowText(window, buffer, title.Length)];
                if (text.StartsWith(prefix, StringComparison.Ordinal))
                    return text[prefix.Length..].ToString();
            }
        }
        return "";
    }

    internal static byte[] ReadScreen(int x, int y, int width, int height)
    {
        var pixels = new byte[width * height * 4];
        // A negative height stores the top row first.
        var header = new BitmapHeader { Size = 40, Width = width, Height = -height, Planes = 1, Bits = 32 };
        var screen = GetDC(0);
        var memory = CreateCompatibleDC(screen);
        var bitmap = CreateCompatibleBitmap(screen, width, height);
        try
        {
            var previous = SelectObject(memory, bitmap);
            var copied = BitBlt(memory, 0, 0, width, height, screen, x, y, CopySource | CaptureLayered);
            SelectObject(memory, previous);
            if (!copied || GetDIBits(memory, bitmap, 0, (uint)height, pixels, ref header, 0) != height)
                throw new Win32Exception("The screen could not be read.");
            return pixels;
        }
        finally
        {
            DeleteObject(bitmap);
            DeleteDC(memory);
            _ = ReleaseDC(0, screen);
        }
    }

    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] internal static partial bool SetProcessDpiAwarenessContext(nint context);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] internal static partial bool GetClientRect(nint window, out Rect area);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] internal static partial bool GetWindowRect(nint window, out Rect area);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] internal static partial bool ClientToScreen(nint window, ref Point point);
    [LibraryImport("user32.dll", EntryPoint = "PostMessageW")] [return: MarshalAs(UnmanagedType.Bool)] internal static partial bool PostMessage(nint window, uint message, nint key, nint flags);
    [LibraryImport("user32.dll")] internal static partial nint GetForegroundWindow();
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] internal static partial bool SetForegroundWindow(nint window);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] internal static partial bool GetCursorPos(out Point point);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] internal static partial bool SetCursorPos(int x, int y);
    [LibraryImport("user32.dll")] internal static partial nint WindowFromPoint(Point point);
    [LibraryImport("user32.dll")] internal static partial void mouse_event(uint flags, uint x, uint y, uint data, nuint extra);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool GetLastInputInfo(ref InputInfo info);
    [LibraryImport("user32.dll")] private static partial short GetAsyncKeyState(int key);
    [LibraryImport("user32.dll")] private static partial nint GetTopWindow(nint window);
    [LibraryImport("user32.dll")] private static partial nint GetWindow(nint window, uint command);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool IsWindowVisible(nint window);
    [LibraryImport("user32.dll", EntryPoint = "GetWindowTextW")] private static unsafe partial int GetWindowText(nint window, char* text, int capacity);
    [LibraryImport("user32.dll")] private static partial nint GetDC(nint window);
    [LibraryImport("user32.dll")] private static partial int ReleaseDC(nint window, nint context);
    [LibraryImport("gdi32.dll")] private static partial nint CreateCompatibleDC(nint context);
    [LibraryImport("gdi32.dll")] private static partial nint CreateCompatibleBitmap(nint context, int width, int height);
    [LibraryImport("gdi32.dll")] private static partial nint SelectObject(nint context, nint item);
    [LibraryImport("gdi32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool DeleteObject(nint item);
    [LibraryImport("gdi32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool DeleteDC(nint context);
    [LibraryImport("gdi32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool BitBlt(nint target, int x, int y, int width, int height, nint source, int sourceX, int sourceY, uint operation);
    [LibraryImport("gdi32.dll")] private static partial int GetDIBits(nint context, nint bitmap, uint first, uint lines, [Out] byte[] pixels, ref BitmapHeader header, uint usage);
}
