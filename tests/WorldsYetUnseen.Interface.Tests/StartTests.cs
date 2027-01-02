using System.Text;
using static WorldsYetUnseen.Interface.Tests.Program;

namespace WorldsYetUnseen.Interface.Tests;

internal static class StartTests
{
    private static readonly InterfacePage Wide = InterfacePage.Fit(1920, 1080), Compact = InterfacePage.Fit(960, 540), Large = InterfacePage.Fit(3840, 2160, 2, 2);

    internal static void ContinueComesFirstWhenThereIsASave()
    {
        Check(new Menu().Show(StartPages.StartPage(new()), Wide).Focused?.Id == StartPages.NewWorld, "Without a save a new world is first");
        var menu = new Menu();
        Check(menu.Show(StartPages.StartPage(new() { Last = new("Summit Sea", "now") }), Wide).Focused is MenuButton { Id: StartPages.Continue, Value: "now" }, "Continue is first");
        Check(menu.Handle([MenuEvent.Press(MenuKey.Escape)]).Count == 0, "Escape never leaves the game");
        foreach (var room in new[] { Wide, Compact, Large })
        {
            var layout = new MenuLayout(menu.Show(StartPages.StartPage(new()), room).Page, room, 0);
            Check(layout.Find(layout.Back.Left + 5, layout.Back.Top + 5, false) == default, "There is no way back to click");
        }
        Check(!Mirror(StartPages.StartPage(new())).Contains("Esc", StringComparison.Ordinal), "No hint for a key that does nothing");
    }

    internal static void ActionsBelongToTheSelectedWorld()
    {
        foreach (var room in new[] { Wide, Compact, Large })
        {
            var worlds = StartSpecimen.Worlds(60);
            var menu = new Menu();
            var state = menu.Show(StartSpecimen.List(worlds), room);
            for (var step = 0; step < 44; step++)
            {
                menu.Handle([MenuEvent.Press(MenuKey.Down)]);
                state = menu.Show(StartSpecimen.List(worlds, step + 1), room);
            }
            Check(StartPages.WorldOf(state.Selected?.Id) == worlds[44].Id, "The host learns the selected world");
            menu.Handle([MenuEvent.Press(MenuKey.Next)]);
            state = menu.Show(state.Page, room);
            Check(state.Region == MenuRegion.Actions && StartPages.WorldOf(state.Selected?.Id) == worlds[44].Id, "An action does not change the world");

            // Delete by its key: the question names the world and starts on the safe answer.
            menu.Handle([MenuEvent.Press(MenuKey.Delete, 3)]);
            state = menu.Show(state.Page, room);
            Check(state.Asking is MenuButton { Question: { } question } && question.Text.Contains(worlds[44].Title, StringComparison.Ordinal) && !state.OnConfirm, "The question names the world");
            Check(menu.Handle([MenuEvent.Press(MenuKey.Enter)]).Count == 0, "The safe answer keeps the world");
            menu.Show(state.Page, room);
            menu.Handle([MenuEvent.Press(MenuKey.Delete, 3)]);
            menu.Show(state.Page, room);
            menu.Handle([MenuEvent.Press(MenuKey.Right)]);
            menu.Show(state.Page, room);
            Check(menu.Handle([MenuEvent.Press(MenuKey.Enter)]) is [{ Kind: MenuRequestKind.Activate, Id: StartPages.Delete }], "Delete");

            // The next world takes the place of the deleted one.
            ValueList<WorldEntry> left = [.. worlds.Where((_, index) => index != 44)];
            Check(StartPages.WorldOf(menu.Show(StartSpecimen.List(left, 44), room).Selected?.Id) == worlds[45].Id, "The neighbor is selected");
            menu.Select(StartPages.RowOf(worlds[3].Id));
            state = menu.Show(StartSpecimen.List(left, 3), room);
            Check(state.Focused?.Id == StartPages.RowOf(worlds[3].Id) && state.First <= 3, "The host can select a new copy");
        }
    }

