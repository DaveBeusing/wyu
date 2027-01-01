using System.Runtime.InteropServices;
using WorldsYetUnseen.Interface;

namespace WorldsYetUnseen.Client;

internal sealed partial class AlphaOverlay
{
    private const string ConsoleTitle = "WYU world console";
    private volatile ConsoleState? _console;

    private volatile ConsoleRoom _consoleRoom = ConsoleRoom.None;

    internal ConsoleState? Console
    {
        set
        {
            _console = value;
            Interface?.SetConsole(value);
        }
    }

    /// <summary>How far the open console can scroll.</summary>
    internal ConsoleRoom ConsoleRoom => _consoleRoom;

    private readonly record struct ConsoleLayout(ConsoleState View, Point Origin, Size Size, DisplayScale Display, bool Hidden);

    private sealed class ConsolePanel
    {
        private readonly nint _handle;
        private readonly ConsolePublication<ConsoleLayout> _publication;

        internal ConsolePanel(nint handle)
        {
            _handle = handle;
            _publication = new(Draw, PublishText, Marshal.GetLastPInvokeError,
                () => { _ = ShowWindow(_handle, 4); },
                error => System.Diagnostics.Trace.TraceWarning("Console text publication failed (native error {0}); retrying on the next overlay tick.", error));
        }

        internal void Hide()
        {
            if (!_publication.IsVisible)
                return;
            _ = ShowWindow(_handle, 0);
            _ = SetWindowText(_handle, ConsoleTitle);
            _publication.Reset();
        }

        internal void Update(ConsoleState view, Point origin, Size size, DisplayScale display, bool hidden)
        {
            _publication.Update(new(view, origin, size, display, hidden));
        }

        private bool Draw(ConsoleLayout layout)
        {
            var geometry = LayoutConsole(layout.View, layout.Size.Height);
            var rows = VisibleConsoleRows(layout.View, layout.Size.Height, geometry);
            return DrawConsole(_handle, layout.View, rows, layout.Origin, layout.Size, geometry, layout.Display, layout.Hidden);
        }

        private int PublishText(ConsoleLayout layout)
        {
            var view = layout.View;
            var geometry = LayoutConsole(view, layout.Size.Height);
            var rows = VisibleConsoleRows(view, layout.Size.Height, geometry);
            return SetWindowText(_handle, $"{ConsoleTitle} | {string.Join(" | ", rows)} | {view.Prompt}");
        }
    }

    private readonly record struct ConsoleGeometry(int Top, int Footer, int Row, int Font, bool SingleHeader = false)
    {
        internal int RowsAt(int height) => Math.Max(0, (height - Top - Footer - 2) / Row);
    }

    private static ConsoleGeometry LayoutConsole(ConsoleState view, int height)
    {
        ConsoleGeometry standard = height switch
        {
            < 268 => new(48, 56, 16, 13),
            < 304 => new(48, 56, 18, 15),
            _ => new(59, 63, 20, 15),
        };
        if (standard.RowsAt(height) >= view.RequiredRows)
            return standard;

        return height switch
        {
            < 261 => new(28, 55, 15, 12, SingleHeader: true),
            < 283 => new(28, 55, 16, 13, SingleHeader: true),
            _ => new(28, 55, 18, 15, SingleHeader: true),
        };
    }

    private static ConsoleRoom MeasureConsole(ConsoleState view, int height) =>
        ConsoleRoom.For(view.Lines.Count, LayoutConsole(view, height).RowsAt(height));

    private static string[] VisibleConsoleRows(ConsoleState view, int height, ConsoleGeometry geometry) =>
        [.. view.Lines.Skip(MeasureConsole(view, height).First(view)).Take(geometry.RowsAt(height))];

