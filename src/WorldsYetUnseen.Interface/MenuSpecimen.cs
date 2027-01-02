namespace WorldsYetUnseen.Interface;

/// <summary>Every control in every state, for previews and tests.</summary>
public static class MenuSpecimen
{
    public static MenuPage Controls { get; } = new("controls", "Controls")
    {
        Tabs = [new("game", "GAME"), new("picture", "PICTURE"), new("sound", "SOUND"), new("online", "ONLINE") { Unavailable = "This version has no servers." }],
        ActiveTab = "game",
        Items =
        [
            new MenuButton("row", "Basalt") { Icon = Icon.Load, Value = "128 kg", Detail = "Hard rock. Fills holes and builds walls." },
            new MenuButton("locked", "Smelter") { Unavailable = "Needs 4 more steel plates.", Detail = "Turns ore into metal." },
            new MenuSwitch("on", "Autosave", true) { Detail = "Saves every five minutes." },
            new MenuSwitch("off", "Invert the mouse", false),
            new MenuSlider("slider", "Interface size", 125, 100, 200, 25) { Text = "125 %", Detail = "Makes all text and icons larger." },
            new MenuChoice("choice", "Window size", ["1280 x 720", "1920 x 1080", "2560 x 1440"], 1),
            new MenuTextField("text", "World name", "Summit Sea", 24) { Detail = "Up to 24 letters and digits." },
            new MenuKeyField("key", "Dig, mine, interact", "E"),
            new MenuKeyField("refused", "Diagnostics", "F1") { Error = "This key is needed for typing. Choose a function key, for example." },
            new MenuSlider("still", "Brightness", 100, 50, 200, 10) { Text = "100 %", Unavailable = "Only in full screen." },
            new MenuButton("last", "Ochre stone") { Value = "3 kg" },
        ],
        Actions =
        [
            new("use", "Transfer") { Shortcut = new(20, "T") },
            new("equip", "Equip") { Shortcut = new(5, "E"), Unavailable = "This is no tool." },
            new("drop", "Delete") { Shortcut = new(24, "X"), Question = new("Delete the world \"Summit Sea\"? This cannot be undone.", "Delete", "Keep") },
        ],
    };

    /// <summary>The page with the focus on each control in turn, then the states in which a control asks for something.</summary>
    public static IEnumerable<(string Name, MenuState State)> States()
    {
        foreach (var region in Enum.GetValues<MenuRegion>())
        {
            var controls = Menu.Controls(Controls, region);
            for (var index = 0; index < controls.Count; index++)
                yield return (controls[index].Id, At(region, index));
        }
        yield return ("hover", At(MenuRegion.Items, 0) with { Hover = new(MenuSpot.Item, 2) });
        yield return ("editing", Asking("text", MenuMode.Edit) with { Draft = "Summit Sea, the second world", Caret = 10 });
        yield return ("marked", Asking("text", MenuMode.Edit) with { Draft = "Summit Sea", Caret = 10, IsMarked = true });
        yield return ("listening", Asking("key", MenuMode.Listen));
        yield return ("question", At(MenuRegion.Actions, 2) with { Mode = MenuMode.Ask, Asking = Controls.Actions[2] });
        yield return ("question-confirm", At(MenuRegion.Actions, 2) with { Mode = MenuMode.Ask, Asking = Controls.Actions[2], OnConfirm = true });
        yield return ("empty", new(new("empty", "Waypoints") { Empty = "No waypoints yet. Set the first one where you stand.", Actions = [new("new", "Set waypoint here") { Shortcut = new(14, "N") }] }) { Region = MenuRegion.Actions, Focus = 0 });

        static MenuState Asking(string id, MenuMode mode)
        {
            var index = Controls.Items.ToList().FindIndex(control => control.Id == id);
            return At(MenuRegion.Items, index) with { Mode = mode, Asking = Controls.Items[index] };
        }

        static MenuState At(MenuRegion region, int index) => new(Controls) { Region = region, Focus = index };
    }

    /// <summary>The state with its focus in view, as the menu shows it.</summary>
    public static MenuState InView(MenuState state, in InterfacePage room)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.Region != MenuRegion.Items ? state
            : state with { First = Math.Max(0, state.Focus - new MenuLayout(state.Page, room, 0).Rows + 1) };
    }
}
