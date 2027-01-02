namespace WorldsYetUnseen.Interface;

/// <summary>What the console shows. A new state needs a new list of lines, because lists compare by reference.</summary>
/// <param name="Input">The line under edit, or the words of the history search.</param>
/// <param name="Cursor">Place of the cursor in the input.</param>
/// <param name="Anchor">The other end of the selection, or the cursor without one.</param>
/// <param name="Lines">Output or help, without line feeds.</param>
public sealed record ConsoleState(string Input, int Cursor, int Anchor, IReadOnlyList<string> Lines)
{
    private const char Caret = '▏';

    /// <summary>A message about the input. It takes the place of the suggestions.</summary>
    public string? Hint { get; init; }

    public IReadOnlyList<string> Suggestions { get; init; } = [];

    /// <summary>Help starts at its first line, and output ends at its last one.</summary>
    public bool ShowingHelp { get; init; }

    public bool SearchingHistory { get; init; }

    /// <summary>Rows away from that start or end. See <see cref="ConsoleRoom"/>.</summary>
    public int Scroll { get; init; }

    /// <summary>Lines of the last result with its command, so a small panel can make room for them.</summary>
    public int RequiredRows { get; init; }

    public string CloseKey { get; init; } = "F3";

    /// <summary>The line below the input in words.</summary>
    public string HintText => Hint ?? (Suggestions.Count == 0 ? "help [cmd] · clear" : string.Join("  ·  ", Suggestions));

    /// <summary>The visible rows and the input. Test scripts read this form.</summary>
    public string Words(ConsoleRoom room)
    {
        ArgumentNullException.ThrowIfNull(room);
        var visible = Lines.Count - room.MaximumScroll;
        return $"{string.Join(" | ", Lines.Skip(room.First(this)).Take(visible))} | {Prompt}";
    }

    /// <summary>Input with its cursor. Test scripts look for this form.</summary>
    public string Prompt
    {
        get
        {
            var input = Input.Insert(Cursor, Caret.ToString());
            return SearchingHistory ? $"History search: {input} | {HintText}" : $"> {input}";
        }
    }
}

/// <summary>How far the console can scroll. The one who draws it knows, and the one who reads the keys needs it.</summary>
/// <param name="Page">Rows that one key press moves.</param>
/// <param name="MaximumScroll">Rows that do not fit at the same time.</param>
public sealed record ConsoleRoom(int Page, int MaximumScroll)
{
    public static ConsoleRoom None { get; } = new(1, 0);

    public static ConsoleRoom For(int rows, int visible) => new(Math.Max(1, visible - 1), Math.Max(0, rows - visible));

    /// <summary>The first visible row.</summary>
    public int First(ConsoleState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var scroll = Math.Clamp(state.Scroll, 0, MaximumScroll);
        return state.ShowingHelp ? scroll : MaximumScroll - scroll;
    }
}