    internal static void WithoutAWorldTheActionsSayWhy()
    {
        foreach (var page in new[] { StartSpecimen.List([]), StartSpecimen.List(StartSpecimen.Worlds(2), selected: 2, more: true) })
            foreach (var action in page.Actions.Where(action => action.Id is StartPages.Rename or StartPages.Copy or StartPages.Delete))
                Check(action.Unavailable is not null, $"{action.Id} needs a world");
        Check(new Menu().Show(StartSpecimen.List([]), Wide).Focused?.Id == StartPages.NewWorld, "An empty list leads to a new world");
    }

    internal static void EveryWorldSaysWhatIsWrong()
    {
        var mirrors = StartSpecimen.Pages().ToDictionary(entry => entry.Name, entry => Mirror(entry.Page, entry.Row));
        Check(mirrors["worlds-newer"].Contains("This version cannot read the world. Its files are kept.", StringComparison.Ordinal), "Newer");
        Check(mirrors["worlds-damaged"].Contains("The save is damaged. Its files are kept.", StringComparison.Ordinal) && mirrors["worlds-damaged"].Contains("Newer autosave", StringComparison.Ordinal), "Damaged");
        Check(mirrors["worlds-readonly"].Contains("not save", StringComparison.Ordinal), "Read-only");
        Check(mirrors["worlds-unsaved"].Contains("> World 21234567", StringComparison.Ordinal), "A world without a name has one in the list");
        Check(mirrors["worlds-notice"].Contains("could not be saved", StringComparison.Ordinal), "Notice");
        Check(mirrors["worlds-many"].Contains("30 of 61", StringComparison.Ordinal), "Place in the list");
        // They still open, because their autosave or a retry may help.
        foreach (var page in StartSpecimen.Pages().Where(entry => entry.Name.StartsWith("worlds-", StringComparison.Ordinal)))
            Check(page.Page.Items.All(item => item.Unavailable is null), page.Name);
    }

    internal static void NewWorldsRefuseWrongSeedsAndNames()
    {
        var page = StartPages.NewWorldPage(new(StartSpecimen.Kinds, 0));
        var (name, seed) = ((MenuTextField)page.Items[1], (MenuTextField)page.Items[2]);
        foreach (var (character, allowed) in new[] { ('a', true), ('Ö', true), ('-', true), (' ', true), ('"', false), ('\n', false), ('|', false) })
            Check(name.Accepts!(new(character)) == allowed, $"Name: {character}");
        Check(!name.Accepts!(Rune.GetRuneAt("😀", 0)) && !name.Accepts(Rune.GetRuneAt("𝐀", 0)) && seed.Accepts!(new('7')) && !seed.Accepts(new('٣')), "Characters that the files refuse");
        Check(Ready("") && Ready("0") && Ready("18446744073709551615") && !Ready("18446744073709551616"), "Seeds");
        var caves = StartPages.NewWorldPage(new(StartSpecimen.Kinds, 2) { Seed = "99999999999999999999" });
        Check(caves.Items[2] is MenuTextField { Text: "4217", Unavailable: not null, Error: null } && caves.Actions[1].Unavailable is null, "A kind with one seed");
        Check(page.Equals(StartPages.NewWorldPage(new(StartSpecimen.Kinds, 0))), "Equal states give equal pages");

        static bool Ready(string seed) => StartPages.NewWorldPage(new(StartSpecimen.Kinds, 0) { Seed = seed }) is var page &&
            page.Actions[1].Unavailable is null == page.Items[2].Error is null && page.Actions[1].Unavailable is null;
    }

    internal static void RenamingStartsInTheField()
    {
        var page = StartPages.RenamePage("World 01234567", "Ab");
        var menu = new Menu();
        menu.Show(page, Wide);
        menu.Type("unknown");
        Check(!menu.WantsText, "An unknown field opens");
        menu.Type(StartPages.Name);
        Check(menu.Show(page, Wide) is { Mode: MenuMode.Edit, Draft: "Ab", Caret: 2, IsMarked: true } && menu.WantsText, "The field is not open");
        menu.Handle([MenuEvent.Type(new('c'))]);
        menu.Show(page, Wide);
        var requests = menu.Handle([MenuEvent.Press(MenuKey.Enter)]);
        Check(requests is [{ Kind: MenuRequestKind.Type, Id: StartPages.Name, Text: "c" }] && !menu.WantsText, "The name is lost");
    }

