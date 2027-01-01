using System.Text;

namespace WorldsYetUnseen.Interface;

/// <summary>The console with output, one input line and suggestions. Long lines continue in the next row.</summary>
public sealed class ConsoleView(ITextMeasure measure) : InterfaceView<ConsoleState>(measure)
{
    private const int MostRows = 20, MirrorLines = 12;
    private const float Padding = Metrics.Step * 2, HeaderHeight = 40, InputHeight = 36, HintHeight = 32, Bar = 4, CaretWidth = 2;
    private const string PromptMark = "> ", SearchMark = "? ", Indent = "  ";
    private readonly List<(string Text, bool IsCommand)> _rows = [];

    /// <summary>Belongs to the last drawing.</summary>
    public ConsoleRoom Room { get; private set; } = ConsoleRoom.None;

    protected override void Draw(ConsoleState state, in InterfacePage page, Sketch sketch)
    {
        var palette = page.Palette;
        var style = page.IsCompact ? TextStyle.CompactConsole : TextStyle.Console;
        var character = sketch.Measure("0", style);
        var width = MathF.Min(page.Content.Width, MathF.Ceiling(character.Width * Metrics.LineCharacters) + 2 * Padding + 1);
        var columns = Math.Max(Indent.Length + 1, (int)((width - 2 * Padding) / character.Width));
        var rowHeight = MathF.Ceiling(character.Height);
        const float around = HeaderHeight + Metrics.Step + InputHeight + HintHeight + Metrics.Step;
        var visible = Math.Clamp((int)((page.Content.Height - around) / rowHeight), 1, MostRows);

        _rows.Clear();
        foreach (var line in state.Lines)
            Wrap(line, columns);
        Room = ConsoleRoom.For(_rows.Count, visible);

        var panel = Box.At((page.Width - width) / 2, page.Content.Top, width, around + visible * rowHeight);
        sketch.Fill(panel, palette.Menu, Metrics.Corner);
        using var clip = sketch.Clip(panel);
        var inside = panel with { Left = panel.Left + Padding, Right = panel.Right - Padding };
        DrawHeader(state, inside, palette, sketch);

        var output = Box.At(inside.Left, panel.Top + HeaderHeight, inside.Width, visible * rowHeight);
        var first = Room.First(state);
        for (var row = 0; row < Math.Min(visible, _rows.Count); row++)
        {
            var (text, isCommand) = _rows[first + row];
            sketch.Write(Box.At(output.Left, output.Top + row * rowHeight, output.Width, rowHeight), text, style with { MaximumLines = 1 },
                isCommand ? palette.Muted : palette.Paper);
        }
        if (Room.MaximumScroll > 0)
        {
            var length = output.Height * visible / _rows.Count;
            sketch.Fill(Box.At(panel.Right - Metrics.Step - Bar / 2, output.Top + output.Height * first / _rows.Count, Bar, length), palette.Muted, Bar / 2);
        }

        var input = Box.At(panel.Left + Metrics.Step, output.Bottom + Metrics.Step, panel.Width - 2 * Metrics.Step, InputHeight);
        sketch.Outline(input, palette.Signal, corner: Metrics.Corner);
        DrawInput(state, Box.At(inside.Left, input.Top + (InputHeight - rowHeight) / 2, inside.Width, rowHeight), columns, character.Width, style, palette, sketch);
        DrawHint(state, Box.At(inside.Left, input.Bottom + Metrics.Step / 2, inside.Width, HintHeight), palette, sketch);
    }

