using System.Diagnostics;
using System.Runtime.InteropServices;

namespace WorldsYetUnseen.Client;

/// <summary>Applies the window settings to the main window of the game, without a restart.</summary>
internal static partial class AlphaWindow
{
    private const int StyleIndex = -16;
    private const uint NearestMonitor = 2;
    private const uint ShowNormal = 1;
    private const uint ShowMaximized = 3;
    private const uint FrameChanged = 0x0020;
    private const uint KeepOrderAndActivation = 0x0014;
    private const uint KeepPlace = 0x0003;
    private const uint KeepOwnerOrder = 0x0200;
    private static readonly Lock Gate = new();
    private static NativeFrame? s_frame;
    private static FullScreenSwitch? s_switch;

    /// <summary>The frame that the window gets back after full screen, or null while it has one.</summary>
    internal static (int Width, int Height)? HiddenBorder => s_switch?.Border;

    internal static bool TryApply(WindowLayout layout)
    {
        lock (Gate)
        {
            if (!TryAttach(out var screen))
                return false;
            if (layout.FullScreen)
                return screen.TryEnter();
            var left = screen.Active;
            if (!screen.TryLeave())
                return false;
            if (AlphaWindowSize.TryApply(layout.Size))
                return true;
            if (left)
                screen.TryEnter();
            return false;
        }
    }

    /// <summary>
    /// Applies saved settings to a new window. Without full screen, the returned settings name the window that is
    /// really there, so the player can choose full screen again.
    /// </summary>
    internal static bool TryOpen(ref AlphaSettings settings, Func<WindowLayout, bool>? apply = null)
    {
        apply ??= TryApply;
        if (apply(settings.Window))
            return true;
        if (!settings.FullScreen)
            return false;
        settings = settings with { FullScreen = false };
        return apply(settings.Window);
    }

    /// <summary>
    /// Keeps full screen on the whole monitor. Runs on the overlay thread, which must never wait for a switch:
    /// Windows may need this thread to finish the switch, because the overlay belongs to the window.
    /// </summary>
    internal static void Follow()
    {
        if (s_switch is not { Active: true } || !Gate.TryEnter())
            return;
        try { s_switch?.Follow(); }
        finally { Gate.Exit(); }
    }

    // A new world opens a new window, which starts with its frame.
    private static bool TryAttach(out FullScreenSwitch screen)
    {
        using var process = Process.GetCurrentProcess();
        var window = process.MainWindowHandle;
        if (s_switch is null || s_frame?.Window != window)
        {
            s_frame = new NativeFrame(window);
            s_switch = new FullScreenSwitch(s_frame);
        }
        screen = s_switch;
        return window != 0;
    }

    private sealed class NativeFrame(nint window) : IWindowFrame
    {
        private Placement _place;

        internal nint Window => window;

        public bool TryRead(out WindowState state)
        {
            state = default;
            var info = new MonitorInfo { Size = (uint)Marshal.SizeOf<MonitorInfo>() };
            if (IsIconic(window) || !GetWindowRect(window, out var outer) || !GetClientRect(window, out var client) ||
                !GetMonitorInfo(MonitorFromWindow(window, NearestMonitor), ref info))
                return false;
            state = new(GetWindowLong(window, StyleIndex), outer.Area,
                (outer.Area.Width - client.Area.Width, outer.Area.Height - client.Area.Height), info.Monitor.Area);
            return state.Style != 0;
        }

        public bool TryKeepPlace()
        {
            var place = new Placement { Length = (uint)Marshal.SizeOf<Placement>() };
            if (!GetWindowPlacement(window, ref place))
                return false;
            _place = place;
            return true;
        }

        public bool TryRestorePlace(bool maximized)
        {
            var place = _place;
            if (!maximized || place.Show != ShowMaximized)
                place.Show = ShowNormal;
            return SetWindowPlacement(window, in place) &&
                SetWindowPos(window, 0, 0, 0, 0, 0, KeepPlace | KeepOrderAndActivation | KeepOwnerOrder | FrameChanged);
        }

        public bool TrySetStyle(nint style)
        {
            // Zero is also a valid former style, so only the error tells a failure.
            Marshal.SetLastSystemError(0);
            return SetWindowLong(window, StyleIndex, style) != 0 || Marshal.GetLastPInvokeError() == 0;
        }

        public bool TryCover(WindowArea area) => SetWindowPos(window, 0, area.Left, area.Top, area.Width, area.Height,
            KeepOrderAndActivation | KeepOwnerOrder | FrameChanged);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        internal int Left, Top, Right, Bottom;
        internal readonly WindowArea Area => new(Left, Top, Right, Bottom);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        internal uint Size;
        internal Rect Monitor, Work;
        internal uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Placement
    {
        internal uint Length, Flags, Show;
        internal int MinimizedX, MinimizedY, MaximizedX, MaximizedY;
        internal Rect Normal;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowRect(nint window, out Rect rect);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetClientRect(nint window, out Rect rect);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsIconic(nint window);

    [LibraryImport("user32.dll")]
    private static partial nint MonitorFromWindow(nint window, uint flags);

    [LibraryImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetMonitorInfo(nint monitor, ref MonitorInfo info);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetWindowPlacement(nint window, ref Placement placement);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPlacement(nint window, in Placement placement);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static partial nint GetWindowLong(nint window, int index);

    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static partial nint SetWindowLong(nint window, int index, nint value);
}
