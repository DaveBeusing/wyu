using System.Text;
using static WorldsYetUnseen.Interface.MenuEvent;
using static WorldsYetUnseen.Interface.Tests.Program;

namespace WorldsYetUnseen.Interface.Tests;

internal static class MenuTests
{
    private static readonly InterfacePage Wide = InterfacePage.Fit(1920, 1080), Compact = InterfacePage.Fit(960, 540), Large = InterfacePage.Fit(3840, 2160, 2, 2);

    /// <summary>A host in the smallest form: a page, a window and everything the player asked for.</summary>
    private sealed class Player(MenuPage page, InterfacePage room)
    {
        internal readonly Menu Menu = new();
        internal readonly List<MenuRequest> Requests = [];
        internal MenuPage Page = page;

        internal MenuState State => Menu.Show(Page, room);
        internal string? Focus => State.Focused?.Id;
        internal MenuLayout Layout => new(Page, room, State.First);

        /// <summary>One press per picture.</summary>
        internal Player Press(params MenuKey[] keys)
        {
            foreach (var key in keys)
                Send(MenuEvent.Press(key));
            return this;
        }

        /// <summary>Several inputs between two pictures.</summary>
        internal Player Send(params MenuEvent[] events)
        {
            Menu.Show(Page, room);
            Requests.AddRange(Menu.Handle(events));
            return this;
        }

        internal Player Click(Box box, float across = 0.5f) => Send(At(box, across, Down)).Send(At(box, across, Up));

        internal MenuEvent At(Box box, float across, Func<float, float, MenuEvent> input) =>
            input((box.Left + box.Width * across) * room.Scale, (box.Top + box.Bottom) / 2 * room.Scale);

        internal MenuRequest? Take()
        {
            var last = Requests.Count == 0 ? null : Requests[^1];
            Requests.Clear();
            return last;
        }
    }

    private static MenuPage List(int count, string id = "list") => new(id, "List") { Items = [.. Enumerable.Range(0, count).Select(index => new MenuButton($"row{index}", $"Row {index}"))] };

    internal static void KeyboardAloneReachesAndUsesEverything()
    {
        foreach (var room in new[] { Wide, Compact, Large })
        {
            // The arrow keys alone are enough, in both directions.
            var page = MenuSpecimen.Controls;
            var player = new Player(page, room);
            var wanted = page.Items.Concat<MenuControl>(page.Actions).Select(control => control.Id).ToList();
            var seen = new List<string?> { player.Focus };
            for (var step = 1; step < wanted.Count; step++)
                seen.Add(player.Press(MenuKey.Down).Focus);
            Check(seen.SequenceEqual(wanted), $"Down: {string.Join(' ', seen)}");
            seen = [player.Focus];
            for (var step = 1; step < wanted.Count; step++)
                seen.Add(player.Press(MenuKey.Up).Focus);
            Check(seen.AsEnumerable().Reverse().SequenceEqual(wanted), $"Up: {string.Join(' ', seen)}");
            Check(player.Press(MenuKey.Up).Focus == "game" && player.Press(MenuKey.Right).Focus == "picture", "Tabs lie above the list");
            Check(player.Take() is { Kind: MenuRequestKind.Activate, Id: "picture" }, "A tab opens with its focus");
            Check(player.Press(MenuKey.Left, MenuKey.Left).Focus == "online" && player.Take() is null, "An unavailable tab only says why");
            Check(player.Press(MenuKey.Next).Focus == "row" && player.Press(MenuKey.Next).Focus == "use" && player.Press(MenuKey.Next).Focus == "game", "Tab goes around the areas");

            foreach (var control in page.Items)
            {
                player = new(page, room);
                while (player.Focus != control.Id)
                    player.Press(MenuKey.Down);
                player.Press(MenuKey.Enter);
                switch (control)
                {
                    case { Unavailable: not null }:
                        Check(player.Press(MenuKey.Left, MenuKey.Enter).Take() is null, $"{control.Id} is not available");
                        break;
                    case MenuSwitch { On: var on }:
                        Check(player.Take() is { Kind: MenuRequestKind.Change } turned && turned.Value == (on ? 0 : 1), "Switch");
                        break;
                    case MenuSlider slider:
                        Check(player.Take() is null && player.Press(MenuKey.Right).Take() is { Kind: MenuRequestKind.Change } moved && moved.Value == slider.Value + slider.Step, "Slider");
                        break;
                    case MenuChoice:
                        Check(player.Take() is { Kind: MenuRequestKind.Change, Value: 2 } && player.Press(MenuKey.Left).Take() is { Value: 0 }, "Choice");
                        break;
                    case MenuTextField:
                        Check(player.Press(MenuKey.End).Send(Type(new('!'))).Press(MenuKey.Enter).Take() is { Kind: MenuRequestKind.Type, Text: "Summit Sea!" }, "Text");
                        break;
                    case MenuKeyField:
                        Check(player.Send(MenuEvent.Press(MenuKey.Other, 7)).Take() is { Kind: MenuRequestKind.Key, Value: 7 }, "Key");
                        break;
                    default:
                        Check(player.Take() is { Kind: MenuRequestKind.Activate } used && used.Id == control.Id, "Button");
                        break;
                }
            }
        }
    }

