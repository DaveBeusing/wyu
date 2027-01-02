using System.Runtime.InteropServices;

namespace WorldsYetUnseen.Client.Tests;

internal static partial class TextMirrorTests
{
    internal static void ScriptsReadTheWordsOfWindowsWithoutASize()
    {
        if (!OperatingSystem.IsWindows())
        {
            Console.WriteLine("The windows of the text mirror need Windows. Nothing was tested here.");
            return;
        }
        var owner = CreateWindowEx(0, "STATIC", "Owner", 0x80000000, 0, 0, 100, 100, 0, 0, 0, 0);
        Check(owner != 0, "The test has no window");
        try
        {
            using (var mirror = new TextMirror(owner))
            {
                Check(Read(owner) == "", $"Words before the first update: {Read(owner)}");
                mirror.Update("Paused | > Resume", "Frame 9.1 ms");
                Check(Read(owner) == "WYU performance | Frame 9.1 ms; WYU sidebar | Paused | > Resume", Read(owner));
                mirror.Update(console: "one | > ▏");
                Check(Read(owner) == "WYU world console | one | > ▏", Read(owner));
                mirror.Update("Paused | > Save");
                Check(Read(owner) == "WYU sidebar | Paused | > Save", Read(owner));
                mirror.Update();
                Check(Read(owner) == "", $"Words stay: {Read(owner)}");
                mirror.Update("Paused | > Save");
                Check(Read(owner) == "WYU sidebar | Paused | > Save", "The same words do not return");
            }
            Check(Read(owner) == "", "A window stays");
        }
        finally
        {
            _ = DestroyWindow(owner);
        }
    }

    // Finds the windows like scripts/Read-AlphaOverlay.ps1 and the play check: visible, and owned by the game.
    private static string Read(nint owner)
    {
        var found = new List<string>();
        for (var window = GetTopWindow(0); window != 0; window = GetWindow(window, 2))
        {
            if (GetWindow(window, 4) != owner || IsWindowVisible(window) == 0)
                continue;
            Check(GetWindowRect(window, out var bounds) != 0 && bounds.Right == bounds.Left && bounds.Bottom == bounds.Top, "A window covers the game");
            var title = new char[1024];
            found.Add(new(title, 0, GetWindowText(window, title, title.Length)));
        }
        found.Sort(StringComparer.Ordinal);
        return string.Join("; ", found);
    }

    private static void Check(bool value, string message)
    {
        if (!value)
            throw new InvalidOperationException(message);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { internal int Left, Top, Right, Bottom; }

    [LibraryImport("user32.dll", EntryPoint = "CreateWindowExW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateWindowEx(uint extended, string className, string title, uint style, int x, int y,
        int width, int height, nint owner, nint menu, nint instance, nint parameter);
    [LibraryImport("user32.dll")]
    private static partial int DestroyWindow(nint window);
    [LibraryImport("user32.dll")]
    private static partial nint GetTopWindow(nint window);
    [LibraryImport("user32.dll")]
    private static partial nint GetWindow(nint window, uint command);
    [LibraryImport("user32.dll")]
    private static partial int IsWindowVisible(nint window);
    [LibraryImport("user32.dll")]
    private static partial int GetWindowRect(nint window, out Rect bounds);
    [LibraryImport("user32.dll", EntryPoint = "GetWindowTextW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int GetWindowText(nint window, [Out] char[] text, int capacity);
}
