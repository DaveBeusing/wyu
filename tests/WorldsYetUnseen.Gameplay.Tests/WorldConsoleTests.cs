using System.Collections.Immutable;
using Groundwork.Core;
using WorldsYetUnseen.Client;
using WorldsYetUnseen.Interface;

namespace WorldsYetUnseen.Gameplay.Tests;

/// <summary>The console with the key events of the engine.</summary>
internal static class WorldConsoleTests
{
    private sealed class Session
    {
        internal readonly List<string> Runs = [];
        internal readonly WorldConsole Console;
        internal string? Clipboard;
        internal ConsoleRoom Room = ConsoleRoom.None;

        internal Session()
        {
            Console = new([new("fov", "fov <angle>", "Angle", Run("fov"), "reset"), new("fog", "fog <on|off>", "Fog", Run("fog"), "on", "off")],
                static () => KeyBindings.Standard, limit => Clipboard?.Length <= limit ? Clipboard : null,
                text => { Clipboard = text; return true; });
            Press(InputControl.F3);

            Func<string, string> Run(string name) => value =>
            {
                Runs.Add($"{name} {value}".Trim());
                return $"{name} done\n{value}";
            };
        }

        internal ConsoleState View => Console.View!;

        internal void Press(params InputControl[] controls) => Send(controls, []);

        internal void Chord(InputControl held, params InputControl[] controls) => Send(controls, [held]);

        internal void Paste(string? text)
        {
            Clipboard = text;
            Chord(InputControl.LeftControl, InputControl.V);
        }

        private void Send(InputControl[] controls, ImmutableArray<InputControl> held) =>
            Check(Console.Handle(new(1, [.. controls.Select((control, index) => new InputEvent(InputEventKind.Pressed, InputDevice.Keyboard, control, (ulong)index + 1, 0, default, 0))],
                held, null, false), focused: true, fits: true, Room), "The console does not consume its keys");
    }

    internal static void KeysEditCompleteAndRecall()
    {
        var session = new Session();
        Check(session.View is { ShowingHelp: true, CloseKey: "F3", Lines.Count: 2 }, "The console opens with help");
        session.Press(InputControl.F);
        Check(session.View.Suggestions.SequenceEqual(["fov", "fog"]), "Suggestions");
        session.Press(InputControl.Tab, InputControl.Tab, InputControl.O, InputControl.N, InputControl.Enter);
        Check(session.Runs.SequenceEqual(["fog on"]) && session.View.Lines.SequenceEqual(["> fog on", "fog done", "on"]) && session.View.RequiredRows == 3, "Completion");
        session.Press(InputControl.Up, InputControl.Home, InputControl.Delete, InputControl.X, InputControl.End, InputControl.Backspace, InputControl.Left);
        Check(session.View.Prompt == "> xog ▏o", session.View.Prompt);
        session.Press(InputControl.Down);
        session.Chord(InputControl.RightControl, InputControl.R);
        session.Press(InputControl.O, InputControl.G);
        session.Chord(InputControl.LeftControl, InputControl.V, InputControl.A);
        Check(session.View.Prompt == "History search: og▏ | Match: fog on", session.View.Prompt);
        session.Press(InputControl.Enter);
        Check(session.View is { SearchingHistory: false, Input: "fog on" }, "The match is not taken");
        session.Press(InputControl.Escape);
        Check(session.Console.View is null, "Escape closes");
    }