    internal static void MouseAloneReachesAndUsesEverything()
    {
        foreach (var room in new[] { Wide, Compact, Large })
        {
            var page = MenuSpecimen.Controls;
            for (var index = 0; index < page.Items.Count; index++)
            {
                var player = new Player(page, room);
                while (index >= player.State.First + player.Layout.Rows)
                    player.Send(Wheel(-120));
                var (control, row) = (page.Items[index], player.Layout.Item(index));
                player.Send(player.At(row, 0.2f, Down));
                Check(player.Focus == control.Id && player.Take() is null, $"A press selects {control.Id}");
                player.Send(player.At(row, 0.2f, Up));
                if (control.Unavailable is not null)
                {
                    Check(player.Click(row, 0.7f).Take() is null, $"{control.Id} is not available");
                    continue;
                }
                switch (control)
                {
                    case MenuSlider slider:
                        Check(player.Take() is null, "The label of a slider changes nothing");
                        var track = MenuLayout.Track(row);
                        player.Send(player.At(track, 1, Down));
                        Check(player.Take() is { Kind: MenuRequestKind.Change, Value: 200 }, "A press sets the slider");
                        player.Send(player.At(track, 0.5f, Move), player.At(track, 0.26f, Move));
                        Check(player.Requests.Count == 1 && player.Take() is null or { Value: 125 }, "A drag asks once per picture");
                        player.Send(player.At(track, 0.5f, Up), player.At(track, 1, Move));
                        Check(player.Take() is null, "The drag has ended");
                        break;
                    case MenuChoice:
                        var (before, after) = MenuLayout.Arrows(row);
                        Check(player.Take() is null && player.Click(before).Take() is { Value: 0 } && player.Click(after).Take() is { Value: 2 }, "Arrows of a choice");
                        break;
                    case MenuSwitch { On: var on }:
                        Check(player.Take() is { } turned && turned.Value == (on ? 0 : 1), "Switch");
                        break;
                    case MenuTextField:
                        Check(player.State.Mode == MenuMode.Edit, "A click starts typing");
                        Check(player.State.IsMarked && !player.Click(row).State.IsMarked && player.State.Mode == MenuMode.Edit, "A second click goes on with the text");
                        player.Send(Type(new('!')));
                        Check(player.Click(player.Layout.Hints).Take() is { Kind: MenuRequestKind.Type, Text: "Summit Sea!" }, "A click elsewhere accepts the text");
                        break;
                    case MenuKeyField:
                        Check(player.State.Mode == MenuMode.Listen, "A click asks for a key");
                        Check(player.Click(player.Layout.Hints).Take() is null && player.State.Mode == MenuMode.Browse, "A click elsewhere ends it");
                        break;
                    default:
                        Check(player.Take() is { Kind: MenuRequestKind.Activate } used && used.Id == control.Id, "Button");
                        break;
                }
            }

            var mouse = new Player(page, room);
            Check(mouse.Click(mouse.Layout.Tab(2)).Take() is { Kind: MenuRequestKind.Activate, Id: "sound" }, "Tab");
            Check(mouse.Click(mouse.Layout.Action(0)).Take() is { Id: "use" }, "Action");
            Check(mouse.Click(mouse.Layout.Action(1)).Take() is null && mouse.Focus == "equip", "Unavailable action");
            Check(mouse.Click(mouse.Layout.Action(2)).Take() is null && mouse.State.Mode == MenuMode.Ask, "A question");
            Check(mouse.Click(mouse.Layout.Back).Take() is null && mouse.State.Mode == MenuMode.Ask, "Nothing lies beside a question");
            Check(mouse.Click(mouse.Layout.Confirm).Take() is { Kind: MenuRequestKind.Activate, Id: "drop" }, "Confirm");
            mouse.Click(mouse.Layout.Action(2));
            Check(mouse.Click(mouse.Layout.Cancel).Take() is null && mouse.State.Mode == MenuMode.Browse, "Keep");
            Check(mouse.Click(mouse.Layout.Back).Take() is { Kind: MenuRequestKind.Close }, "Back");
            mouse.Send(mouse.At(mouse.Layout.Action(0), 0.5f, Down)).Send(mouse.At(mouse.Layout.Action(1), 0.5f, Up));
            Check(mouse.Take() is null, "A button that is left does nothing");
        }
    }

