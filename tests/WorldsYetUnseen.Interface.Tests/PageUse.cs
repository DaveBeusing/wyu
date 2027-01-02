using System.Text;

namespace WorldsYetUnseen.Interface.Tests;

/// <summary>Uses everything on a page with one device alone. The tests of the game pages use it too.</summary>
internal static class PageUse
{
    private const int FreeCode = 9_999;
    private static readonly InterfacePage[] Rooms = [InterfacePage.Fit(1920, 1080), InterfacePage.Fit(960, 540), InterfacePage.Fit(3840, 2160, 2, 2)];
    private static readonly MenuKey[] Arrows = [MenuKey.Down, MenuKey.Up, MenuKey.Right, MenuKey.Left];
    private static readonly MenuRegion[] Regions = Enum.GetValues<MenuRegion>();

    /// <summary>A page that answers nothing, so every request stays visible.</summary>
    private sealed class Player(MenuPage page, InterfacePage room)
    {
        private readonly Menu _menu = new();
        private readonly List<MenuRequest> _requests = [];

        internal MenuState State => _menu.Show(page, room);
        internal MenuLayout Layout => State is var state ? new(page, room, state.First, state.FirstBeside, state.BesideInUse) : default;

        internal Player Send(MenuEvent input)
        {
            _menu.Show(page, room);
            _requests.AddRange(_menu.Handle([input]));
            return this;
        }

        internal Player Click(Box box, float across = 0.5f, bool twice = false)
        {
            var (x, y) = ((box.Left + box.Width * across) * room.Scale, (box.Top + box.Bottom) / 2 * room.Scale);
            Send(twice ? MenuEvent.DownTwice(x, y) : MenuEvent.Down(x, y));
            return Send(MenuEvent.Up(x, y));
        }

        internal MenuRequest? Take()
        {
            var last = _requests.Count == 0 ? null : _requests[^1];
            _requests.Clear();
            return last;
        }
    }

    /// <param name="press">The input that the host makes of a key. A page may use some of them for its own actions.</param>
    internal static void Works(string name, MenuPage page, Func<MenuKey, MenuEvent>? press = null)
    {
        press ??= static key => MenuEvent.Press(key);
        foreach (var room in Rooms)
        {
            var place = $"{name} in {room.Width:F0} x {room.Height:F0}";
            Keyboard(place, page, room, press);
            Mouse(place, page, room);
        }
    }

    private static void Keyboard(string name, MenuPage page, InterfacePage room, Func<MenuKey, MenuEvent> press)
    {
        // The arrow keys must lead everywhere, because a page can give Tab another task. The shortest way to each control is found step by step.
        var ways = new Dictionary<string, MenuKey[]>(StringComparer.Ordinal);
        var open = new Queue<MenuKey[]>([[]]);
        while (open.TryDequeue(out var way))
        {
            var state = Walk(way).State;
            if (state.Focused is { } focused && ways.TryAdd(focused.Id, way))
                foreach (var key in Arrows)
                    open.Enqueue([.. way, key]);
        }
        foreach (var (region, _, control) in Everything(page))
        {
            var place = $"{control.Id} of {name} with the keyboard";
            Check(ways.TryGetValue(control.Id, out var way), $"No way to {place}");
            var player = Walk(way!);
            Check(player.State.Region == region, $"Another area has {place}");
            Explained(place, player.State, room);
            player.Take();
            Press(MenuKey.Enter);
            if (control.Unavailable is not null || control is MenuTab && control.Id == page.ActiveTab)
            {
                Check(player.Take() is null && player.State.Mode == MenuMode.Browse, $"Nothing may happen: {place}");
                continue;
            }
            switch (control)
            {
                case MenuButton { Question: not null } and not MenuAmount:
                    Check(player.Take() is null && player.State.Mode == MenuMode.Ask, $"No question: {place}");
                    Press(MenuKey.Escape);
                    Check(player.Take() is null && player.State.Mode == MenuMode.Browse, $"Escape must end the question: {place}");
                    Press(MenuKey.Enter);
                    Press(MenuKey.Right);
                    Press(MenuKey.Enter);
                    break;
                case MenuSlider slider:
                    Press(slider.Value < slider.Maximum ? MenuKey.Right : MenuKey.Left);
                    break;
                case MenuTextField:
                    Check(player.Take() is null && player.State.Mode == MenuMode.Edit, $"Nothing to type: {place}");
                    Press(MenuKey.Backspace);
                    player.Send(MenuEvent.Type(new Rune('7')));
                    Press(MenuKey.Enter);
                    break;
                case MenuKeyField:
                    player.Send(MenuEvent.Press(MenuKey.Other, FreeCode));
                    break;
            }
            Answers(place, control, player.Take());
            if (control.Shortcut is not { Code: not 0 } shortcut)
                continue;
            player = new(page, room);
            player.Send(MenuEvent.Press(MenuKey.Other, shortcut.Code));
            Check(control is MenuButton { Question: not null } ? player.State.Mode == MenuMode.Ask : player.Take()?.Id == control.Id, $"The key {shortcut.Name} does nothing: {place}");

            void Press(MenuKey key) => player.Send(press(key));
        }
        Check(new Player(page, room).Send(press(MenuKey.Escape)).Take()?.Kind == (page.Back.Length > 0 ? MenuRequestKind.Close : null), $"Escape in {name}");

        Player Walk(MenuKey[] way)
        {
            var player = new Player(page, room);
            foreach (var key in way)
                player.Send(press(key));
            return player;
        }
    }

