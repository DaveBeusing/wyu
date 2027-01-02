using static WorldsYetUnseen.Interface.Tests.Program;

namespace WorldsYetUnseen.Interface.Tests;

internal static class ConsoleTests
{
    private static readonly string[] Help =
    [
        "fov [50..100|reset]  Vertical camera angle (deg)", "stats [on|off]       Diagnostics panel", "render [feature]     Rendering status and controls",
        "time [day|sunset|night|live] Preview the sky and lighting", "fog [auto|on|off]    Terrain fog", "audio [status|test]  Preview and sound check",
        "status               World and settings", "reset                Reset FOV, time and fog", "profile [1–60]       Measure performance",
        "report <command>     Copy or export diagnostics", "Page 1/3 · help 2",
    ];

    internal static IEnumerable<(string Name, ConsoleState State)> Examples()
    {
        yield return ("console-help", new("", 0, 0, Help) { ShowingHelp = true, RequiredRows = Help.Length });
        yield return ("console-output", new("mark copy second-camp", 21, 10, Output(40)) { Scroll = 6, Suggestions = ["mark copy first-camp", "mark copy second-camp"] });
        yield return ("console-long", new(new string('w', 80), 80, 80, [.. Output(12), "> report here", string.Join(' ', Enumerable.Repeat("streaming", 40)), new string('x', 300)])
        {
            CloseKey = "Numpad Enter", Suggestions = [.. Enumerable.Range(1, 30).Select(number => $"preset load summer-evening-{number}")],
        });
        yield return ("console-search", new("tele", 4, 4, Output(9)) { SearchingHistory = true, Hint = "Match: teleport mark " + new string('m', 24) });
    }

    private static string[] Output(int lines) => [.. Enumerable.Range(0, lines).Select(line => line % 5 == 0 ? $"> mark show camp-{line}" : $"X {line * 1234.5:F1} · Y -88.0")];

    internal static void EveryRowCanBeReached()
    {
        foreach (var page in new[] { InterfacePage.Fit(960, 540), InterfacePage.Fit(1920, 1080), InterfacePage.Fit(3840, 2160, 1, 2) })
        foreach (var help in new[] { false, true })
        {
            var state = new ConsoleState("", 0, 0, [.. Enumerable.Range(0, 70).Select(line => $"line {line}")]) { ShowingHelp = help };
            var view = new ConsoleView(new ViewTests.WideMeasure());
            view.Update(state, page);
            Check(Visible(view).Contains(help ? "line 0" : "line 69"), "The console starts at the wrong end");
            Check(view.Room.MaximumScroll > 0 && view.Room.Page is > 1 and < 20, $"No room to scroll: {view.Room}");
            var seen = new HashSet<string>();
            for (var scroll = 0; ; scroll = Math.Min(scroll + view.Room.Page, view.Room.MaximumScroll))
            {
                view.Update(state with { Scroll = scroll }, page);
                seen.UnionWith(Visible(view));
                if (scroll == view.Room.MaximumScroll)
                    break;
            }
            Check(seen.Count == 70, $"Only {seen.Count} lines can be read at {page}");
            view.Update(state with { Scroll = 1000 }, page);
            Check(Visible(view).Contains(help ? "line 69" : "line 0"), "Too much scrolling leaves the text");
        }

        static string[] Visible(ConsoleView view) =>
            [.. view.Marks.ToArray().Where(mark => mark.Kind == MarkKind.Text && mark.Text.StartsWith("line ", StringComparison.Ordinal)).Select(mark => mark.Text)];
    }

    internal static void LongLinesContinueInTheNextRow()
    {
        var words = string.Join(' ', Enumerable.Range(0, 60).Select(number => $"word{number}"));
        // The pair stands across the edge of the first row.
        var solid = new string('x', 79) + "😀" + new string('y', 200);
        var view = new ConsoleView(new ViewTests.WideMeasure());
        view.Update(new("", 0, 0, [words, solid, ""]), InterfacePage.Fit(960, 540));
        var rows = view.Marks.ToArray().Where(mark => mark.Kind == MarkKind.Text && mark.Style.Font == TextFont.Fixed).Select(mark => mark.Text).Where(text => text != "> ").ToArray();
        Check(rows.All(row => row.Length <= 80), "A row is too long");
        var split = Array.FindIndex(rows, row => row.StartsWith('x'));
        Check(string.Join(' ', rows[..split].Select(row => row.Trim())) == words, "Words are lost or broken");
        Check(string.Concat(rows[split..].Select(row => row.Trim())) == solid && rows.All(row => !char.IsHighSurrogate(row[^1])), "Characters are lost or broken");
    }