    internal static void EveryPageWorksWithOneDeviceAlone()
    {
        foreach (var (name, page, _) in StartSpecimen.Pages().Concat(SettingsSpecimen.Pages()).Append(("controls", MenuSpecimen.Controls, null)))
            PageUse.Works(name, page);
    }

    internal static void EnterConfirmsOnlyWhatWasDrawn()
    {
        var enter = MenuEvent.Press(MenuKey.Enter);
        var player = new Player(List(5), Wide);
        player.Send(MenuEvent.Press(MenuKey.Down), enter);
        Check(player.Take() is null && player.Focus == "row1", "Enter in the same picture as a step");
        Check(player.Send(enter, enter).Requests.Count == 1 && player.Take() is { Id: "row1" }, "One Enter per picture");

        player.Menu.Show(player.Page, Wide);
        player.Menu.Handle([MenuEvent.Press(MenuKey.Down)]);
        Check(player.Menu.Handle([enter]).Count == 0, "Enter before the next picture");

        player = new(MenuSpecimen.Controls, Wide);
        player.Press(MenuKey.Next, MenuKey.Previous).Send(MenuEvent.Press(MenuKey.Other, 24), MenuEvent.Press(MenuKey.Right), enter);
        Check(player.Take() is null && player.State is { Mode: MenuMode.Ask, OnConfirm: true }, "A question is never answered unseen");
    }

    internal static void LostInputTriggersNothing()
    {
        foreach (var key in Enum.GetValues<MenuKey>())
        {
            var player = new Player(MenuSpecimen.Controls, Wide);
            var before = player.State;
            Check(player.Menu.Handle([MenuEvent.Press(key, 24), Down(900, 300), Up(900, 300), Wheel(-480)], interrupted: true).Count == 0 && player.State == before, $"{key} after a loss");
        }
        var mouse = new Player(MenuSpecimen.Controls, Wide);
        mouse.Send(mouse.At(mouse.Layout.Action(0), 0.5f, Down));
        mouse.Menu.Handle([], interrupted: true);
        Check(mouse.Send(mouse.At(mouse.Layout.Action(0), 0.5f, Up)).Take() is null, "A press before the loss is forgotten");
        mouse.Send(mouse.At(mouse.Layout.Item(0), 0.5f, Up));
        Check(mouse.Take() is null, "A release alone does nothing");
    }

