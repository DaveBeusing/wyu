using System.Runtime.InteropServices;
using Groundwork.Core;

namespace WorldsYetUnseen.Client;

/// <summary>Reads and names the keys that the player chose.</summary>
internal static partial class KeyInput
{
    private const uint ToCharacter = 2;

    internal static bool Pressed(this KeyBindings keys, InputSnapshot input, GameKey key) =>
        !input.TransitionLoss && keys[key] is var bound and not InputControl.None && input.Events.Any(e =>
            e is { Kind: InputEventKind.Pressed, Device: InputDevice.Keyboard } && KeyBindings.Unify(e.Control) == bound);

    internal static bool Held(this KeyBindings keys, InputSnapshot input, GameKey key) =>
        keys[key] is var bound and not InputControl.None && input.HeldControls.Any(control => KeyBindings.Unify(control) == bound);

    internal static int Axis(this KeyBindings keys, InputSnapshot input, GameKey positive, GameKey negative) =>
        (keys.Held(input, positive) ? 1 : 0) - (keys.Held(input, negative) ? 1 : 0);

    /// <summary>The key as the keyboard shows it.</summary>
    internal static string Name(this KeyBindings keys, GameKey key) => Name(keys[key]);

    /// <summary>"WASD" for four letters, otherwise the names one by one.</summary>
    internal static string MoveNames(this KeyBindings keys)
    {
        string[] names = [keys.Name(GameKey.MoveForward), keys.Name(GameKey.MoveLeft), keys.Name(GameKey.MoveBack), keys.Name(GameKey.MoveRight)];
        return string.Join(names.All(static name => name.Length == 1) ? "" : "/", names);
    }

    internal static string Name(InputControl control) => control switch
    {
        InputControl.None => "(no key)",
        >= InputControl.Digit0 and <= InputControl.Digit9 => ((int)(control - InputControl.Digit0)).ToString(System.Globalization.CultureInfo.InvariantCulture),
        >= InputControl.Numpad0 and <= InputControl.Numpad9 => $"Num {control - InputControl.Numpad0}",
        InputControl.NumpadAdd => "Num +",
        InputControl.NumpadSubtract => "Num -",
        InputControl.NumpadMultiply => "Num *",
        InputControl.NumpadDivide => "Num /",
        InputControl.NumpadDecimal => "Num .",
        InputControl.LeftShift or InputControl.RightShift => "Shift",
        InputControl.LeftControl or InputControl.RightControl => "Ctrl",
        InputControl.PageUp => "Page Up",
        InputControl.PageDown => "Page Down",
        // This key changes amounts by default. It types "=" on a US keyboard and "+" with Shift.
        InputControl.Equals => "+",
        _ => LayoutName(control) ?? control.ToString(),
    };

    // These keys carry other characters on other layouts: the US semicolon is "Ö" or "Ü" elsewhere.
    private static string? LayoutName(InputControl control)
    {
        var (key, standard) = control switch
        {
            InputControl.Semicolon => (0xBAu, ';'),
            InputControl.Comma => (0xBCu, ','),
            InputControl.Minus => (0xBDu, '-'),
            InputControl.Period => (0xBEu, '.'),
            InputControl.Slash => (0xBFu, '/'),
            InputControl.Grave => (0xC0u, '`'),
            InputControl.LeftBracket => (0xDBu, '['),
            InputControl.Backslash => (0xDCu, '\\'),
            InputControl.RightBracket => (0xDDu, ']'),
            InputControl.Apostrophe => (0xDEu, '\''),
            _ => default,
        };
        if (key == 0)
            return null;
        // The top bit marks a dead key such as "^".
        var character = OperatingSystem.IsWindows() ? (char)(MapVirtualKey(key, ToCharacter) & 0xFFFF) : standard;
        return (character <= ' ' ? standard : char.ToUpperInvariant(character)).ToString();
    }

    [LibraryImport("user32.dll", EntryPoint = "MapVirtualKeyW")]
    private static partial uint MapVirtualKey(uint code, uint type);
}