    internal static void TheCursorAndTheSelectionStayVisible()
    {
        var view = new ConsoleView(new ViewTests.WideMeasure());
        var palette = Palette.Standard;
        foreach (var page in new[] { InterfacePage.Fit(960, 540), InterfacePage.Fit(1920, 1080) })
        foreach (var input in new[] { "", "fov 90", new string('a', 80) })
        for (var cursor = 0; cursor <= input.Length; cursor += Math.Max(1, input.Length / 8))
        for (var anchor = 0; anchor <= input.Length; anchor += Math.Max(1, input.Length / 4))
        {
            view.Update(new(input, cursor, anchor, []), page);
            var marks = view.Marks.ToArray();
            var panel = marks[0].Box;
            Check(marks.All(mark => panel.Contains(mark.Box)), $"The input leaves the panel at {cursor}, {anchor}");
            var selected = string.Concat(marks.Where(mark => mark.Kind == MarkKind.Text && mark.Tone == palette.Ink).Select(mark => mark.Text));
            Check(input[Math.Min(anchor, cursor)..Math.Max(anchor, cursor)].Contains(selected, StringComparison.Ordinal) && selected.Length > 0 == (anchor != cursor), "Wrong selection");
            Check(marks.Count(mark => mark.Kind == MarkKind.Rectangle && mark.Tone == palette.Signal && mark.Border == 0 && mark.Box.Width <= 2) == 1, "No cursor");
        }
    }

    internal static void SuggestionsAreWholeWords()
    {
        var view = new ConsoleView(new ViewTests.WideMeasure());
        var words = Enumerable.Range(0, 40).Select(number => $"preset load {number}").ToArray();
        view.Update(new("p", 1, 1, []) { Suggestions = words }, InterfacePage.Fit(960, 540));
        var hint = view.Marks.ToArray().Last(mark => mark.Kind == MarkKind.Text).Text.Split("  ·  ");
        Check(hint[..^1].SequenceEqual(words.Take(hint.Length - 1)) && hint[^1] == $"+{words.Length - hint.Length + 1}", string.Join('|', hint));
    }

    // The same lines are the fixture of scripts/console-observer/console-ax-observation.test.mjs.
    internal static void TheTextKeepsTheFormOfThePresentPanel()
    {
        var view = new ConsoleView(new ViewTests.WideMeasure());
        var page = InterfacePage.Fit(1920, 1080);
        view.Update(new("audio mu", 8, 8, ["> status", "Seed 12"]), page);
        Check(view.Mirror == "> status\nSeed 12\n> audio mu▏", view.Mirror);
        view.Update(new("audio mu", 5, 0, ["> status"]), page);
        Check(view.Mirror == "> status\n> audio▏ mu", view.Mirror);
        view.Update(new("mu", 2, 2, []) { SearchingHistory = true, Hint = "Match: audio mute" }, page);
        Check(view.Mirror == "History search: mu▏ | Match: audio mute", view.Mirror);

        // Scripts read the same rows in the title of a window.
        var state = new ConsoleState("", 0, 0, ["one", "two", "three", "four"]);
        Check(state.Words(ConsoleRoom.For(4, 2)) == "three | four | > ▏", state.Words(ConsoleRoom.For(4, 2)));
        Check((state with { Scroll = 1 }).Words(ConsoleRoom.For(4, 2)) == "two | three | > ▏", "The words do not scroll");
        Check(state.Words(ConsoleRoom.For(4, 9)) == "one | two | three | four | > ▏", "Rows are missing in a tall console");

        // An old measurement must leave the text, or a script would take it for the new one.
        string[] lines = ["> profile", "Observed FPS: 10", .. Output(30)];
        view.Update(new("", 0, 0, lines), page);
        Check(!view.Mirror.Contains("Observed", StringComparison.Ordinal) && view.Mirror.Contains(lines[^1], StringComparison.Ordinal), "Old results stay in the text");
        view.Update(new("", 0, 0, lines) { Scroll = 1000 }, page);
        Check(view.Mirror.StartsWith(lines[0], StringComparison.Ordinal), "The text does not scroll");
        view.Update(new("", 0, 0, lines) { ShowingHelp = true }, page);
        Check(view.Mirror.StartsWith(lines[0], StringComparison.Ordinal), "Help does not start at its first line");
    }

    internal static void TextFieldsEditWholeCharacters()
    {
        var field = new TextField(8);
        Check(field.Insert("ab😀c") && (field.Cursor, field.Anchor) == (5, 5), "Insert");
        field.Move(false, false);
        field.Move(false, true);
        Check((field.Cursor, field.Selected) == (2, "😀"), $"A pair is one character: {field.Cursor}");
        Check(!field.Insert("1234567") && field.Text == "ab😀c" && field.Selected == "😀", "A long text must change nothing");
        Check(field.Insert("123") && (field.Text, field.Cursor, field.Anchor) == ("ab123c", 5, 5), "Insert over a selection");
        field.SelectAll();
        field.Move(false, false);
        Check((field.Cursor, field.Anchor) == (0, 0), "A selection ends at its edge");
        field.Delete(false);
        Check(field.Text == "ab123c", "Nothing before the first character");
        field.Delete(true);
        Check(field.Text == "b123c" && field.Cursor == 0, "Delete");
        field.MoveToEdge(true, true);
        field.Delete(false);
        Check(field.Text.Length == 0 && field.Cursor == 0, "Delete a selection");
        field.Set("😀");
        field.Delete(false);
        Check(field.Text.Length == 0, "Half a pair stays");
    }
}