    internal static void FocusSurvivesEveryChangeOfThePage()
    {
        var player = new Player(List(5), Wide);
        player.Press(MenuKey.Down, MenuKey.Down);
        player.Page = player.Page with { Items = [.. player.Page.Items.Reverse()] };
        Check(player.Focus == "row2", "The focus follows its row");
        player.Page = player.Page with { Items = [.. player.Page.Items.Where(row => row.Id != "row2")] };
        Check(player.Focus == "row1", "The next row takes over");
        player.Page = player.Page with { Items = [.. player.Page.Items.Take(1)] };
        Check(player.Focus == "row4", "The last row takes over");
        player.Page = player.Page with { Items = [], Actions = [new("new", "New")] };
        Check(player.Focus == "new", "An action takes over");
        player.Page = player.Page with { Actions = [] };
        Check(player.Focus is null && player.Press([.. Enum.GetValues<MenuKey>()]).Take() is { Kind: MenuRequestKind.Close }, "An empty page still closes");
        player.Page = List(3);
        Check(player.Focus is not null, "The focus comes back with the first row");

        // A control that asks for something can disappear as well.
        player = new(MenuSpecimen.Controls, Wide);
        player.Send(MenuEvent.Press(MenuKey.Other, 24));
        Check(player.State.Mode == MenuMode.Ask, "Question");
        player.Page = player.Page with { Actions = [] };
        Check(player.State is { Mode: MenuMode.Browse, Asking: null } && player.Press(MenuKey.Right).Take() is null, "The question leaves with its action");
    }

    internal static void FocusReturnsAfterAPageCloses()
    {
        var (first, second) = (List(60), List(4, "second"));
        var player = new Player(first, Compact);
        player.Press([.. Enumerable.Repeat(MenuKey.Down, 30)]);
        var before = player.State;
        player.Page = second;
        Check(player.Focus == "row0" && player.Press(MenuKey.Down).Focus == "row1", "The new page starts at its top");
        player.Page = first;
        Check(player.State == before, "Focus and scrolling return");
        player.Page = second;
        Check(player.Focus == "row0", "A closed page starts again");
    }

    internal static void TheSelectedRowIsAlwaysInView()
    {
        foreach (var room in new[] { Wide, Compact, Large })
        {
            var player = new Player(List(60), room);
            var random = new Random(491);
            MenuKey[] keys = [MenuKey.Up, MenuKey.Down, MenuKey.PageUp, MenuKey.PageDown, MenuKey.Home, MenuKey.End];
            for (var step = 0; step < 500; step++)
            {
                player.Send(random.Next(3) == 0 ? Wheel(random.Next(-400, 400)) : MenuEvent.Press(keys[random.Next(keys.Length)]));
                var (state, layout) = (player.State, player.Layout);
                Check(state.Focus >= layout.First && state.Focus < layout.End && layout.List.Contains(layout.Item(state.Focus)), $"Row {state.Focus} at step {step}");
            }
            player = new(List(60), room);
            Check(player.Send(Wheel(-60)).State.First == 0 && player.Send(Wheel(-60)).State.First == 3 && player.Focus == "row3", "Half steps of a fine wheel add up");
        }
    }

    internal static void HoverLeavesTheFocusAlone()
    {
        var player = new Player(List(5), Wide);
        player.Send(player.At(player.Layout.Item(3), 0.5f, Move));
        Check(player.Focus == "row0" && player.State.Hover == new MenuTarget(MenuSpot.Item, 3), "Hover only marks");
        Check(player.Press(MenuKey.Enter).Take() is { Id: "row0" }, "Enter uses the focus");
    }

