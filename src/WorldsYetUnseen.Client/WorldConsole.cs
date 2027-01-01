using System.Globalization;
using Groundwork.Core;
using WorldsYetUnseen.Interface;

namespace WorldsYetUnseen.Client;

internal sealed record ConsoleCommand(string Name, string Usage, string Description,
    Func<string, string> Execute, params string[] Values)
{
    internal string? Example { get; init; }
    internal string? UsageDetails { get; init; }
    internal Func<string>? CurrentValue { get; init; }
    internal Func<string, IEnumerable<string>>? CompleteValue { get; init; }
}

/// <param name="commands">All commands except help and clear.</param>
/// <param name="keys">Keys of the player.</param>
/// <param name="readClipboard">Text of the clipboard, or null without one or when it has more characters than asked for.</param>
/// <param name="writeClipboard">Returns false when the clipboard is not available.</param>
internal sealed class WorldConsole(ConsoleCommand[] commands, Func<KeyBindings> keys,
    Func<int, string?>? readClipboard = null, Func<string, bool>? writeClipboard = null)
{
    private const int LineLimit = 80;
    private const int PasteLines = 32;
    private const int PasteLimit = PasteLines * (LineLimit + 2);
    private const int HistoryLimit = 32;
    private const int CatalogPageSize = 10;
    private static readonly string[] BuiltIns = ["help", "clear"];
    private readonly List<string> _history = [];
    private readonly Queue<(string Command, string Result)> _output = new();
    private readonly TextField _field = new(LineLimit);
    private readonly Queue<string> _pasted = new();
    private string _draft = "";
    private string? _notice;
    private int _scroll;
    private int _historyOffset;
    private string[]? _completions;
    private int _completionIndex;
    private bool _showHelp = true;
    private int _helpPage;

    private int HelpPages => Math.Max(1, (commands.Length + CatalogPageSize - 1) / CatalogPageSize);
    private string? _searchQuery;
    private int _searchIndex = -1;

    private bool IsOpen { get; set; }
    internal ConsoleState? View { get; private set; }

    // In units of the display scale.
    internal static bool Fits(int width, int height) => width >= 260 && height >= 250;

    // Consume the entire snapshot on open and close so menu and gameplay shortcuts cannot fire.
    internal bool Handle(InputSnapshot input, bool focused, bool fits, ConsoleRoom? room = null)
    {
        if (!fits && IsOpen)
        {
            Close();
            return true;
        }
        if (!fits || !focused || input.TransitionLoss || input.Events.Any(e => e.Kind == InputEventKind.FocusCleared))
            return IsOpen;

        if (keys().Pressed(input, GameKey.Console))
        {
            if (IsOpen)
                Close();
            else
            {
                IsOpen = true;
                View = CreateView();
            }
            return true;
        }

        if (!IsOpen)
            return false;

        room ??= ConsoleRoom.None;
        var leftControl = HeldAtStart(input, InputControl.LeftControl);
        var rightControl = HeldAtStart(input, InputControl.RightControl);
        var leftShift = HeldAtStart(input, InputControl.LeftShift);
        var rightShift = HeldAtStart(input, InputControl.RightShift);
        foreach (var entry in input.Events)
        {
            if (entry.Kind == InputEventKind.FocusCleared)
            {
                leftControl = rightControl = leftShift = rightShift = false;
                continue;
            }
            if (entry.Device != InputDevice.Keyboard)
                continue;
            switch (entry.Control)
            {
                case InputControl.LeftControl:
                    leftControl = entry.Kind == InputEventKind.Pressed;
                    continue;
                case InputControl.RightControl:
                    rightControl = entry.Kind == InputEventKind.Pressed;
                    continue;
                case InputControl.LeftShift:
                    leftShift = entry.Kind == InputEventKind.Pressed;
                    continue;
                case InputControl.RightShift:
                    rightShift = entry.Kind == InputEventKind.Pressed;
                    continue;
            }
            if (entry.Kind != InputEventKind.Pressed)
                continue;

            _notice = null;
            if (entry.Control == InputControl.Escape)
            {
                if (_searchQuery is null && _pasted.Count == 0)
                    Close();
                else
                {
                    if (_searchQuery is null)
                    {
                        _pasted.Clear();
                        _field.Set("");
                    }
                    _searchQuery = null;
                    View = CreateView();
                }
                return true;
            }

            var control = leftControl || rightControl;
            if (entry.Control is InputControl.PageUp or InputControl.PageDown)
            {
                // Help starts at its first line, so there the way back is the other one.
                var older = (entry.Control == InputControl.PageUp) != _showHelp;
                _scroll = Math.Clamp(_scroll + (older ? room.Page : -room.Page), 0, room.MaximumScroll);
                View = CreateView();
            }
            else if (control && entry.Control == InputControl.R)
            {
                SearchHistory();
                View = CreateView();
            }
            else if (_searchQuery is not null)
            {
                if (entry.Control is InputControl.Enter or InputControl.NumpadEnter)
                {
                    AcceptSearchMatch();
                    View = CreateView();
                    return true;
                }
                // A command key such as Ctrl+V types nothing here.
                if (!control && EditSearch(entry.Control))
                    View = CreateView();
            }
            else if (control && entry.Control is >= InputControl.A and <= InputControl.Z)
            {
                _completions = null;
                UseClipboard(entry.Control);
                View = CreateView();
            }
            else if (Edit(entry.Control, leftShift || rightShift))
                View = CreateView();
        }
        return true;
    }

    internal static bool HeldAtStart(InputSnapshot input, InputControl control)
    {
        // HeldControls reflects the end of the capture. The first transition also records
        // whether the modifier was down before a short chord or release in this batch.
        foreach (var entry in input.Events)
        {
            if (entry.Kind == InputEventKind.FocusCleared)
                return false;
            if (entry.Device == InputDevice.Keyboard && entry.Control == control)
                return entry.Kind == InputEventKind.Released;
        }
        return input.HeldControls.Contains(control);
    }

    private void Close()
    {
        _searchQuery = null;
        _notice = null;
        _pasted.Clear();
        _scroll = 0;
        IsOpen = false;
        View = null;
    }

    private void SearchHistory()
    {
        _completions = null;
        if (_searchQuery is null)
        {
            _searchQuery = "";
            _searchIndex = FindSearchMatch(_history.Count - 1);
            return;
        }

        var older = FindSearchMatch(_searchIndex - 1);
        _searchIndex = older >= 0 ? older : FindSearchMatch(_history.Count - 1);
    }

    private bool EditSearch(InputControl control)
    {
        var query = _searchQuery!;
        if (control == InputControl.Backspace && query.Length > 0)
            _searchQuery = query[..^1];
        else if (query.Length < LineLimit && Character(control) is { } character)
            _searchQuery = query + character;
        else
            return false;
        _searchIndex = FindSearchMatch(_history.Count - 1);
        return true;
    }

    private int FindSearchMatch(int start)
    {
        for (var i = start; i >= 0; i--)
        {
            if (_history[i].Contains(_searchQuery!, StringComparison.Ordinal))
                return i;
        }
        return -1;
    }

    private void AcceptSearchMatch()
    {
        if (_searchIndex < 0)
            return;
        _field.Set(_history[_searchIndex]);
        _historyOffset = 0;
        _draft = "";
        _searchQuery = null;
    }

    private bool Edit(InputControl control, bool shift)
    {
        if (control == InputControl.Tab)
        {
            Complete();
            return true;
        }

        _completions = null;
        switch (control)
        {
            case InputControl.Enter or InputControl.NumpadEnter:
                Submit();
                return true;
            case InputControl.Up:
                Recall(1);
                return true;
            case InputControl.Down:
                Recall(-1);
                return true;
            case InputControl.Left or InputControl.Right:
                _field.Move(control == InputControl.Right, shift);
                return true;
            case InputControl.Home or InputControl.End:
                _field.MoveToEdge(control == InputControl.End, shift);
                return true;
            case InputControl.Backspace or InputControl.Delete:
                _field.Delete(control == InputControl.Delete);
                return true;
        }
        return Character(control) is { } character && _field.Insert(character.ToString());
    }

    private void UseClipboard(InputControl control)
    {
        switch (control)
        {
            case InputControl.A:
                _field.SelectAll();
                break;
            case InputControl.C:
                Copy(_field.Selected is { Length: > 0 } selected ? selected
                    : _showHelp ? string.Join('\n', Catalog()) : _output.LastOrDefault().Result ?? "");
                break;
            case InputControl.X when _field.Selected.Length > 0:
                if (Copy(_field.Selected))
                    _field.Insert("");
                break;
            case InputControl.V:
                _notice = Paste();
                break;
        }
    }

    private bool Copy(string text)
    {
        var copied = text.Length > 0 && writeClipboard?.Invoke(text) == true;
        _notice = copied ? "Copied." : text.Length == 0 ? "Nothing to copy." : "Clipboard unavailable.";
        return copied;
    }

    // Several lines wait for Enter one by one. Pasted text never runs a command on its own, and a command that needs
    // time, such as teleport, can finish before the next one. Returns what to tell the player.
    private string? Paste()
    {
        if (readClipboard?.Invoke(PasteLimit) is not { } text)
            return $"No text to paste, or more than {PasteLines} lines.";
        var lines = text.ReplaceLineEndings("\n").Replace('\t', ' ').Split('\n');
        if (lines.Length > 1)
            lines = [.. lines.Select(line => line.Trim()).Where(line => line.Length > 0)];
        if (lines.Length == 0 || lines[0].Length == 0)
            return "The clipboard is empty.";
        if (lines.Length + _pasted.Count > PasteLines)
            return $"Nothing pasted. More than {PasteLines} lines.";
        if (Array.Exists(lines, line => line.Any(char.IsControl)))
            return "Nothing pasted. The text has control characters.";
        if (Array.Exists(lines, line => line.Length > LineLimit) || !_field.Insert(lines[0]))
            return $"Nothing pasted. A line holds {LineLimit} characters.";

        string[] waiting = [.. lines.Skip(1), .. _pasted];
        _pasted.Clear();
        foreach (var line in waiting)
            _pasted.Enqueue(line);
        return null;
    }

    internal static char? Character(InputControl control) => control switch
    {
        >= InputControl.A and <= InputControl.Z => (char)('a' + (control - InputControl.A)),
        >= InputControl.Digit0 and <= InputControl.Digit9 => (char)('0' + (control - InputControl.Digit0)),
        >= InputControl.Numpad0 and <= InputControl.Numpad9 => (char)('0' + (control - InputControl.Numpad0)),
        InputControl.Space => ' ',
        InputControl.Period or InputControl.NumpadDecimal => '.',
        InputControl.Comma => ',',
        InputControl.Minus or InputControl.NumpadSubtract => '-',
        _ => null,
    };

    private void Submit()
    {
        Run();
        if (_pasted.TryDequeue(out var next))
            _field.Set(next);
    }

    private void Run()
    {
        var line = _field.Text.Trim();
        if (line.Length == 0)
            return;

        if (_history.Count == 0 || _history[^1] != line)
            _history.Add(line);
        if (_history.Count > HistoryLimit)
            _history.RemoveAt(0);
        _historyOffset = 0;
        _draft = "";
        _scroll = 0;
        _field.Set("");

        var (name, value) = Split(line);
        var page = 1;
        if (name == "help" && (value.Length == 0 || int.TryParse(value, NumberStyles.None,
            CultureInfo.InvariantCulture, out page) && page >= 1 && page <= HelpPages))
        {
            _helpPage = page - 1;
            _showHelp = true;
            return;
        }

        _showHelp = false;
        if (line == "clear")
        {
            _output.Clear();
            return;
        }

        var command = Find(name);
        var result = name switch
        {
            "help" => Describe(value),
            "clear" => "Usage: clear",
            _ => command?.Execute(value) ?? $"Unknown command: {name}. Type help.",
        };
        AppendOutput(line, result);
    }

    internal void Report(string command, string result)
    {
        _showHelp = false;
        _scroll = 0;
        AppendOutput(command, result);
        if (IsOpen)
            View = CreateView();
    }

    private void AppendOutput(string command, string result)
    {
        if (_output.Count == 8)
            _output.Dequeue();
        _output.Enqueue((command, result));
    }

    private string Describe(string name)
    {
        if (name == "help")
            return "Usage: help [command|page]\nList commands or show details.\nExample: help fov";
        if (name == "clear")
            return "Usage: clear\nClear console output.";
        if (Find(name) is not { } command)
            return $"Unknown command: {name}. Type help.";

        var lines = new List<string> { $"Usage: {command.Usage}", command.Description };
        if (command.CurrentValue is { } read)
            lines.Add(read());
        if (command.UsageDetails is { } details)
            lines.Add(details);
        if (command.Example is { } example)
            lines.Add($"Example: {example}");
        return string.Join('\n', lines);
    }

    private IEnumerable<string> CommandNames() => BuiltIns.Concat(commands.Select(command => command.Name));

    private void Recall(int direction)
    {
        if (_historyOffset == 0)
            _draft = _field.Text;
        _historyOffset = Math.Clamp(_historyOffset + direction, 0, _history.Count);
        _field.Set(_historyOffset == 0 ? _draft : _history[^_historyOffset]);
    }

    private void Complete()
    {
        if (_completions is null)
        {
            _completions = Matches();
            _completionIndex = -1;
        }
        if (_completions.Length == 0)
            return;
        _completionIndex = (_completionIndex + 1) % _completions.Length;
        _field.Set(_completions[_completionIndex]);
        if (_completions.Length == 1)
            _completions = null;
    }

    private string[] Matches()
    {
        var line = _field.Text.TrimStart();
        var (name, value) = Split(line);
        if (!line.Contains(' '))
            return CommandNames().Where(candidate => candidate.StartsWith(name, StringComparison.Ordinal))
                .Select(candidate => candidate + (candidate == "help" || Find(candidate)?.Values.Length > 0 ? " " : "")).ToArray();
        var command = Find(name);
        var values = name == "help" ? CommandNames().Concat(Enumerable.Range(1, HelpPages)
            .Select(page => page.ToString(CultureInfo.InvariantCulture)))
            : command?.CompleteValue?.Invoke(line[(name.Length + 1)..].TrimStart()) ?? command?.Values ?? [];
        return values.Where(candidate => candidate.StartsWith(value, StringComparison.Ordinal))
            .Select(candidate => $"{name} {candidate}")
            .Where(candidate => candidate.Length <= LineLimit).ToArray();
    }

    private ConsoleState CreateView()
    {
        var lines = _showHelp
            ? Catalog()
            : _output.SelectMany(entry => entry.Result.Split('\n').Prepend($"> {entry.Command}")).ToArray();
        var requiredRows = _showHelp ? lines.Length
            : _output.LastOrDefault().Result is { } result ? 2 + result.Count(character => character == '\n') : 0;

        ConsoleState state = _searchQuery is { } query
            ? new(query, query.Length, query.Length, lines)
            {
                SearchingHistory = true,
                Hint = _searchIndex < 0 ? "No history match." : $"Match: {_history[_searchIndex]}",
            }
            : new(_field.Text, _field.Cursor, _field.Anchor, lines)
            {
                Hint = _notice ?? (_pasted.Count == 0 ? null : $"{_pasted.Count} more pasted · Enter runs this line · Esc drops all"),
                Suggestions = _field.Text.Length == 0 ? [] : [.. (_completions ?? Matches()).Select(match => match.TrimEnd())],
            };
        return state with
        {
            ShowingHelp = _showHelp, Scroll = _scroll, RequiredRows = requiredRows, CloseKey = keys().Name(GameKey.Console),
        };
    }

    private string[] Catalog()
    {
        var rows = commands.Skip(_helpPage * CatalogPageSize).Take(CatalogPageSize)
            .Select(command => $"{command.Usage,-20} {command.Description}");
        if (HelpPages > 1)
            rows = rows.Append(FormattableString.Invariant($"Page {_helpPage + 1}/{HelpPages} · help {(_helpPage + 1) % HelpPages + 1}"));
        return rows.ToArray();
    }

    private ConsoleCommand? Find(string name) => Array.Find(commands, command => command.Name == name);

    private static (string Name, string Value) Split(string line)
    {
        var separator = line.IndexOf(' ');
        return separator < 0 ? (line, "") : (line[..separator], line[(separator + 1)..].Trim());
    }
}
