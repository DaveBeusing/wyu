using Groundwork.Core;
using WorldsYetUnseen.Interface;

namespace WorldsYetUnseen.Client;

/// <summary>Brings the input of the window to the menus. Codes are numbers of <see cref="InputControl"/>, and places are client pixels.</summary>
internal sealed class MenuEvents
{
    // The window reports a place only with a movement, not with a button.
    private InputPoint _pointer;
    private bool _known;

    /// <summary>True when events were lost or the window lost the focus.</summary>
    internal static bool IsInterrupted(InputSnapshot input) =>
        input.TransitionLoss || input.Events.Any(static entry => entry.Kind == InputEventKind.FocusCleared);

    internal MenuEvent[] Read(InputSnapshot input)
    {
        if (!_known || input.Events.IsEmpty)
            (_pointer, _known) = (input.PointerPosition ?? _pointer, input.PointerPosition is not null);
        if (input.Events.IsEmpty)
            return [];
        var events = new List<MenuEvent>(input.Events.Length);
        var left = WorldConsole.HeldAtStart(input, InputControl.LeftShift);
        var right = WorldConsole.HeldAtStart(input, InputControl.RightShift);
        foreach (var entry in input.Events)
        {
            var down = entry.Kind == InputEventKind.Pressed;
            switch (entry.Kind)
            {
                case InputEventKind.Pressed or InputEventKind.Released when entry.Device == InputDevice.Keyboard:
                    if (entry.Control == InputControl.LeftShift)
                        left = down;
                    else if (entry.Control == InputControl.RightShift)
                        right = down;
                    if (down)
                        events.Add(MenuEvent.Press(Key(entry.Control, left || right), (int)entry.Control));
                    break;
                case InputEventKind.Pressed or InputEventKind.Released when entry.Control == InputControl.PointerPrimary:
                    events.Add(down ? MenuEvent.Down(_pointer.X, _pointer.Y) : MenuEvent.Up(_pointer.X, _pointer.Y));
                    break;
                case InputEventKind.CharacterTyped:
                    events.Add(MenuEvent.Type(entry.Character));
                    break;
                case InputEventKind.PointerMoved:
                    _pointer = entry.Position;
                    events.Add(MenuEvent.Move(_pointer.X, _pointer.Y));
                    break;
                case InputEventKind.WheelScrolled when entry.Control == InputControl.WheelVertical:
                    events.Add(MenuEvent.Wheel(entry.WheelDelta));
                    break;
            }
        }
        return [.. events];
    }

    private static MenuKey Key(InputControl control, bool shift) => control switch
    {
        InputControl.Up => MenuKey.Up,
        InputControl.Down => MenuKey.Down,
        InputControl.Left => MenuKey.Left,
        InputControl.Right => MenuKey.Right,
        InputControl.Enter or InputControl.NumpadEnter => MenuKey.Enter,
        InputControl.Escape => MenuKey.Escape,
        InputControl.Tab => shift ? MenuKey.Previous : MenuKey.Next,
        InputControl.PageUp => MenuKey.PageUp,
        InputControl.PageDown => MenuKey.PageDown,
        InputControl.Home => MenuKey.Home,
        InputControl.End => MenuKey.End,
        InputControl.Backspace => MenuKey.Backspace,
        InputControl.Delete => MenuKey.Delete,
        _ => MenuKey.Other,
    };
}
