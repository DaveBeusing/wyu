using Groundwork.Core;
using static WorldsYetUnseen.Client.MenuInput;

namespace WorldsYetUnseen.Client;

/// <summary>Edits a draft of the keys, one page at a time. The settings decide with Apply or Cancel.</summary>
internal sealed class KeyEditor(KeyBindings keys)
{
    private int _page;
    private int _row;
    private bool _waiting;
    private string? _notice;

    internal KeyBindings Keys { get; private set; } = keys;
    private GameKey[] Actions => [.. KeyBindings.OnPage(KeyBindings.Pages[_page])];

    internal string Caption
    {
        get
        {
            var actions = Actions;
            if (_waiting)
                return $"Keys | Press the new key for \"{KeyBindings.Label(actions[_row - 1])}\" | Now {Keys.Name(actions[_row - 1])} | " +
                    $"{(_notice is null ? "" : $"{_notice} | ")}Esc cancel";
            var labels = new List<string> { $"Page {_page + 1}/{KeyBindings.Pages.Length}: {KeyBindings.Pages[_page]}" };
            labels.AddRange(actions.Select(key => $"{KeyBindings.Label(key)}: {Keys.Name(key)}" +
                (Keys.FindConflict(key) is { } other ? $" (also {KeyBindings.Label(other)})" : "")));
            labels.Add("Standard keys for this page");
            labels.Add("Back");
            labels[_row] = "> " + labels[_row];
            return $"Keys | {string.Join(" | ", labels)} | Left/Right page; Up/Down select; Enter change; Esc back";
        }
    }

    internal static string DescribeConflict(KeyBindings keys, (GameKey First, GameKey Second) conflict) =>
        $"{keys.Name(conflict.First)} is set for \"{KeyBindings.Label(conflict.First)}\" and \"{KeyBindings.Label(conflict.Second)}\". Change one under Keys";

    /// <summary>Returns false when the page closes.</summary>
    internal bool Handle(InputSnapshot input)
    {
        var actions = Actions;
        if (_waiting)
        {
            Assign(input, actions[_row - 1]);
            return true;
        }
        if (Pressed(input, InputControl.Escape))
            return false;
        if (TryNavigate(input, ref _row, actions.Length + 3))
            return true;
        var direction = Pressed(input, InputControl.Left) ? -1 : Pressed(input, InputControl.Right) ? 1 : 0;
        if (direction != 0)
        {
            _page = (_page + KeyBindings.Pages.Length + direction) % KeyBindings.Pages.Length;
            _row = 0;
            return true;
        }
        if (!ConfirmPressed(input))
            return true;
        if (_row == actions.Length + 2)
            return false;
        if (_row == actions.Length + 1)
            Keys = Keys.WithStandard(KeyBindings.Pages[_page]);
        else if (_row != 0)
        {
            _waiting = true;
            _notice = null;
        }
        return true;
    }

    private void Assign(InputSnapshot input, GameKey key)
    {
        if (input.TransitionLoss || input.Events.Any(static e => e.Kind == InputEventKind.FocusCleared))
            return;
        var control = input.Events.FirstOrDefault(static e => e is { Kind: InputEventKind.Pressed, Device: InputDevice.Keyboard }).Control;
        if (control == InputControl.None)
            return;
        if (control != InputControl.Escape)
        {
            _notice = KeyBindings.Refuse(key, control);
            if (_notice is not null)
                return;
            Keys = Keys.With(key, control);
        }
        _waiting = false;
    }
}