    internal static void LoadingInventsNoProgress()
    {
        var unknown = Draw(new("Summit Sea", "Starting the graphics"));
        Check(!unknown.Mirror.Contains(" of ", StringComparison.Ordinal) && unknown.Marks.ToArray().Count(mark => mark.Kind == MarkKind.Rectangle) == 1, "No bar without a count");
        var wrong = Draw(new("Summit Sea", "Shaping the ground") { Ready = 50, Total = 40 });
        Check(wrong.Mirror.EndsWith("40 of 40", StringComparison.Ordinal), wrong.Mirror);
        Check(unknown.Marks[0] is { Box: { Left: 0, Top: 0 } box, Tone.Alpha: 255 } && box.Right == Wide.Width && box.Bottom == Wide.Height, "Nothing shines through");

        static LoadingView Draw(LoadingState state)
        {
            var view = new LoadingView(new ViewTests.WideMeasure());
            view.Update(state, Wide);
            return view;
        }
    }

    internal static void NoExplanationIsCutOff()
    {
        foreach (var room in new[] { Wide, Compact, Large })
        foreach (var (name, page, row) in StartSpecimen.Pages().Concat(SettingsSpecimen.Pages()))
        {
            // The world of the longest entry may lose its last words, the reasons may not.
            Whole(name, page, row, room);
            // A short message about something else leaves the reason in view.
            Whole(name, page with { Notice = "World copied." }, row, room);
        }

        static void Whole(string name, MenuPage page, string? row, InterfacePage room)
        {
            var state = StartSpecimen.Show(page, row, room);
            var measure = new ViewTests.WideMeasure();
            var view = new MenuView(measure);
            view.Update(state, room);
            foreach (var text in new[] { page.Notice, state.Focused?.Error ?? state.Focused?.Unavailable })
            {
                if (text is null or "")
                    continue;
                var mark = view.Marks.ToArray().FirstOrDefault(mark => mark.Text == text);
                Check(mark.Text is not null, $"{name} at {room.Width} x {room.Height} does not show: {text}");
                var whole = measure.Measure(text, mark.Style with { MaximumLines = 0 }, mark.Box.Width).Height;
                Check(whole <= mark.Style.MaximumLines * mark.Style.Size * 1.2f + 0.1f, $"{name} at {room.Width} x {room.Height}: {text}");
            }
        }
    }

    internal static void AClickSelectsAWorldBeforeAnotherOpensIt()
    {
        foreach (var room in new[] { Wide, Compact, Large })
        {
            var (menu, page) = (new Menu(), StartSpecimen.List(StartSpecimen.Worlds(4)));
            var state = menu.Show(page, room);
            Check(Click(menu, page, room, 2).Count == 0, "The first click opens nothing");
            state = menu.Show(page, room);
            Check(state.Row == 2, "The first click selects");
            Check(Click(menu, page, room, 2) is [{ Kind: MenuRequestKind.Activate } opened] && opened.Id == page.Items[2].Id, "Another click opens");
            menu.Show(page, room);
            // The selected world stays selected while an action has the focus, so one click is enough there.
            menu.Handle([MenuEvent.Press(MenuKey.Next)]);
            menu.Show(page, room);
            Check(Click(menu, page, room, 2).Count == 1, "The marked world opens at once");
            menu.Show(page, room);
            menu.Handle([MenuEvent.Press(MenuKey.Down)]);
            menu.Show(page, room);
            Check(menu.Handle([MenuEvent.Press(MenuKey.Enter)]).Count == 1, "Enter opens the focused row at once");
        }

        static IReadOnlyList<MenuRequest> Click(Menu menu, MenuPage page, InterfacePage room, int index)
        {
            var box = new MenuLayout(page, room, 0).Item(index);
            var (x, y) = ((box.Left + 20) * room.Scale, (box.Top + 10) * room.Scale);
            return menu.Handle([MenuEvent.Down(x, y), MenuEvent.Up(x, y)]);
        }
    }

    private static string Mirror(MenuPage page, string? row = null)
    {
        var view = new MenuView(new ViewTests.WideMeasure());
        view.Update(StartSpecimen.Show(page, row, Wide), Wide);
        return view.Mirror;
    }
}