    internal static void QuestionsStartOnTheSafeAnswer()
    {
        var player = new Player(MenuSpecimen.Controls, Wide);
        player.Send(MenuEvent.Press(MenuKey.Other, 24));
        Check(player.State is { Mode: MenuMode.Ask, OnConfirm: false }, "Safe answer");
        Check(player.Press(MenuKey.Enter).Take() is null && player.State.Mode == MenuMode.Browse, "Enter keeps the world");
        player.Send(MenuEvent.Press(MenuKey.Other, 24)).Press(MenuKey.Right, MenuKey.Enter);
        Check(player.Take() is { Kind: MenuRequestKind.Activate, Id: "drop" }, "The other answer");
        player.Send(MenuEvent.Press(MenuKey.Other, 24)).Press(MenuKey.Right, MenuKey.Escape);
        Check(player.Take() is null && player.Send(MenuEvent.Press(MenuKey.Other, 24)).State is { OnConfirm: false }, "Every question starts new");
    }

    internal static void EscapeGoesOneStepBack()
    {
        var player = new Player(MenuSpecimen.Controls, Wide);
        foreach (var (id, mode) in new[] { ("text", MenuMode.Edit), ("key", MenuMode.Listen), ("drop", MenuMode.Ask) })
        {
            while (player.Focus != id)
                player.Press(MenuKey.Down);
            Check(player.Press(MenuKey.Enter).State.Mode == mode, $"{id} asks");
            Check(player.Press(MenuKey.Escape).Take() is null && player.State.Mode == MenuMode.Browse && player.Focus == id, $"Escape leaves only {id}");
        }
        Check(player.Press(MenuKey.Escape).Take() is { Kind: MenuRequestKind.Close, Id: "controls" }, "Escape closes the page");
    }

    internal static void TextFieldsEditWholeCharacters()
    {
        static bool NoDigit(Rune character) => !Rune.IsDigit(character);
        var player = new Player(new("name", "Name") { Items = [new MenuTextField("text", "Name", "Ab", 6) { Accepts = NoDigit }] }, Wide);
        Check(!player.Menu.WantsText && player.Press(MenuKey.Enter).Menu.WantsText, "The host learns when to send characters");
        player.Press(MenuKey.End);
        player.Send(Type(new(0x1F600)), Type(new('7')), Type(new('\n')), Type(new('ö')), Type(new(0x1F600)));
        Check(player.State is { Draft: "Ab😀ö", Caret: 5 }, "A pair needs two places, digits are refused");
        player.Press(MenuKey.Left, MenuKey.Left);
        Check(player.State.Caret == 2, "The caret steps over a pair");
        Check(player.Press(MenuKey.Delete).State.Draft == "Abö" && player.Press(MenuKey.Backspace).State is { Draft: "Aö", Caret: 1 }, "Delete and Backspace");
        Check(player.Press(MenuKey.Home, MenuKey.Backspace, MenuKey.End, MenuKey.Delete, MenuKey.Right, MenuKey.Up, MenuKey.Next).State is { Draft: "Aö", Caret: 2 }, "Nothing happens at the ends");
        Check(player.Send(Type(new('x')), MenuEvent.Press(MenuKey.Enter)).Take() is null, "Enter waits for the picture");
        Check(player.Press(MenuKey.Enter).Take() is { Kind: MenuRequestKind.Type, Text: "Aöx" } && !player.Menu.WantsText, "Accept");
    }

    internal static void KeyFieldsPassEveryKeyToTheHost()
    {
        var player = new Player(new("keys", "Keys") { Items = [new MenuKeyField("dig", "Dig", "E"), new MenuButton("other", "Other") { Shortcut = new(9, "R") }] }, Wide);
        player.Send(MenuEvent.Press(MenuKey.Enter, 52), MenuEvent.Press(MenuKey.Other, 9));
        Check(player.Take() is null && player.State.Mode == MenuMode.Listen, "A key before the picture is no answer");
        Check(player.Send(MenuEvent.Press(MenuKey.Down, 62)).Take() is { Kind: MenuRequestKind.Key, Value: 62, Id: "dig" } && player.Focus == "dig", "Arrow keys too");
        Check(player.Press(MenuKey.Enter).Send(MenuEvent.Press(MenuKey.Other, 9)).Take() is { Kind: MenuRequestKind.Key, Value: 9 }, "Shortcuts rest");
    }

