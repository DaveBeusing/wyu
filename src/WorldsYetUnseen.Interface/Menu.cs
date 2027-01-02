using System.Text;

namespace WorldsYetUnseen.Interface;

public enum MenuMode : byte { Browse, Edit, Listen, Ask }

/// <summary>A page with the focus and everything else that the player sees.</summary>
public sealed record MenuState(MenuPage Page)
{
    public MenuMode Mode { get; init; }
    public MenuRegion Region { get; init; } = MenuRegion.Items;
    /// <summary>Place of the focus in its region, or -1 when the page is empty.</summary>
    public int Focus { get; init; } = -1;
    /// <summary>The control that asks for a text, a key or an answer.</summary>
    public MenuControl? Asking { get; init; }
    public int First { get; init; }
    public int FirstBeside { get; init; }
    /// <summary>The second list was used last.</summary>
    public bool BesideInUse { get; init; }
    /// <summary>The list or the slots that the actions belong to. It stays while the focus is on a tab or an action.</summary>
    public MenuRegion Source { get; init; } = MenuRegion.Items;
    /// <summary>Place of the selection in <see cref="Source"/>, or -1 when it is empty.</summary>
    public int Selection { get; init; } = -1;
    public MenuTarget Hover { get; init; }
    /// <summary>The text while it is edited, and the place of the next character in it.</summary>
    public string Draft { get; init; } = "";
    public int Caret { get; init; }
    /// <summary>The whole text is marked, so the next character takes its place.</summary>
    public bool IsMarked { get; init; }
    /// <summary>True when the focus of a question is on the answer that cannot be undone.</summary>
    public bool OnConfirm { get; init; }

    /// <summary>Place of the selected item, or -1 without one.</summary>
    public int Row => Source == MenuRegion.Items ? Selection : -1;

    /// <summary>The entry that the actions of the page belong to.</summary>
    public MenuControl? Selected => Selection < 0 ? null : Menu.Controls(Page, Source)[Selection];
    public MenuControl? Focused => Focus < 0 ? null : Menu.Controls(Page, Region)[Focus];
}

/// <summary>
/// The behavior that all menus share: one focus for arrow keys, Tab and mouse, scrolling, editing and questions.
/// Each round the host calls <see cref="Show"/>, draws the result, waits for the picture and passes the input to
/// <see cref="Handle"/>. One instance belongs to one thread.
/// </summary>
public sealed class Menu
{
    private const int WheelStep = 120, WheelRows = 3;
    private static readonly MenuRegion[] Regions = Enum.GetValues<MenuRegion>();
    private readonly List<Place> _places = [];
    private MenuState? _state;
    private InterfacePage _room;
    private MenuMode _mode;
    private string? _asking;
    private MenuTarget _pressed;
    private string? _pressedId;
    private (float X, float Y)? _pointer;
    private bool _sliding, _selecting;
    private string _draft = "";
    private int _caret, _turn;
    // A new question for a text marks it, so that the player can write another one at once. A refused text is corrected instead.
    private bool _marked;
    private bool _onConfirm;
    // False after every change until the page shows again. Enter must not confirm what nobody has seen.
    private bool _seen;
    // The press that opens a text field may also bring its character. Only what comes after the next page is meant for the text.
    private bool _typing;
    private (string Id, int Value)? _changed;

    /// <summary>Where the focus is on one page. It stays while other pages lie on top.</summary>
    private sealed class Place(string page)
    {
        internal readonly string Page = page;
        internal readonly string?[] Ids = new string?[5];
        internal readonly int[] Indices = new int[5];
        internal MenuRegion Region = MenuRegion.Items, Source = MenuRegion.Items;
        // The list that was in use last. The compact layout shows only this one.
        internal bool Beside;
        internal int First, FirstBeside;
    }

    /// <summary>True while typed characters are wanted.</summary>
    public bool WantsText => _mode == MenuMode.Edit;

    /// <summary>True while the mouse holds a slider. Its row must not move then, so a change of the size has to wait.</summary>
    public bool IsSliding => _sliding;

    public MenuMode Mode => _mode;

    /// <summary>The id of the selected entry that the actions belong to, as far as the input came.</summary>
    public string? Selected => _places.Count == 0 ? null : Here.Ids[(int)Here.Source];

