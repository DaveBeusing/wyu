using Groundwork.Core;
using WorldsYetUnseen.Interface;

namespace WorldsYetUnseen.Client;

/// <summary>Turns the keys of the game into the input of a menu.</summary>
internal static class MenuKeys
{
    /// <summary>Every key press in order. The code of a key is its <see cref="InputControl"/>, the same for both sides of Shift and Ctrl.</summary>
    internal static MenuEvent[] Read(InputSnapshot input)
    {
        var back = input.HeldControls.Any(static control => control is InputControl.LeftShift or InputControl.RightShift);
        return [.. input.Events.Where(static entry => entry is { Kind: InputEventKind.Pressed, Device: InputDevice.Keyboard })
            .Select(entry => MenuEvent.Press(Key(entry.Control, back), (int)KeyBindings.Unify(entry.Control)))];
    }

    private static MenuKey Key(InputControl control, bool back) => control switch
    {
        InputControl.Up => MenuKey.Up,
        InputControl.Down => MenuKey.Down,
        InputControl.Left => MenuKey.Left,
        InputControl.Right => MenuKey.Right,
        InputControl.Enter or InputControl.NumpadEnter => MenuKey.Enter,
        InputControl.Escape => MenuKey.Escape,
        InputControl.Tab => back ? MenuKey.Previous : MenuKey.Next,
        InputControl.PageUp => MenuKey.PageUp,
        InputControl.PageDown => MenuKey.PageDown,
        InputControl.Home => MenuKey.Home,
        InputControl.End => MenuKey.End,
        InputControl.Backspace => MenuKey.Backspace,
        InputControl.Delete => MenuKey.Delete,
        _ => MenuKey.Other,
    };
}