    internal static void ShortcutsWorkWithTheirRules()
    {
        var player = new Player(MenuSpecimen.Controls, Wide);
        player.Press(MenuKey.Down);
        Check(player.Send(MenuEvent.Press(MenuKey.Other, 20)).Take() is { Id: "use" } && player.Focus == "locked", "The selected row stays");
        Check(player.Send(MenuEvent.Press(MenuKey.Other, 5)).Take() is null, "Unavailable");
        Check(player.Send(MenuEvent.Press(MenuKey.Down), MenuEvent.Press(MenuKey.Other, 20)).Take() is null, "Not for a row that nobody has seen");
        // The pack uses Tab for the next chest.
        player.Page = player.Page with { Actions = [new("chest", "Next chest") { Shortcut = new(51, "Tab") }] };
        Check(player.Send(MenuEvent.Press(MenuKey.Next, 51)).Take() is { Id: "chest" } && player.Focus == "on", "A page can use Tab");
    }

    internal static void AButtonUnderAChangedPageIsNotReleased()
    {
        var player = new Player(List(5), Wide);
        var row = player.Layout.Item(1);
        player.Send(player.At(row, 0.5f, Down));
        player.Page = player.Page with { Items = [.. player.Page.Items.Skip(1)] };
        Check(player.Send(player.At(row, 0.5f, Up)).Take() is null, "Another row lies there now");
    }

    internal static void TabsKeepTheFocusWhileTheyChangeThePage()
    {
        ValueList<MenuTab> tabs = [new("a", "A"), new("b", "B")];
        MenuPage Page(string id) => List(3, id) with { Tabs = tabs, ActiveTab = id };
        var player = new Player(Page("a"), Wide);
        player.Press(MenuKey.Previous, MenuKey.Right);
        Check(player.Take() is { Id: "b" }, "The tab opens");
        player.Page = Page("b");
        Check(player.Focus == "b" && player.Press(MenuKey.Down).Focus == "row0", "The focus stays on the tab");
        player.Press(MenuKey.Up, MenuKey.Right);
        Check(player.Take() is { Id: "a" }, "Tabs go around");
    }

    internal static void AnUnchangedPageGivesTheSameState()
    {
        var player = new Player(MenuSpecimen.Controls, Wide);
        var state = player.State;
        player.Page = player.Page with { Items = [.. player.Page.Items.Select(control => control with { })] };
        Check(ReferenceEquals(state, player.State), "Equal pages");
        Check(new Menu().Handle([MenuEvent.Press(MenuKey.Enter)]).Count == 0, "No input before the first page");
    }

    internal static void FastSteppingCountsEveryPress()
    {
        var right = MenuEvent.Press(MenuKey.Right);
        var player = new Player(new("s", "S") { Items = [new MenuSlider("size", "Size", 100, 100, 200, 25)] }, Wide);
        player.Send(right, right, right);
        Check(player.Requests.Count == 1 && player.Take() is { Value: 175 }, "Three presses in one picture");
        Check(player.Send(right, right, right, right, right, right).Take() is { Value: 200 }, "The end holds");
    }