    private static bool DrawConsole(nint handle, ConsoleState view, string[] rows, Point origin, Size size,
        ConsoleGeometry geometry, DisplayScale display, bool hidden) =>
        DrawLayer(handle, origin, new Size(display.Pixels(size.Width), display.Pixels(size.Height)), hidden ? (byte)0 : (byte)247, 2, dc =>
        {
            const uint Background = 0x00251C16;
            const uint Input = 0x00332920;
            const uint Selection = 0x00665240;
            const uint Accent = 0x00D9DF87;
            const uint Text = 0x00F8F0E5;
            const uint Muted = 0x00BDAE9D;
            const int Padding = 16;

            if (!Fill(0, 0, size.Width, size.Height, Background) ||
                !Fill(0, 0, size.Width, 2, Accent) || SetBkMode(dc, 1) == 0)
                return false;

            var font = CreateFont(-display.Pixels(geometry.Font), 0, 0, 0, 400, 0, 0, 0, 1, 0, 0, 4, 0, "Consolas");
            var previous = font == 0 ? 0 : SelectObject(dc, font);
            try
            {
                var title = view.SearchingHistory ? "HISTORY SEARCH" : "WORLD CONSOLE";
                if (geometry.SingleHeader)
                {
                    var heading = size.Width >= 620
                        ? view.SearchingHistory ? "HISTORY SEARCH   Ctrl+R older   Enter edit   Esc cancel"
                            : $"WORLD CONSOLE   Esc / {view.CloseKey} close   Tab complete   Ctrl+R search"
                        : view.SearchingHistory ? "SEARCH   Ctrl+R Enter Esc" : "CONSOLE   Esc Tab Ctrl+R";
                    DrawLine(heading, Padding, 9, Accent);
                }
                else
                {
                    var compact = geometry.Row < 20;
                    DrawLine(title, Padding, compact ? 10 : 12, Accent);
                    var controls = view.SearchingHistory
                        ? size.Width < 510 ? "Ctrl+R · Enter · Esc" : "Ctrl+R older   Enter edit   Esc cancel"
                        : size.Width < 620 ? "Esc · Tab · Ctrl+R · ↑↓"
                            : $"Esc / {view.CloseKey} close   Tab complete   Ctrl+R search   Page ↑↓ scroll   Enter run";
                    DrawLine(controls, Padding, compact ? 29 : 34, Muted);
                }

                var promptY = size.Height - geometry.Footer;
                _ = Fill(8, promptY, size.Width - 8, promptY + 28, Input);
                for (var i = 0; i < rows.Length; i++)
                    DrawLine(rows[i], Padding, geometry.Top + i * geometry.Row, Text);

                var available = Math.Max(1, (size.Width - 2 * Padding - 20) / 9);
                var mark = view.SearchingHistory ? "? " : "> ";
                // The prompt has the cursor as an additional character.
                var prompt = view.Input.Insert(view.Cursor, "▏");
                var start = Math.Max(0, view.Cursor - available + 1);
                if (view.Anchor != view.Cursor)
                {
                    var (from, to) = (Math.Max(start, Math.Min(view.Anchor, view.Cursor)), Math.Max(view.Anchor, view.Cursor) + 1);
                    _ = Fill(Edge(from), promptY + 3, Math.Min(size.Width - Padding, Edge(to)), promptY + 25, Selection);

                    int Edge(int index) => Padding + display.Units(TextWidth(mark + prompt[start..index]));
                }
                DrawLine(mark + prompt[start..], Padding, promptY + 5, Accent);
                DrawLine(view.HintText, Padding, promptY + 35, Muted);
                return true;
            }
            finally
            {
                if (previous != 0)
                    _ = SelectObject(dc, previous);
                if (font != 0)
                    _ = DeleteObject(font);
            }

            // The layout uses units of the display scale. Only the drawing uses pixels.
            bool Fill(int left, int top, int right, int bottom, uint color) =>
                PaintRect(dc, display.Pixels(left), display.Pixels(top), display.Pixels(right), display.Pixels(bottom), color);

            int TextWidth(string text)
            {
                var bounds = new Rect();
                _ = DrawText(dc, text, text.Length, ref bounds, CalculateText | 0x820); // Single line, no mnemonics.
                return bounds.Right;
            }

            void DrawLine(string text, int left, int top, uint color)
            {
                if (size.Width <= left + Padding || top >= size.Height)
                    return;
                _ = SetTextColor(dc, color);
                var bounds = new Rect
                {
                    Left = display.Pixels(left), Top = display.Pixels(top),
                    Right = display.Pixels(size.Width - Padding), Bottom = display.Pixels(size.Height)
                };
                _ = DrawText(dc, text, text.Length, ref bounds, 0x00008820); // Single line, ellipsis, no mnemonics.
            }
        });

    private static bool PaintRect(nint dc, int left, int top, int right, int bottom, uint color)
    {
        var brush = CreateSolidBrush(color);
        if (brush == 0)
            return false;
        try
        {
            var rect = new Rect { Left = left, Top = top, Right = right, Bottom = bottom };
            return FillRect(dc, ref rect, brush) != 0;
        }
        finally
        {
            _ = DeleteObject(brush);
        }
    }

    [LibraryImport("user32.dll")]
    private static partial int FillRect(nint dc, ref Rect bounds, nint brush);
}
