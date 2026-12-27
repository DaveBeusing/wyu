using Groundwork.Core;

namespace WorldsYetUnseen.Client;

internal static class MenuInput
{
    internal static bool Pressed(InputSnapshot input, InputControl control) =>
        !input.TransitionLoss && !input.Events.Any(static e => e.Kind == InputEventKind.FocusCleared) &&
        input.Events.Any(e => e is { Kind: InputEventKind.Pressed, Device: InputDevice.Keyboard } && e.Control == control);

    // Let navigation and value edits render before a later confirmation can act on them.
    internal static bool ConfirmPressed(InputSnapshot input) =>
        !Pressed(input, InputControl.Escape) &&
        !Pressed(input, InputControl.Up) && !Pressed(input, InputControl.Down) &&
        !Pressed(input, InputControl.Left) && !Pressed(input, InputControl.Right) &&
        (Pressed(input, InputControl.Enter) || Pressed(input, InputControl.NumpadEnter));

    internal static bool TryNavigate(InputSnapshot input, ref int selected, int count)
    {
        var direction = Pressed(input, InputControl.Up) ? -1 : Pressed(input, InputControl.Down) ? 1 : 0;
        if (direction == 0)
            return false;
        selected = (selected + count + direction) % count;
        return true;
    }
}
