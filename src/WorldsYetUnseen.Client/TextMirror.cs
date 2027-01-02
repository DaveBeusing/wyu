using System.Runtime.InteropServices;

namespace WorldsYetUnseen.Client;

/// <summary>Gives the words of the interface to programs outside the game, such as the test scripts. Each part is the title
/// of a window without a size. It covers nothing, so Windows has nothing to lay over the picture of the game.
/// One thread creates, updates and disposes it.</summary>
internal sealed partial class TextMirror : IDisposable
{
    private const uint PopupStyle = 0x80000000;
    private const uint HiddenStyle = 0x080000A0; // No activate, tool window, transparent for the mouse.
    private readonly Part _sidebar, _performance, _console;

    internal TextMirror(nint owner)
    {
        _sidebar = new(owner, "WYU sidebar");
        _performance = new(owner, "WYU performance");
        _console = new(owner, "WYU world console");
    }

    /// <summary>Takes the words that are on the screen. A part without words is not there.</summary>
    internal void Update(string? sidebar = null, string? performance = null, string? console = null)
    {
        _sidebar.Update(sidebar);
        _performance.Update(performance);
        _console.Update(console);
    }

    public void Dispose()
    {
        _sidebar.Dispose();
        _performance.Dispose();
        _console.Dispose();
    }

    private sealed class Part(nint owner, string label) : IDisposable
    {
        private nint _window;
        private string? _text;

        internal void Update(string? text)
        {
            if (text == _text)
                return;
            if (text is null)
            {
                _ = ShowWindow(_window, 0);
                _ = SetWindowText(_window, label);
                _text = null;
                return;
            }
            if (_window == 0)
                _window = CreateWindowEx(HiddenStyle, "STATIC", label, PopupStyle, 0, 0, 0, 0, owner, 0, 0, 0);
            // The player needs none of this, so a failure only waits for the next update.
            if (_window == 0 || SetWindowText(_window, $"{label} | {text}") == 0)
                return;
            if (_text is null)
                _ = ShowWindow(_window, 4);
            _text = text;
        }

        public void Dispose()
        {
            if (_window != 0)
                _ = DestroyWindow(_window);
            _window = 0;
            _text = null;
        }
    }

    [LibraryImport("user32.dll", EntryPoint = "CreateWindowExW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateWindowEx(uint extended, string className, string title, uint style, int x, int y,
        int width, int height, nint owner, nint menu, nint instance, nint parameter);
    [LibraryImport("user32.dll")]
    private static partial int DestroyWindow(nint window);
    [LibraryImport("user32.dll")]
    private static partial int ShowWindow(nint window, int command);
    [LibraryImport("user32.dll", EntryPoint = "SetWindowTextW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SetWindowText(nint window, string text);
}