    private static void DrawHeader(ConsoleState state, Box inside, Palette palette, Sketch sketch)
    {
        var top = inside.Top + Metrics.Step / 2;
        var title = state.SearchingHistory ? "HISTORY SEARCH" : "WORLD CONSOLE";
        var used = sketch.Write(inside with { Top = top }, title, TextStyle.Label, palette.Paper).Width + Metrics.Step * 3;
        // The first one that fits. The keys of the prompt are the most important ones.
        string[] choices = state.SearchingHistory
            ? ["Ctrl+R older  ·  Enter edit  ·  Esc cancel", "Ctrl+R  ·  Enter  ·  Esc"]
            :
            [
                $"Esc / {state.CloseKey} close  ·  Tab complete  ·  Ctrl+R search  ·  ↑↓ history  ·  Page ↑↓ scroll",
                $"Esc / {state.CloseKey} close  ·  Tab complete  ·  Ctrl+R search  ·  Page ↑↓",
                $"Esc / {state.CloseKey}  ·  Tab  ·  Ctrl+R",
            ];
        foreach (var keys in choices)
        {
            var width = MathF.Ceiling(sketch.Measure(keys, TextStyle.Label).Width) + 1;
            if (width > inside.Width - used)
                continue;
            sketch.Write(new(inside.Right - width, top, inside.Right, inside.Bottom), keys, TextStyle.Label, palette.Muted);
            return;
        }
    }

    private static void DrawInput(ConsoleState state, Box line, int columns, float character, in TextStyle style, Palette palette, Sketch sketch)
    {
        // The cursor stays visible. It needs a place behind the last character.
        var mark = state.SearchingHistory ? SearchMark : PromptMark;
        var room = columns - mark.Length - 1;
        var start = Math.Max(0, state.Cursor - room);
        var end = Math.Min(state.Input.Length, start + room);
        var left = line.Left + mark.Length * character;
        Write(line.Left, mark, palette.Muted, style);

        var (from, to) = (Math.Clamp(Math.Min(state.Anchor, state.Cursor), start, end), Math.Clamp(Math.Max(state.Anchor, state.Cursor), start, end));
        if (to > from)
            sketch.Fill(Box.At(X(from), line.Top, (to - from) * character, line.Height), palette.Signal);
        Write(X(start), state.Input[start..from], palette.Paper, style);
        Write(X(from), state.Input[from..to], palette.Ink, style);
        Write(X(to), state.Input[to..end], palette.Paper, style);
        sketch.Fill(Box.At(X(state.Cursor) - CaretWidth / 2, line.Top, CaretWidth, line.Height), palette.Signal);

        float X(int index) => left + (index - start) * character;

        void Write(float x, string text, Tone tone, in TextStyle look) =>
            sketch.Write(Box.At(x, line.Top, text.Length * character + 1, line.Height), text, look with { MaximumLines = 1 }, tone);
    }

    // Whole words only. A number says how many others there are.
    private static void DrawHint(ConsoleState state, Box line, Palette palette, Sketch sketch)
    {
        var style = TextStyle.Secondary with { MaximumLines = 1 };
        var text = state.HintText;
        if (state.Hint is null)
            for (var count = state.Suggestions.Count - 1; count > 0 && sketch.Measure(text, style).Width > line.Width; count--)
                text = $"{string.Join("  ·  ", state.Suggestions.Take(count))}  ·  +{state.Suggestions.Count - count}";
        sketch.Write(line, text, style, palette.Muted);
    }

    private void Wrap(string line, int columns)
    {
        var isCommand = line.StartsWith(PromptMark, StringComparison.Ordinal);
        var (start, indent) = (0, "");
        while (line.Length - start > columns - indent.Length)
        {
            var end = start + columns - indent.Length;
            // At the last space that fits, or else inside of a long word.
            var space = line.LastIndexOf(' ', end, end - start);
            var next = space > start ? space + 1 : end;
            if (space <= start)
            {
                if (char.IsSurrogatePair(line[end - 1], line[end]))
                    next = --end;
            }
            else
                end = space;
            _rows.Add((indent + line[start..end], isCommand));
            (start, indent) = (next, Indent);
        }
        _rows.Add((indent + line[start..], isCommand));
    }

    /// <summary>The newest lines, or the first ones of help, and the input as the last line. Scripts search for a result here,
    /// so old results must not stay in it for long.</summary>
    protected override void Describe(ConsoleState state, StringBuilder text)
    {
        var room = ConsoleRoom.For(state.Lines.Count, MirrorLines);
        var first = room.First(state);
        for (var line = first; line < Math.Min(state.Lines.Count, first + MirrorLines); line++)
            text.Append(state.Lines[line]).Append('\n');
        text.Append(state.Prompt);
    }
}