    /// <summary>The id of the control with the focus, as far as the input came.</summary>
    public string? Focused => _places.Count == 0 ? null : Here.Ids[(int)Here.Region];

    /// <summary>The focus goes to the first entry of this region on the next page.</summary>
    public void Start(MenuRegion region)
    {
        if (_places.Count == 0)
            return;
        Browse();
        (Here.Region, Here.Ids[(int)region], Here.Indices[(int)region]) = (region, null, 0);
        if (region is not (MenuRegion.Tabs or MenuRegion.Actions))
            Use(Here, region);
    }

    /// <summary>Ends a question without an answer.</summary>
    public void Cancel() => Browse();

    /// <summary>Sets the page that the next input belongs to. An equal page gives the same state again.</summary>
    /// <exception cref="ArgumentException">Two controls share an id, or the page has too many actions.</exception>
    public MenuState Show(MenuPage page, in InterfacePage room)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (_state is null || !ReferenceEquals(page, _state.Page) && !page.Equals(_state.Page))
            Check(page);
        var place = Enter(page);
        foreach (var region in Regions)
            Keep(place, region, Controls(page, region));
        if (Controls(page, place.Source).Count == 0)
            Use(place, page.Items.Count > 0 || page.Beside is not { Items.Count: > 0 } ? MenuRegion.Items : MenuRegion.Beside);
        if (Controls(page, place.Region).Count == 0)
            place.Region = Controls(page, place.Source).Count > 0 ? place.Source : page.Actions.Count > 0 ? MenuRegion.Actions : MenuRegion.Tabs;
        if (place.Region != MenuRegion.Tabs)
            Keep(place, MenuRegion.Tabs, page.Tabs, page.ActiveTab);

        var layout = Arrange(page, room, place);
        // A row must not move away from under a pressed button.
        if (_pressed.Spot == MenuSpot.None)
            layout = new(page, room, InView(layout.First, MenuRegion.Items), InView(layout.FirstBeside, MenuRegion.Beside), place.Beside);
        (place.First, place.FirstBeside) = (layout.First, layout.FirstBeside);
        int InView(int first, MenuRegion region) => Math.Clamp(first, place.Indices[(int)region] - layout.Rows + 1, place.Indices[(int)region]);