    private static void Mouse(string name, MenuPage page, InterfacePage room)
    {
        foreach (var (region, index, control) in Everything(page))
        {
            var place = $"{control.Id} of {name} with the mouse";
            var player = new Player(page, room);
            // In a small window the heading leads to the other list.
            if (region == MenuRegion.Beside && !player.Layout.ShowsBeside)
                player.Click(player.Layout.BesideHeading);
            if (region == MenuRegion.Items && !player.Layout.ShowsItems)
                player.Click(player.Layout.ItemsHeading);
            for (var turns = 0; Hidden(player.Layout) && turns < 200; turns++)
            {
                var list = region == MenuRegion.Beside ? player.Layout.BesideList : player.Layout.List;
                player.Send(MenuEvent.Move((list.Left + list.Width / 2) * room.Scale, (list.Top + list.Height / 2) * room.Scale)).Send(MenuEvent.Wheel(-120));
            }
            Check(!Hidden(player.Layout), $"Out of view: {place}");
            var box = Box(player.Layout);
            Check(new Box(0, 0, room.Width, room.Height).Contains(box) && box.Width >= 24 && box.Height >= 24, $"Too small or outside: {place}");
            player.Take();
            // The first click may only select, and a row that moves something wants a double click.
            player.Click(box, 0.25f);
            if (control.Unavailable is not null || control is MenuTab && control.Id == page.ActiveTab)
            {
                Check(player.Take() is null && player.State.Mode == MenuMode.Browse && player.State.Focused?.Id == control.Id, $"Nothing may happen: {place}");
                Explained(place, player.State, room);
                continue;
            }
            switch (control)
            {
                case MenuButton { NeedsDoubleClick: true }:
                    Check(player.Take() is null, $"One click is not enough: {place}");
                    player.Click(box, twice: true);
                    break;
                case MenuButton { SelectsFirst: true }:
                    player.Click(box);
                    break;
                case MenuAmount { Amount: var amount, Maximum: var most }:
                    var (less, more) = MenuLayout.Steps(box);
                    player.Take();
                    player.Click(amount < most ? more : less);
                    break;
                case MenuSlider slider:
                    Check(player.Take() is null, $"The label changes nothing: {place}");
                    player.Click(MenuLayout.Track(box), slider.Value < slider.Maximum ? 1 : 0);
                    break;
                case MenuChoice choice:
                    var (before, after) = MenuLayout.Arrows(box);
                    player.Take();
                    player.Click(choice.Index > 0 ? before : after);
                    break;
                case MenuTextField:
                    Check(player.State.Mode == MenuMode.Edit, $"Nothing to type: {place}");
                    // The text itself needs a keyboard. A click elsewhere accepts it.
                    player.Click(player.Layout.Hints);
                    break;
                case MenuKeyField:
                    Check(player.State.Mode == MenuMode.Listen, $"No key is asked for: {place}");
                    Check(player.Click(player.Layout.Hints).Take() is null && player.State.Mode == MenuMode.Browse, $"A click elsewhere must end it: {place}");
                    continue;
            }
            if (control is MenuButton { Question: not null } and not MenuAmount)
            {
                Check(player.Take() is null && player.State.Mode == MenuMode.Ask, $"No question: {place}");
                Check(player.Click(player.Layout.Cancel).Take() is null && player.State.Mode == MenuMode.Browse, $"The safe answer must end it: {place}");
                player.Click(box, twice: control is MenuButton { NeedsDoubleClick: true });
                player.Click(player.Layout.Confirm);
            }
            Answers(place, control, player.Take());

            bool Hidden(in MenuLayout layout) => region switch
            {
                MenuRegion.Items => !layout.ShowsItems || index < layout.First || index >= layout.End,
                MenuRegion.Beside => !layout.ShowsBeside || index < layout.FirstBeside || index >= layout.BesideEnd,
                _ => false,
            };
            Box Box(in MenuLayout layout) => region switch
            {
                MenuRegion.Tabs => layout.Tab(index),
                MenuRegion.Items => layout.Item(index),
                MenuRegion.Beside => layout.Beside(index),
                MenuRegion.Slots => layout.Slot(index),
                _ => layout.Action(index),
            };
        }
        if (page.Back.Length > 0)
        {
            var player = new Player(page, room);
            Check(player.Click(player.Layout.Back).Take()?.Kind == MenuRequestKind.Close, $"No way back from {name} with the mouse");
        }
    }

    /// <summary>A control that does not work says why, in the same picture that shows its focus.</summary>
    private static void Explained(string name, MenuState state, InterfacePage room)
    {
        if (state.Focused is not { Unavailable: { } reason })
            return;
        Check(reason.Length > 0, $"No reason: {name}");
        var view = new MenuView(new ViewTests.WideMeasure());
        view.Update(state, room);
        Check(view.Marks.ToArray().Any(mark => mark.Text == reason), $"The reason is not shown: {name}");
    }

    private static void Answers(string name, MenuControl control, MenuRequest? request)
    {
        var kind = control switch
        {
            MenuAmount or MenuSwitch or MenuSlider or MenuChoice => MenuRequestKind.Change,
            MenuTextField => MenuRequestKind.Type,
            MenuKeyField => MenuRequestKind.Key,
            _ => MenuRequestKind.Activate,
        };
        // Nothing can change where only one value exists.
        if (control is MenuAmount { Maximum: <= 1 } or MenuChoice { Options.Count: <= 1 })
            Check(request is null, $"{request} from {name}");
        else
            Check(request?.Id == control.Id && request.Kind == kind, $"{request?.ToString() ?? "Nothing"} from {name}");
    }

    private static IEnumerable<(MenuRegion Region, int Index, MenuControl Control)> Everything(MenuPage page) =>
        Regions.SelectMany(region => Menu.Controls(page, region).Select((control, index) => (region, index, control)));

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
