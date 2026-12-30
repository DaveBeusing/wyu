using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace WorldsYetUnseen.Client;

internal static partial class WindowDpi
{
    private const nint PerMonitorV2 = -4;

    /// <summary>
    /// Makes the game draw every pixel of its window. Without this, Windows reports a smaller window on a scaled
    /// display and enlarges the picture. Must run before the first window opens.
    /// </summary>
    /// <remarks>A compatibility setting of the user wins. Windows then enlarges the picture as before.</remarks>
    internal static void UsePhysicalPixels()
    {
        if (OperatingSystem.IsWindows())
            _ = SetProcessDpiAwarenessContext(PerMonitorV2);
    }

    internal static DisplayScale Of(nint window) => new(GetDpiForWindow(window));

    /// <summary>The scale of the primary display, where the size of a new window is not known better yet.</summary>
    internal static DisplayScale Primary => new(GetDpiForSystem());

    // Called only by the explicit 1080p proof, before its host/UI thread exists.
    // The host must render in physical pixels too; changing the capture thread alone cannot prevent desktop scaling.
    internal static void RequirePhysicalPixels()
    {
        using var process = Process.GetCurrentProcess();
        var current = GetDpiAwarenessContextForProcess(process.Handle);
        if (current == 0)
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        if (!AreDpiAwarenessContextsEqual(current, PerMonitorV2) && !SetProcessDpiAwarenessContext(PerMonitorV2))
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "The material reference requires process-local Per Monitor V2 before window creation.");
        if (!AreDpiAwarenessContextsEqual(GetThreadDpiAwarenessContext(), PerMonitorV2))
            throw new InvalidOperationException("The material reference caller overrides the physical-pixel DPI context.");
    }

    [LibraryImport("user32.dll", SetLastError = true)]
    private static partial nint GetDpiAwarenessContextForProcess(nint process);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetProcessDpiAwarenessContext(nint context);

    [LibraryImport("user32.dll")]
    private static partial uint GetDpiForWindow(nint window);

    [LibraryImport("user32.dll")]
    private static partial uint GetDpiForSystem();

    [LibraryImport("user32.dll")]
    private static partial nint GetThreadDpiAwarenessContext();

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AreDpiAwarenessContextsEqual(nint first, nint second);
}