    internal static void SelectionsAreCopiedCutAndReplaced()
    {
        var session = new Session();
        session.Press(InputControl.F, InputControl.O, InputControl.V, InputControl.Space, InputControl.Digit9, InputControl.Digit0);
        session.Chord(InputControl.LeftShift, InputControl.Left, InputControl.Left);
        Check((session.View.Cursor, session.View.Anchor) == (4, 6), "Shift selects");
        session.Chord(InputControl.LeftControl, InputControl.C);
        Check(session.Clipboard == "90" && session.View is { Hint: "Copied.", Input: "fov 90" }, "Copy");
        session.Press(InputControl.Digit7);
        Check(session.View is { Input: "fov 7", Hint: null }, "Typing replaces the selection");
        session.Chord(InputControl.LeftControl, InputControl.A, InputControl.X);
        Check(session.Clipboard == "fov 7" && session.View.Input.Length == 0, "Cut");
        session.Chord(InputControl.LeftControl, InputControl.V);
        session.Press(InputControl.Enter);
        Check(session.Runs.SequenceEqual(["fov 7"]), "Paste one line");
        session.Chord(InputControl.LeftControl, InputControl.C);
        Check(session.Clipboard == "fov done\n7", "Without a selection the last result is copied");
        session.Chord(InputControl.LeftControl, InputControl.F);
        Check(session.View.Input.Length == 0, "Ctrl types no letter");
    }

    internal static void PastedLinesWaitForEnter()
    {
        var session = new Session();
        session.Paste("fov 60\r\n\r\n  fog off \nfov reset\n");
        Check(session.Runs.Count == 0 && session.View.Input == "fov 60" && session.View.Hint!.StartsWith("2 more", StringComparison.Ordinal), "Nothing runs on its own");
        session.Press(InputControl.Enter);
        Check(session.Runs.SequenceEqual(["fov 60"]) && session.View.Input == "fog off", "The next line comes");
        session.Press(InputControl.Enter, InputControl.Enter, InputControl.Enter);
        Check(session.Runs.SequenceEqual(["fov 60", "fog off", "fov reset"]) && session.View is { Input: "", Hint: null }, "All lines in order");

        session.Paste("fov 60\nfog off");
        session.Press(InputControl.Escape);
        Check(session.Console.View is { Input: "", Hint: null }, "Escape drops the lines and keeps the console");
        session.Press(InputControl.Enter);
        Check(session.Runs.Count == 3, "A dropped line runs");
    }

    internal static void UnsuitableTextIsRefusedWhole()
    {
        var session = new Session();
        session.Press(InputControl.F);
        foreach (var text in new[] { null, "", "\n\n", "fov\n" + new string('a', 81), new string('a', 80), "a\0b", string.Concat(Enumerable.Repeat("fov\n", 33)), new string('a', 5000) })
        {
            session.Paste(text);
            Check(session.View.Input == "f" && session.View.Hint is { Length: > 0 }, $"Accepted {text?.Length}: {session.View.Input}");
            session.Press(InputControl.Left, InputControl.Right);
            Check(session.View.Hint is null, "The message stays");
        }
        session.Press(InputControl.Backspace);
        session.Paste(string.Join('\n', Enumerable.Repeat(new string('a', 80), 32)));
        Check(session.View.Input.Length == 80 && session.View.Hint!.StartsWith("31 more", StringComparison.Ordinal), "The largest text is refused");
    }

    internal static void PagesScrollWithinTheText()
    {
        var session = new Session { Room = new(4, 10) };
        // Help starts at the top, output at the bottom.
        session.Press(InputControl.PageUp);
        Check(session.View is { ShowingHelp: true, Scroll: 0 }, "Above the help");
        session.Press(InputControl.PageDown);
        Check(session.View.Scroll == 4, "Help scrolls down");
        session.Paste("fov 60");
        session.Press(InputControl.Enter);
        Check(session.View is { ShowingHelp: false, Scroll: 0 }, "A result is visible at once");
        session.Press(InputControl.PageUp, InputControl.PageUp, InputControl.PageUp, InputControl.PageUp);
        Check(session.View.Scroll == 10, "Beyond the first row");
        session.Press(InputControl.PageDown);
        Check(session.View.Scroll == 6, "The first key back does nothing");
        session.Press(InputControl.F3, InputControl.F3);
        session.Press(InputControl.F3);
        Check(session.View.Scroll == 0, "The console opens at an old place");
        session.Press(InputControl.PageUp);
        session.Console.Report("profile", "done");
        Check(session.View.Scroll == 0, "A report is hidden");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
