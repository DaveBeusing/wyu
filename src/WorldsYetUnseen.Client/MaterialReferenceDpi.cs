using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace WorldsYetUnseen.Client;

internal static partial class MaterialReferenceDpi
{
    // Called only by the explicit 1080p proof, before its host/UI thread exists.
    // The host must render in physical pixels too; changing the capture thread alone cannot prevent desktop scaling.
    internal static void RequirePhysicalPixels()
    {
        nint perMonitorV2 = new(-4);
        using var process = Process.GetCurrentProcess();
        var current = GetDpiAwarenessContextForProcess(process.Handle);
        if (current == 0)
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        if (!AreDpiAwarenessContextsEqual(current, perMonitorV2) && !SetProcessDpiAwarenessContext(perMonitorV2))
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "The material reference requires process-local Per Monitor V2 before window creation.");
        if (!AreDpiAwarenessContextsEqual(GetThreadDpiAwarenessContext(), perMonitorV2))
            throw new InvalidOperationException("The material reference caller overrides the physical-pixel DPI context.");
    }

    [LibraryImport("user32.dll", SetLastError = true)]
    private static partial nint GetDpiAwarenessContextForProcess(nint process);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetProcessDpiAwarenessContext(nint context);

    [LibraryImport("user32.dll")]
    private static partial nint GetThreadDpiAwarenessContext();

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AreDpiAwarenessContextsEqual(nint first, nint second);
}