    internal static void AKeyEndsAHeldMouseButton()
    {
        // The release gets lost behind the request of the shortcut. The slider must not follow the free mouse then.
        var slider = new MenuSlider("slider", "Size", 100, 0, 200, 10);
        var player = new Player(new("held", "Held") { Items = [slider], Actions = [new("reset", "Reset") { Shortcut = new(18, "R") }] }, Wide);
        var row = player.Layout.Item(0);
        player.Send(player.At(row, 0.7f, Down));
        player.Send(MenuEvent.Press(MenuKey.Other, 18), player.At(row, 0.7f, Up));
        Check(player.Take() is { Kind: MenuRequestKind.Activate, Id: "reset" }, "The shortcut works");
        Check(player.Send(player.At(row, 0.9f, Move)).Take() is null, "The slider is free");

        // The list follows the keys although the button is down, so Enter only uses a visible row.
        player = new(List(60), Compact);
        player.Send(player.At(player.Layout.Item(0), 0.5f, Down));
        for (var step = 0; step < 30; step++)
            player.Press(MenuKey.Down);
        Check(player.State.Focus == 30 && player.Layout.First <= 30 && player.Layout.End > 30, "The focus is in view");
        Check(player.Press(MenuKey.Enter).Take()?.Id == "row30", "Enter uses it");
    }

    internal static void AShortcutIsNotTypedIntoItsField()
    {
        var player = new Player(new("field", "Field") { Items = [new MenuButton("first", "First"), new MenuTextField("name", "Name", "Ab", 24) { Shortcut = new(18, "R") }] }, Wide);
        player.Send(MenuEvent.Press(MenuKey.Other, 18), Type(new('r')));
        Check(player.State is { Mode: MenuMode.Edit, Draft: "Ab" }, "The key only opens the field");
        player.Send(Type(new('c')), Type(new('d')));
        Check(player.State.Draft == "cd", "Fast typing keeps every character");
    }

    internal static void AnotherTextTakesThePlaceOfAMarkedOne()
    {
        static Player Open(string? error = null, int length = 4)
        {
            var player = new Player(new("name", "Name") { Items = [new MenuTextField("text", "Name", "Abcd", length) { Error = error, Accepts = static character => !Rune.IsDigit(character) }] }, Wide);
            return player.Press(MenuKey.Enter);
        }

        Check(Open().State is { IsMarked: true, Draft: "Abcd" } && Open().Press(MenuKey.Enter).Take() is { Text: "Abcd" }, "Enter keeps the text");
        Check(Open().Send(Type(new('7'))).State is { IsMarked: true, Draft: "Abcd" }, "A refused character keeps it too");
        Check(Open().Send(Type(new('x')), Type(new('y'))).State is { IsMarked: false, Draft: "xy", Caret: 2 }, "Typing replaces a full text");
        foreach (var key in new[] { MenuKey.Backspace, MenuKey.Delete })
            Check(Open().Press(key).State is { IsMarked: false, Draft: "", Caret: 0 }, $"{key} clears it");
        foreach (var (key, caret) in new[] { (MenuKey.Left, 0), (MenuKey.Home, 0), (MenuKey.Right, 4), (MenuKey.End, 4) })
            Check(Open().Press(key).State is { IsMarked: false, Draft: "Abcd" } state && state.Caret == caret, $"{key} goes on with it");
        Check(Open("In use.", 8).Send(Type(new('e'))).State is { Draft: "Abcde" }, "A wrong text is corrected");
        Check(!Open().Press(MenuKey.Escape, MenuKey.Enter, MenuKey.End, MenuKey.Escape).State.IsMarked, "Nothing stays marked");
    }

    internal static void AQuestionEndsOrStartsAgainWhenItChanges()
    {
        var delete = new MenuButton("delete", "Delete") { Question = new("Delete A?", "Delete", "Keep") };
        foreach (var changed in new MenuControl[] { delete with { Question = null }, delete with { Question = new("Delete B?", "Delete", "Keep") }, new MenuSwitch("delete", "Delete", false) })
        {
            var player = new Player(new("ask", "Ask") { Items = [delete] }, Wide);
            player.Press(MenuKey.Enter, MenuKey.Right);
            Check(player.State is { Mode: MenuMode.Ask, OnConfirm: true }, "The question is open");
            player.Page = player.Page with { Items = [changed] };
            var asks = changed is MenuButton { Question: not null };
            Check(player.State is { OnConfirm: false } state && state.Mode == (asks ? MenuMode.Ask : MenuMode.Browse), "Nobody has seen the new question");
            Check(!asks || player.Press(MenuKey.Enter).Take() is null, "It starts on the safe answer");
        }
    }

