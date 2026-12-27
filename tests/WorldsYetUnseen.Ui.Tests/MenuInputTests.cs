using System.Collections.Immutable;
using Groundwork.Core;

namespace WorldsYetUnseen.Client.Ui.Tests;

internal static class MenuInputTests
{
    internal static void Run()
    {
        foreach (var key in new[] { InputControl.Enter, InputControl.NumpadEnter })
        {
            Require(MenuInput.ConfirmPressed(Keys(key)), "A focused confirmation must be accepted.");
            Require(!MenuInput.ConfirmPressed(Keys(key) with { TransitionLoss = true }),
                "A confirmation with lost transitions must be ignored.");
            var lostFocus = Keys(key) with
            {
                Events = [.. Keys(key).Events,
                    new(InputEventKind.FocusCleared, InputDevice.Keyboard, InputControl.Escape, 2, 0, default, 0)]
            };
            Require(!MenuInput.Pressed(lostFocus, key) && !MenuInput.ConfirmPressed(lostFocus),
                "A confirmation captured with focus loss must be ignored.");
            foreach (var change in new[] { InputControl.Up, InputControl.Down, InputControl.Left, InputControl.Right, InputControl.Escape })
                Require(!MenuInput.ConfirmPressed(Keys(change, key)),
                    $"{change} must consume a simultaneous confirmation.");
        }

        var selected = 0;
        Require(MenuInput.TryNavigate(Keys(InputControl.Up, InputControl.Enter), ref selected, 7) && selected == 6,
            "Up must select the previous option and consume its snapshot.");
        Require(MenuInput.TryNavigate(Keys(InputControl.Down), ref selected, 7) && selected == 0,
            "Down must wrap to the first option.");
        var lostNavigation = Keys(InputControl.Down) with
        {
            Events = [new(InputEventKind.FocusCleared, InputDevice.Keyboard, InputControl.Down, 2, 0, default, 0),
                .. Keys(InputControl.Down).Events]
        };
        Require(!MenuInput.TryNavigate(lostNavigation, ref selected, 7) && selected == 0,
            "Focus loss must preserve the selection.");
        Require(!MenuInput.TryNavigate(Keys(InputControl.Down) with { TransitionLoss = true }, ref selected, 7) && selected == 0,
            "Lost transitions must preserve the selection.");
        Require(!MenuInput.TryNavigate(Keys(InputControl.Enter), ref selected, 7) && selected == 0,
            "Confirmation alone must preserve the selection.");
        Console.WriteLine("PASS: menu input rejects focus loss and confirms only previously rendered selections.");
    }

    private static InputSnapshot Keys(params InputControl[] controls) => new(1,
        controls.Select((control, index) => new InputEvent(InputEventKind.Pressed, InputDevice.Keyboard, control,
            (ulong)index + 1, 0, default, 0)).ToImmutableArray(), controls.ToImmutableArray(), null, false);

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