        var asking = _asking is null ? null : Find(page, _asking);
        if (_mode != MenuMode.Browse && !(asking is { Unavailable: null } && Answers(asking)))
        {
            Browse();
            asking = null;
        }
        // Another question was not read yet, so it starts on the safe answer again.
        if (asking is MenuButton now && _state?.Asking is MenuButton before && now.Question != before.Question)
            _onConfirm = now.Question is { CanBeUndone: true };
        var state = new MenuState(page)
        {
            Mode = _mode, Region = place.Region, Focus = Controls(page, place.Region).Count == 0 ? -1 : place.Indices[(int)place.Region],
            Source = place.Source, Selection = Controls(page, place.Source).Count == 0 ? -1 : place.Indices[(int)place.Source],
            Asking = asking, First = place.First, FirstBeside = place.FirstBeside, BesideInUse = place.Beside, Draft = _draft, Caret = _caret, IsMarked = _marked, OnConfirm = _onConfirm,
        };
        if (_pointer is { } pointer)
            state = state with { Hover = layout.Find(pointer.X / room.Scale, pointer.Y / room.Scale, _mode == MenuMode.Ask) };
        (_seen, _typing, _changed, _room) = (true, _mode == MenuMode.Edit, null, room);
        return _state = state.Equals(_state) ? _state : state;
    }

    /// <summary>Moves the focus to an item of the page that was shown last, such as a new entry. Does nothing without it.</summary>
    public void Select(string item)
    {
        for (var index = 0; _state is not null && _mode == MenuMode.Browse && index < Page.Items.Count; index++)
            if (Page.Items[index].Id == item)
            {
                (_pressed, _sliding) = (default, false);
                Focus(MenuRegion.Items, index);
            }
    }

    /// <summary>Opens a text field of the page that was shown last, when the page is there only to ask for this text. Show the page again after it.</summary>
    public void Type(string item)
    {
        Select(item);
        if (_state is not null && _mode == MenuMode.Browse && Find(Page, item) is MenuTextField { Unavailable: null } field)
            Use(field, []);
    }

    /// <param name="events">What happened since the last call, in order.</param>
    /// <param name="interrupted">True when events were lost or the window lost the focus. Then nothing of it counts.</param>
    public IReadOnlyList<MenuRequest> Handle(ReadOnlySpan<MenuEvent> events, bool interrupted = false)
    {
        if (interrupted)
        {
            (_pressed, _sliding, _pointer, _turn) = (default, false, null, 0);
            return [];
        }
        if (_state is null)
            return [];
        var requests = new List<MenuRequest>();
        foreach (ref readonly var entry in events)
        {
            Step(entry, requests);
            // Later input was meant for a page that the host may replace now.
            if (requests.Count > 0 && requests[^1].Kind != MenuRequestKind.Change)
            {
                // The release may be in the part that is dropped.
                (_pressed, _sliding) = (default, false);
                break;
            }
        }
        return requests;
    }

    public static IReadOnlyList<MenuControl> Controls(MenuPage page, MenuRegion region) => region switch
    {
        MenuRegion.Tabs => page.Tabs,
        MenuRegion.Items => page.Items,
        MenuRegion.Beside => page.Beside?.Items ?? [],
        MenuRegion.Slots => page.Slots,
        _ => page.Actions,
    };

    private MenuPage Page => _state!.Page;
    private Place Here => _places[^1];
    private MenuControl? InFocus => Controls(Page, Here.Region) is { Count: > 0 } list ? list[Here.Indices[(int)Here.Region]] : null;

    private static void Check(MenuPage page)
    {
        if (page.Actions.Count > MenuPage.MaximumActions)
            throw new ArgumentException($"A page has at most {MenuPage.MaximumActions} actions.", nameof(page));
        if (page.Slots.Count > MenuPage.MaximumSlots || page.Gauges.Count > MenuPage.MaximumGauges)
            throw new ArgumentException($"A page has at most {MenuPage.MaximumSlots} slots and {MenuPage.MaximumGauges} bars.", nameof(page));
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var control in Regions.SelectMany(region => Controls(page, region)))
            if (!ids.Add(control.Id))
                throw new ArgumentException($"The id {control.Id} is not unique.", nameof(page));
    }

    private static MenuControl? Find(MenuPage page, string id) =>
        Regions.SelectMany(region => Controls(page, region)).FirstOrDefault(control => control.Id == id);

    // A page that is already open closes everything above it. Otherwise the page opens on top.
    private Place Enter(MenuPage page)
    {
        if (_places.Count > 0 && Here.Page == page.Id)
            return Here;
        // A tab keeps the focus while it changes the page.
        var tab = _places.Count > 0 && Here.Region == MenuRegion.Tabs ? Here.Ids[(int)MenuRegion.Tabs] : null;
        Browse();
        (_pressed, _sliding) = (default, false);
        var known = _places.FindIndex(place => place.Page == page.Id);
        if (known < 0)
            _places.Add(new(page.Id));
        else
            _places.RemoveRange(known + 1, _places.Count - known - 1);
        if (tab is not null && page.Tabs.Any(entry => entry.Id == tab))
            (Here.Region, Here.Ids[(int)MenuRegion.Tabs]) = (MenuRegion.Tabs, tab);
        return Here;
    }

    // The same control, or its neighbor after it is gone.
    private static void Keep(Place place, MenuRegion region, IReadOnlyList<MenuControl> controls, string? wanted = null)
    {
        wanted ??= place.Ids[(int)region];
        var index = -1;
        for (var at = 0; at < controls.Count && index < 0 && wanted is not null; at++)
            if (controls[at].Id == wanted)
                index = at;
        if (index < 0)
            index = Math.Clamp(place.Indices[(int)region], 0, Math.Max(0, controls.Count - 1));
        place.Indices[(int)region] = index;
        // An empty list may only be loading. The place stays known until it is filled.
        if (controls.Count > 0)
            place.Ids[(int)region] = controls[index].Id;
    }

    private bool Answers(MenuControl control) => _mode switch
    {
        MenuMode.Ask => control is MenuButton { Question: not null },
        MenuMode.Edit => control is MenuTextField,
        _ => control is MenuKeyField,
    };

    private void Browse() => (_mode, _asking, _draft, _caret, _marked, _onConfirm, _seen) = (MenuMode.Browse, null, "", 0, false, false, false);

    private void Step(in MenuEvent entry, List<MenuRequest> requests)
    {
        switch (entry.Kind)
        {
            case MenuEventKind.PointerMoved or MenuEventKind.PointerPressed or MenuEventKind.PointerReleased:
                Point(entry, requests);
                break;
            case MenuEventKind.Wheel when _mode == MenuMode.Browse:
                Scroll(entry.Turn, requests);
                break;
            case MenuEventKind.Character when _mode == MenuMode.Edit:
                Insert(entry.Character);
                break;
            case MenuEventKind.Key:
                // A held button would keep the list in place and go on with a slider behind the back of the keys.
                (_pressed, _sliding) = (default, false);
                switch (_mode)
                {
                    case MenuMode.Edit: EditKey(entry.Key, requests); break;
                    case MenuMode.Listen: ListenKey(entry, requests); break;
                    case MenuMode.Ask: AnswerKey(entry.Key, requests); break;
                    default: BrowseKey(entry, requests); break;
                }
                break;
        }
    }

    private void BrowseKey(in MenuEvent entry, List<MenuRequest> requests)
    {
        if (entry.Key == MenuKey.Escape)
        {
            if (Page.Back.Length > 0)
                requests.Add(new(MenuRequestKind.Close, Page.Id));
            return;
        }
        // Enter and the arrow keys always work the menu. Every other key may belong to an action of the page.
        var code = entry.Code;
        if (entry.Key is not (MenuKey.Enter or MenuKey.Up or MenuKey.Down or MenuKey.Left or MenuKey.Right) && code != 0 &&
            (Page.Actions.FirstOrDefault(Uses) ?? Page.Items.FirstOrDefault(Uses)) is { } control)
        {
            if (_seen)
                Use(control, requests);
            return;
        }

        // The keys of an amount work before the next picture, so fast presses all count.
        if (code != 0 && Page.Actions.OfType<MenuAmount>().FirstOrDefault(amount => amount.Less?.Code == code || amount.More?.Code == code) is { } amount)
        {
            Turn(amount, amount.Less?.Code == code ? -1 : 1, requests);
            return;
        }

        switch (entry.Key)
        {
            case MenuKey.Enter when _seen && InFocus is { } focused: Use(focused, requests); break;
            case MenuKey.Up: Walk(-1); break;
            case MenuKey.Down: Walk(1); break;
            case MenuKey.Left: Sideways(-1, requests); break;
            case MenuKey.Right: Sideways(1, requests); break;
            case MenuKey.Next: NextRegion(1); break;
            case MenuKey.Previous: NextRegion(-1); break;
            case MenuKey.PageUp: Jump(-Layout.Rows); break;
            case MenuKey.PageDown: Jump(Layout.Rows); break;
            case MenuKey.Home: Jump(-Controls(Page, Here.Region).Count); break;
            case MenuKey.End: Jump(Controls(Page, Here.Region).Count); break;
        }

        bool Uses(MenuControl control) => control.Shortcut is { } shortcut && shortcut.Code == code;
    }

    private MenuLayout Layout => Arrange(Page, _room, Here);
    private static MenuLayout Arrange(MenuPage page, in InterfacePage room, Place place) =>
        new(page, room, place.First, place.FirstBeside, place.Beside);

    private void Focus(MenuRegion region, int index)
    {
        var controls = Controls(Page, region);
        if (controls.Count == 0 || Here.Region == region && Here.Indices[(int)region] == index)
            return;
        (Here.Region, Here.Indices[(int)region], Here.Ids[(int)region]) = (region, index, controls[index].Id);
        if (region is not (MenuRegion.Tabs or MenuRegion.Actions))
            Use(Here, region);
        _seen = false;
    }

    private void Walk(int direction)
    {
        var (region, count) = (Here.Region, Controls(Page, Here.Region).Count);
        // Slots lie in one line.
        var next = region is MenuRegion.Tabs or MenuRegion.Slots ? direction < 0 ? -1 : count : Here.Indices[(int)region] + direction;
        if (next >= 0 && next < count)
        {
            Focus(region, next);
            return;
        }
        // Tabs, items and actions lie below each other. A list on its own goes around.
        for (var other = (int)region + direction; other is >= 0 and <= (int)MenuRegion.Slots; other += direction)
        {
            var controls = Controls(Page, (MenuRegion)other);
            // The way back from the actions leads to the entry that they belong to. Two lists lie next to each other, so only the one in use is above the actions.
            if (controls.Count == 0 || IsList(region) && IsList((MenuRegion)other) || other == (int)(Here.Beside ? MenuRegion.Items : MenuRegion.Beside) && Controls(Page, Here.Beside ? MenuRegion.Beside : MenuRegion.Items).Count > 0)
                continue;
            Focus((MenuRegion)other, (MenuRegion)other is MenuRegion.Tabs or MenuRegion.Slots || direction < 0 && IsList((MenuRegion)other) ? Here.Indices[other] : direction > 0 ? 0 : controls.Count - 1);
            return;
        }
        if (region == MenuRegion.Items && count > 0 && Page.Tabs.Count == 0 && Page.Actions.Count == 0)
            Focus(region, direction > 0 ? 0 : count - 1);
    }

    private static void Use(Place place, MenuRegion source)
    {
        place.Source = source;
        if (IsList(source))
            place.Beside = source == MenuRegion.Beside;
    }

    private static bool IsList(MenuRegion region) => region is MenuRegion.Items or MenuRegion.Beside;

    private void Sideways(int direction, List<MenuRequest> requests)
    {
        switch (InFocus)
        {
            case MenuTab:
                var index = (Here.Indices[(int)MenuRegion.Tabs] + Page.Tabs.Count + direction) % Page.Tabs.Count;
                Focus(MenuRegion.Tabs, index);
                Use(Page.Tabs[index], requests);
                break;
            case MenuSwitch or MenuSlider or MenuChoice or MenuAmount:
                Turn(InFocus, direction, requests);
                break;
            case MenuButton when Here.Region == MenuRegion.Actions:
                Walk(direction);
                break;
            case MenuButton when Here.Region == MenuRegion.Slots && Here.Indices[(int)MenuRegion.Slots] + direction is var slot && slot >= 0:
                if (slot < Page.Slots.Count)
                    Focus(MenuRegion.Slots, slot);
                else
                    Enter(Page.Items.Count > 0 ? MenuRegion.Items : MenuRegion.Beside);
                break;
            default:
                // Around the page: items, second list, actions, and to the left the slots.
                Enter((Here.Region, direction) switch
                {
                    (MenuRegion.Items, > 0) when Page.Beside is { Items.Count: > 0 } => MenuRegion.Beside,
                    (MenuRegion.Beside, < 0) when Page.Items.Count > 0 => MenuRegion.Items,
                    (MenuRegion.Items or MenuRegion.Beside, < 0) => MenuRegion.Slots,
                    _ => MenuRegion.Actions,
                });
                break;
        }
    }

    private void Enter(MenuRegion region) => Focus(region, Here.Indices[(int)region]);

    private void NextRegion(int direction)
    {
        for (var step = 1; step < Regions.Length; step++)
        {
            var region = (MenuRegion)(((int)Here.Region + step * direction + Regions.Length) % Regions.Length);
            if (Controls(Page, region).Count == 0)
                continue;
            Focus(region, Here.Indices[(int)region]);
            return;
        }
    }

    private void Jump(int rows)
    {
        if (IsList(Here.Region) && Controls(Page, Here.Region).Count is var count and > 0)
            Focus(Here.Region, Math.Clamp(Here.Indices[(int)Here.Region] + rows, 0, count - 1));
    }

    private void Scroll(int turn, List<MenuRequest> requests)
    {
        _turn += turn;
        var steps = _turn / WheelStep;
        _turn -= steps * WheelStep;
        var layout = Layout;
        var under = _pointer is { } pointer ? layout.Find(pointer.X / _room.Scale, pointer.Y / _room.Scale, false) : default;
        if (under.Spot == MenuSpot.Action && Page.Actions[under.Index] is MenuAmount amount)
        {
            if (steps != 0)
                Turn(amount, steps, requests);
            return;
        }
        // The list under the pointer, or the one in use.
        var beside = layout.ShowsItems != layout.ShowsBeside ? layout.ShowsBeside
            : _pointer is { } over ? over.X / _room.Scale >= layout.BesideList.Left : Here.Beside;
        var region = beside ? MenuRegion.Beside : MenuRegion.Items;
        var controls = Controls(Page, region);
        var before = region == MenuRegion.Items ? layout.First : layout.FirstBeside;
        var first = Math.Clamp(before - steps * WheelRows, 0, Math.Max(0, controls.Count - layout.Rows));
        if (first == before)
            return;
        (_seen, _pressed, _sliding) = (false, default, false);
        if (region == MenuRegion.Items)
            Here.First = first;
        else
            Here.FirstBeside = first;
        // The selected row comes along, so it is always in view.
        var selected = Math.Clamp(Here.Indices[(int)region], first, first + layout.Rows - 1);
        (Here.Indices[(int)region], Here.Ids[(int)region]) = (selected, controls[selected].Id);
    }

    /// <summary>Does what Enter does. The caller has made sure that the player saw it.</summary>
    private void Use(MenuControl control, List<MenuRequest> requests)
    {
        if (control.Unavailable is not null)
            return;
        switch (control)
        {
            case MenuAmount amount:
                var (now, half) = (Value(amount), (amount.Maximum + 1) / 2);
                Change(amount, now >= amount.Maximum ? 1 : now < half ? half : amount.Maximum, requests);
                break;
            case MenuButton { Question: not null }:
                Ask(MenuMode.Ask, control);
                break;
            case MenuTab when control.Id == Page.ActiveTab:
                break;
            case MenuButton or MenuTab:
                requests.Add(new(MenuRequestKind.Activate, control.Id));
                break;
            case MenuSwitch:
                Change(control, 1 - Value(control), requests);
                break;
            case MenuChoice { Options.Count: > 0 } choice:
                Change(control, (Value(control) + 1) % choice.Options.Count, requests);
                break;
            case MenuTextField field:
                Ask(MenuMode.Edit, control);
                (_draft, _caret, _marked) = (field.Text, field.Text.Length, field.Text.Length > 0 && field.Error is null);
                break;
            case MenuKeyField:
                Ask(MenuMode.Listen, control);
                break;
        }

        void Ask(MenuMode mode, MenuControl about) =>
            (_mode, _asking, _onConfirm, _seen, _typing) = (mode, about.Id, about is MenuButton { Question.CanBeUndone: true }, false, false);
    }

    private void Turn(MenuControl control, int direction, List<MenuRequest> requests)
    {
        if (control.Unavailable is not null)
            return;
        var value = Value(control);
        Change(control, control switch
        {
            MenuSwitch => 1 - value,
            MenuSlider slider => Math.Clamp(value + direction * slider.Step, slider.Minimum, slider.Maximum),
            MenuAmount amount => Math.Clamp(value + direction, 1, Math.Max(1, amount.Maximum)),
            MenuChoice choice => Math.Clamp(value + direction, 0, Math.Max(0, choice.Options.Count - 1)),
            _ => value,
        }, requests);
    }

    // The host answers a change only with the next page, but the next key press already counts on it.
    private int Value(MenuControl control) => _changed is { } changed && changed.Id == control.Id ? changed.Value : control switch
    {
        MenuSwitch { On: true } => 1,
        MenuSlider slider => slider.Value,
        MenuAmount amount => amount.Amount,
        MenuChoice choice => choice.Index,
        _ => 0,
    };

    private void Change(MenuControl control, int value, List<MenuRequest> requests)
    {
        if (value == Value(control))
            return;
        (_changed, _seen) = ((control.Id, value), false);
        if (requests.Count > 0 && requests[^1] is { Kind: MenuRequestKind.Change } last && last.Id == control.Id)
            requests.RemoveAt(requests.Count - 1);
        requests.Add(new(MenuRequestKind.Change, control.Id) { Value = value });
    }

    private void AnswerKey(MenuKey key, List<MenuRequest> requests)
    {
        switch (key)
        {
            case MenuKey.Escape:
                Browse();
                break;
            case MenuKey.Left or MenuKey.Right or MenuKey.Up or MenuKey.Down or MenuKey.Next or MenuKey.Previous:
                (_onConfirm, _seen) = (key is MenuKey.Right or MenuKey.Down || key is not (MenuKey.Left or MenuKey.Up) && !_onConfirm, false);
                break;
            case MenuKey.Enter when _seen:
                Answer(_onConfirm, requests);
                break;
        }
    }

    private void Answer(bool confirm, List<MenuRequest> requests)
    {
        if (confirm)
            requests.Add(new(MenuRequestKind.Activate, _asking!));
        Browse();
    }

    private void ListenKey(in MenuEvent entry, List<MenuRequest> requests)
    {
        if (entry.Key != MenuKey.Escape)
        {
            // The key that started the question must not be its answer.
            if (!_seen || entry.Code == 0)
                return;
            requests.Add(new(MenuRequestKind.Key, _asking!) { Value = entry.Code });
        }
        Browse();
    }

    private void EditKey(MenuKey key, List<MenuRequest> requests)
    {
        switch (key)
        {
            case MenuKey.Escape: Browse(); break;
            case MenuKey.Enter when _seen: Accept(requests); break;
            case MenuKey.Left: Caret(_marked ? 0 : Before(_caret)); break;
            case MenuKey.Right: Caret(_marked ? _draft.Length : After(_caret)); break;
            case MenuKey.Home: Caret(0); break;
            case MenuKey.End: Caret(_draft.Length); break;
            case MenuKey.Backspace or MenuKey.Delete when _marked: Remove(0, _draft.Length); break;
            case MenuKey.Backspace: Remove(Before(_caret), _caret); break;
            case MenuKey.Delete: Remove(_caret, After(_caret)); break;
        }

        void Caret(int caret) => (_caret, _marked, _seen) = (caret, false, false);
        void Remove(int from, int to) => (_draft, _caret, _marked, _seen) = (_draft.Remove(from, to - from), from, false, false);
        // Never into the middle of a pair.
        int Before(int at) => at > 1 && char.IsSurrogatePair(_draft[at - 2], _draft[at - 1]) ? at - 2 : Math.Max(0, at - 1);
        int After(int at) => at + 1 < _draft.Length && char.IsSurrogatePair(_draft[at], _draft[at + 1]) ? at + 2 : Math.Min(_draft.Length, at + 1);
    }

    private void Insert(Rune character)
    {
        if (!_typing || Find(Page, _asking!) is not MenuTextField field || Rune.IsControl(character) ||
            (_marked ? 0 : _draft.Length) + character.Utf16SequenceLength > field.MaximumLength || field.Accepts?.Invoke(character) == false)
            return;
        if (_marked)
            (_draft, _caret, _marked) = ("", 0, false);
        (_draft, _caret, _seen) = (_draft.Insert(_caret, character.ToString()), _caret + character.Utf16SequenceLength, false);
    }

    private void Accept(List<MenuRequest> requests)
    {
        requests.Add(new(MenuRequestKind.Type, _asking!) { Text = _draft });
        Browse();
    }

    private void Point(in MenuEvent entry, List<MenuRequest> requests)
    {
        var (x, y) = (entry.X / _room.Scale, entry.Y / _room.Scale);
        var layout = new MenuLayout(Page, _room, _state!.First, _state.FirstBeside, _state.BesideInUse);
        var target = layout.Find(x, y, _state.Mode == MenuMode.Ask);
        // The pointer only marks what it is over. The focus stays with the keyboard until a press.
        _pointer = (entry.X, entry.Y);
        switch (entry.Kind)
        {
            case MenuEventKind.PointerPressed:
                // Places are those of the last picture. Without one, a press could hit something else.
                var twice = entry.Twice && Id(target) == _pressedId;
                (_pressed, _pressedId, _sliding) = (_seen ? target : default, Id(target), false);
                if (_seen)
                    Press(target, layout, x, twice, requests);
                break;
            case MenuEventKind.PointerMoved when _sliding:
                Slide(layout, x, requests);
                break;
            case MenuEventKind.PointerReleased:
                var pressed = _pressed;
                (_pressed, _sliding) = (default, false);
                // The host may have changed the page while the button was down.
                if (pressed.Spot != MenuSpot.None && pressed == target && Id(target) == _pressedId)
                    Release(target, layout, x, requests);
                break;
        }

        string? Id(MenuTarget target) => target.Spot switch
        {
            MenuSpot.Tab => Page.Tabs[target.Index].Id,
            MenuSpot.Item => Page.Items[target.Index].Id,
            MenuSpot.Beside => Page.Beside!.Items[target.Index].Id,
            MenuSpot.Slot => Page.Slots[target.Index].Id,
            MenuSpot.Action => Page.Actions[target.Index].Id,
            MenuSpot.Confirm or MenuSpot.Cancel => _asking,
            _ => Page.Id,
        };
    }

    private void Press(MenuTarget target, in MenuLayout layout, float x, bool twice, List<MenuRequest> requests)
    {
        if (_mode is MenuMode.Edit or MenuMode.Listen)
        {
            // A click elsewhere ends the question and does nothing else.
            if (_mode == MenuMode.Edit && target.Spot == MenuSpot.Item && Page.Items[target.Index].Id == _asking)
            {
                // A click into the text goes on with it, at its end.
                (_marked, _seen) = (false, false);
                return;
            }
            _pressed = default;
            if (_mode == MenuMode.Listen || target.Spot == MenuSpot.Back)
                Browse();
            else
                Accept(requests);
            return;
        }
        if (Region(target.Spot) is { } region)
        {
            _selecting = Controls(Page, region)[target.Index] switch
            {
                MenuButton { NeedsDoubleClick: true } => !twice,
                MenuButton { SelectsFirst: true } => Here.Source != region || Here.Indices[(int)region] != target.Index,
                _ => false,
            };
            Focus(region, target.Index);
        }
        // A press on the label only selects the row.
        if (target.Spot == MenuSpot.Item && Page.Items[target.Index] is MenuSlider && x >= MenuLayout.Value(layout.Item(target.Index)).Left)
        {
            _sliding = true;
            Slide(layout, x, requests);
        }
    }

    private static MenuRegion? Region(MenuSpot spot) => spot switch
    {
        MenuSpot.Tab => MenuRegion.Tabs,
        MenuSpot.Item => MenuRegion.Items,
        MenuSpot.Beside => MenuRegion.Beside,
        MenuSpot.Action => MenuRegion.Actions,
        MenuSpot.Slot => MenuRegion.Slots,
        _ => null,
    };

    private void Slide(in MenuLayout layout, float x, List<MenuRequest> requests)
    {
        if (_pressed.Index < layout.First || _pressed.Index >= layout.End || Page.Items[_pressed.Index] is not MenuSlider { Unavailable: null } slider || slider.Id != _pressedId)
            return;
        var track = MenuLayout.Track(layout.Item(_pressed.Index));
        var steps = MathF.Round((x - track.Left) / track.Width * (slider.Maximum - slider.Minimum) / slider.Step);
        Change(slider, (int)Math.Clamp(slider.Minimum + (double)steps * slider.Step, slider.Minimum, slider.Maximum), requests);
    }

    private void Release(MenuTarget target, in MenuLayout layout, float x, List<MenuRequest> requests)
    {
        switch (target.Spot)
        {
            case MenuSpot.Back: requests.Add(new(MenuRequestKind.Close, Page.Id)); break;
            case MenuSpot.Confirm or MenuSpot.Cancel when _mode == MenuMode.Ask: Answer(target.Spot == MenuSpot.Confirm, requests); break;
            case MenuSpot.Tab: Use(Page.Tabs[target.Index], requests); break;
            case MenuSpot.Heading: Enter(target.Index == 0 ? MenuRegion.Items : MenuRegion.Beside); break;
            case MenuSpot.Action when Page.Actions[target.Index] is MenuAmount amount:
                var (less, more) = MenuLayout.Steps(layout.Action(target.Index));
                if (x >= less.Left && x < less.Right)
                    Turn(amount, -1, requests);
                else if (x >= more.Left)
                    Turn(amount, 1, requests);
                else
                    Use(amount, requests);
                break;
            case MenuSpot.Action: Use(Page.Actions[target.Index], requests); break;
            case MenuSpot.Item when Page.Items[target.Index] is MenuChoice choice:
                var (before, after) = MenuLayout.Arrows(layout.Item(target.Index));
                if (x >= before.Left && x < before.Right)
                    Turn(choice, -1, requests);
                else if (x >= after.Left)
                    Turn(choice, 1, requests);
                else if (x >= before.Right)
                    Use(choice, requests);
                break;
            case MenuSpot.Item or MenuSpot.Beside or MenuSpot.Slot when _mode == MenuMode.Browse && !_selecting:
                Use(Controls(Page, Region(target.Spot)!.Value)[target.Index], requests);
                break;
        }
    }
}