    internal static void TwoListsShareOneFocus()
    {
        var page = new MenuPage("two", "Two lists")
        {
            Heading = new("LEFT"), Items = List(12).Items, Slots = [new("slot0", "Slot"), new("slot1", "Slot")],
            Beside = new(new("RIGHT")) { Items = [.. Enumerable.Range(0, 12).Select(index => new MenuButton($"beside{index}", $"Row {index}") { NeedsDoubleClick = true })] },
            Actions = [new MenuAmount("amount", "Amount", 4, 9) { Less = new(1, "-"), More = new(2, "+") }, new("use", "Use")],
        };
        foreach (var room in new[] { Wide, Compact, Large })
        {
            var player = new Player(page, room);
            Check(player.Press(MenuKey.Right, MenuKey.Down).State is { Source: MenuRegion.Beside, Selected.Id: "beside1" }, "Right goes to the other list");
            Check(player.Press(MenuKey.Right).State is { Focused.Id: "amount", Selected.Id: "beside1" }, "The selection stays while an action has the focus");
            Check(player.Press(MenuKey.Right).Take() is { Id: "amount", Value: 5 } && player.Send(Press(MenuKey.Other, 1), Press(MenuKey.Other, 1)).Take() is { Value: 2 }, "Every press of an amount counts");
            Check(player.Press(MenuKey.Up).Focus == "beside1" && player.Press(MenuKey.Left).Focus == "row0", "Up and left lead back to the lists in use");
            Check(player.Press(MenuKey.Left).Focus == "slot0" && player.Press(MenuKey.Right, MenuKey.Right).Focus == "row0", "The slots close the circle");
            Check(player.Press(MenuKey.End, MenuKey.Down, MenuKey.Down, MenuKey.Down).Focus == "slot1" && player.Press(MenuKey.Up, MenuKey.Up, MenuKey.Up).Focus == "row11", "Actions and slots lie below the list in use");

            // Every row of the second list is in view when it is selected, in every window.
            player.Press(MenuKey.Right, MenuKey.End);
            var layout = new MenuLayout(page, room, player.State.First, player.State.FirstBeside, besideInUse: true);
            Check(player.Focus == "beside11" && layout.BesideEnd == 12 && layout.ShowsItems != room.IsCompact, "The last row is out of view");
            var place = player.At(layout.Beside(11), 0.5f, Down);
            player.Send(place).Send(player.At(layout.Beside(11), 0.5f, Up));
            Check(player.Take() is null, "One click uses the row");
            player.Send(player.At(layout.Beside(11), 0.5f, DownTwice)).Send(player.At(layout.Beside(11), 0.5f, Up));
            Check(player.Take() is { Kind: MenuRequestKind.Activate, Id: "beside11" }, "A double click does not");
        }
        Refused<ArgumentException>(() => new Menu().Show(page with { Slots = [.. Enumerable.Range(0, 7).Select(index => new MenuButton($"s{index}", "Slot"))] }, Wide), "Too many slots");
    }

    internal static void InvalidPagesAreRefused()
    {
        Refused<ArgumentException>(() => new Menu().Show(new("p", "P") { Items = [new MenuButton("a", "A")], Actions = [new("a", "A")] }, Wide), "Equal ids");
        Refused<ArgumentException>(() => new Menu().Show(new("p", "P") { Actions = [.. Enumerable.Range(0, 9).Select(index => new MenuButton($"{index}", "A"))] }, Wide), "Too many actions");
    }
}
