using static WorldsYetUnseen.PlayCheck.GameDriver;

namespace WorldsYetUnseen.PlayCheck;

/// <summary>A kind of world that the checks create.</summary>
/// <param name="Row">Its row in the separate panels.</param>
/// <param name="Kind">Its name on the pages of the new interface.</param>
/// <param name="TakesSeed">Whether the player chooses the seed.</param>
internal sealed record NewWorld(string Row, string Kind, bool TakesSeed)
{
    /// <summary>The panels offer this seed for test worlds. Known places belong to it.</summary>
    internal const string Seed = "42";

    internal static readonly NewWorld FarHorizon = new("New Far Horizon World", "Far Horizon", true);
    internal static readonly NewWorld Coal = new("New Test World", "Ember Seams", true);
    internal static readonly NewWorld Cave = new("New Cave World", "Ember Caves", false);
}

/// <summary>The way through the menus before and in a world. The separate panels and the pages inside the game differ only here.</summary>
internal abstract class GameMenus
{
    protected const double StartSeconds = 30, ReadSeconds = 10;

    /// <summary>What the menu says about the marked world when its save was read.</summary>
    protected abstract string SavedDetail { get; }

    /// <summary>Creates a world on the first menu of the game. The game then loads it.</summary>
    internal abstract void Create(IGame game, NewWorld world);
    /// <summary>Marks the saved world on the first menu of the game. Enter opens it.</summary>
    internal abstract void MarkSaved(IGame game);
    /// <summary>Gives the marked world a name and comes back to it.</summary>
    internal abstract void Rename(IGame game, string name);

    internal void SelectSaved(IGame game)
    {
        MarkSaved(game);
        game.UntilText(SavedDetail, ReadSeconds);
    }

    internal abstract bool IsPaused(IGame game);
    internal abstract void SaveAndLeave(IGame game);
    internal abstract void LeaveUnsaved(IGame game);
    /// <summary>Looks at the keys from the pause menu and comes back.</summary>
    /// <param name="fill">The key that fills terrain.</param>
    internal abstract void ReadControls(IGame game, string fill);

    /// <summary>Chooses a window size in the open settings, such as "1280x720".</summary>
    internal abstract void ChooseWindow(IGame game, string size, Key direction = Key.Right);
    internal abstract bool ShowsWindow(IGame game, string size);
    internal abstract void ChooseBrightness(IGame game, int percent, Key direction = Key.Right);
    internal abstract bool ShowsBrightness(IGame game, int percent);
    /// <summary>Chooses values for the sky and the hills in the open settings.</summary>
    internal abstract void ChooseSky(IGame game, params (string Row, string Value)[] choices);
    /// <summary>Waits in the open settings until the running world shows these effects.</summary>
    internal abstract void ExpectSky(IGame game, string effects);
    internal abstract void ChangeFillKey(IGame game, Key key);

    internal void Pause(IGame game)
    {
        game.Press(Key.Escape);
        UntilPaused(game);
    }

    internal static void Resume(IGame game)
    {
        game.Select("Resume", Key.Up);
        game.Press(Key.Enter);
    }

    internal void OpenSettings(IGame game, Key direction = Key.Down)
    {
        game.Select("Settings", direction);
        game.Press(Key.Enter);
        game.Until(() => ShowsSettings(game), "the settings");
    }

    /// <summary>Saves the settings, which leads back to the pause menu.</summary>
    internal static void Apply(IGame game)
    {
        game.Select("Apply");
        game.Press(Key.Enter);
        game.UntilText("Settings saved");
    }

    /// <summary>Goes back to the pause menu without a change.</summary>
    internal void CloseSettings(IGame game)
    {
        game.Press(Key.Escape);
        UntilPaused(game);
    }

    protected abstract bool ShowsSettings(IGame game);

    protected static void UntilMarked(IGame game, string row) =>
        game.Until(() => MenuText.Selected(game.Sidebar) == row, $"the marked row \"{row}\"");

    private void UntilPaused(IGame game) => game.Until(() => IsPaused(game), "the pause menu");
}

/// <summary>The menus as text in panels over the window.</summary>
internal sealed class PanelMenus : GameMenus
{
    private const string Start = "Free Test World", Title = "WYU paused", Main = "Settings | ";

    protected override string SavedDetail => "Checkpoint generation";

    internal override void Create(IGame game, NewWorld world)
    {
        game.UntilText(Start, StartSeconds);
        game.Select(world.Row, Key.Up);
        game.Press(Key.Enter);
        if (!world.TakesSeed)
            return;
        game.UntilText("Type up to 20 digits");
        game.Press(Key.Enter);
    }

    internal override void MarkSaved(IGame game)
    {
        game.UntilText(Start, StartSeconds);
        game.Select("Continue ");
    }

    internal override void Rename(IGame game, string name)
    {
        game.Press(Key.F2);
        game.UntilText("Name this world");
        // A repeated run finds the name of the first attempt.
        for (var count = 0; count < 24 && !game.Sidebar.Contains("> _", StringComparison.Ordinal); count++)
            game.Press(Key.Backspace);
        game.Type(name);
        game.UntilText($"> {name}_");
        game.Press(Key.Enter);
        game.UntilText("World name saved.");
        game.UntilText($"> Continue {name}");
    }

    internal override bool IsPaused(IGame game) => game.Sidebar.Contains(Title, StringComparison.Ordinal);

    internal override void SaveAndLeave(IGame game)
    {
        game.Select("Save and Leave");
        game.Press(Key.Enter);
    }

    internal override void LeaveUnsaved(IGame game)
    {
        game.Select("Leave");
        game.Press(Key.Enter);
        if (game.TryUntil(() => game.Sidebar.Contains("Leave without saving?", StringComparison.Ordinal), 2))
            game.Press(Key.Enter);
    }

    internal override void ReadControls(IGame game, string fill)
    {
        game.Select("Controls");
        game.Press(Key.Enter);
        game.UntilText("WASD move");
        game.UntilText($"{fill} add terrain");
        game.Press(Key.Escape);
        UntilMarked(game, "Controls");
    }

    internal override void ChooseWindow(IGame game, string size, Key direction) => game.Adjust("Window", size, direction);
    internal override bool ShowsWindow(IGame game, string size) => game.Sidebar.Contains($"Window {size}", StringComparison.Ordinal);
    internal override void ChooseBrightness(IGame game, int percent, Key direction) => game.Adjust("Brightness", $"{percent}%", direction);
    internal override bool ShowsBrightness(IGame game, int percent) => game.Sidebar.Contains($"Brightness {percent}%", StringComparison.Ordinal);

    internal override void ChooseSky(IGame game, params (string Row, string Value)[] choices)
    {
        OpenSky(game);
        foreach (var (row, value) in choices)
            game.Adjust(row, value);
        CloseSky(game);
        game.UntilText("Sky and hills On");
    }

    internal override void ExpectSky(IGame game, string effects)
    {
        OpenSky(game);
        game.UntilText($"Active now: {effects}", ReadSeconds);
        CloseSky(game);
    }

    internal override void ChangeFillKey(IGame game, Key key)
    {
        game.Select("Keys");
        game.Press(Key.Enter);
        game.UntilText("Page 1/");
        game.Press(Key.Right);
        game.UntilText(": World");
        game.Select("Fill: ");
        game.Press(Key.Enter);
        game.UntilText("Press the new key for \"Fill\"");
        game.Press(key);
        game.UntilText($"> Fill: {key}");
        game.Press(Key.Escape);
        game.UntilText("Keys Changed");
    }

    protected override bool ShowsSettings(IGame game) => game.Sidebar.Contains(Main, StringComparison.Ordinal);

    private static void OpenSky(IGame game)
    {
        game.Select("Sky and hills");
        game.Press(Key.Enter);
        game.UntilText("Night sky");
    }

    private void CloseSky(IGame game)
    {
        game.Press(Key.Escape);
        game.Until(() => ShowsSettings(game), "the settings");
    }
}

/// <summary>The pages inside the game, read from the words that it publishes beside them.</summary>
internal sealed class PageMenus : GameMenus
{
    private const string Display = "DISPLAY", Controls = "CONTROLS", World = "WORLD", Open = " (open)";

    protected override string SavedDetail => "Seed ";

    internal override void Create(IGame game, NewWorld world)
    {
        UntilWorldsAreRead(game);
        game.Select("New World");
        game.Press(Key.Enter);
        UntilPage(game, "New World");
        game.Adjust("Kind", world.Kind);
        if (world.TakesSeed)
        {
            game.Select("Seed");
            Write(game, "Seed", NewWorld.Seed);
            UntilMarked(game, $"Seed: {NewWorld.Seed}");
        }
        game.Select("Create world");
        game.Press(Key.Enter);
    }

    internal override void MarkSaved(IGame game)
    {
        UntilWorldsAreRead(game);
        // The list marks its first world. Without one, the mark is on an action.
        game.Until(() => MenuText.Selected(game.Sidebar) is { } row && row != "New World", "a saved world");
    }

    internal override void Rename(IGame game, string name)
    {
        game.Press(Key.F2);
        UntilPage(game, "Rename world");
        Write(game, "Name", name, isOpen: true);
        // The time of the save follows the name.
        game.Until(() => MenuText.Title(game.Sidebar) == "Test worlds" &&
            MenuText.Selected(game.Sidebar)?.StartsWith(name, StringComparison.Ordinal) == true, $"the world \"{name}\"");
    }

    internal override bool IsPaused(IGame game) => MenuText.Title(game.Sidebar) == "Paused";

    internal override void SaveAndLeave(IGame game) => Leave(game, "Save and leave");
    internal override void LeaveUnsaved(IGame game) => Leave(game, "Leave without saving");

    internal override void ReadControls(IGame game, string fill)
    {
        game.Select("Controls");
        game.Press(Key.Enter);
        game.UntilText(Controls + Open);
        OpenKeys(game);
        game.UntilText($"Fill: {fill}");
        game.Press(Key.Escape);
        UntilPage(game, "Settings");
        game.Press(Key.Escape);
        UntilMarked(game, "Controls");
    }

    internal override void ChooseWindow(IGame game, string size, Key direction)
    {
        OpenTab(game, Display);
        game.Adjust("Window", Spaced(size), direction);
    }

    internal override bool ShowsWindow(IGame game, string size) => game.Sidebar.Contains($"Window: {Spaced(size)}", StringComparison.Ordinal);

    internal override void ChooseBrightness(IGame game, int percent, Key direction)
    {
        OpenTab(game, Display);
        game.Adjust("Brightness", $"{percent} %", direction);
    }

    internal override bool ShowsBrightness(IGame game, int percent) => game.Sidebar.Contains($"Brightness: {percent} %", StringComparison.Ordinal);

    internal override void ChooseSky(IGame game, params (string Row, string Value)[] choices)
    {
        OpenTab(game, World);
        foreach (var (row, value) in choices)
            game.Adjust(row, value);
    }

    internal override void ExpectSky(IGame game, string effects)
    {
        OpenTab(game, World);
        // The explanation of the marked row has the effects.
        game.Select("Night sky");
        game.UntilText($"Active now: {effects}", ReadSeconds);
    }

    internal override void ChangeFillKey(IGame game, Key key)
    {
        OpenTab(game, Controls);
        OpenKeys(game);
        game.Select("Fill: ");
        game.Press(Key.Enter);
        UntilMarked(game, "Fill: Press a key");
        game.Press(key);
        UntilMarked(game, $"Fill: {key}");
        game.Press(Key.Escape);
        game.UntilText("Keys: Changed");
    }

    protected override bool ShowsSettings(IGame game) => MenuText.Title(game.Sidebar) == "Settings";

    private static void UntilWorldsAreRead(IGame game)
    {
        UntilPage(game, "Test worlds", StartSeconds);
        game.Until(() => !game.Sidebar.Contains("Reading the worlds", StringComparison.Ordinal), "the list of worlds", ReadSeconds);
    }

    private static void UntilPage(IGame game, string title, double seconds = 4) =>
        game.Until(() => MenuText.Title(game.Sidebar) == title, $"the page \"{title}\"", seconds);

    private static void Leave(IGame game, string answer)
    {
        game.Select("Leave");
        game.Press(Key.Enter);
        UntilPage(game, "Leave the world?");
        game.Select(answer);
        game.Press(Key.Enter);
    }

    /// <summary>Replaces the text of a field and accepts it.</summary>
    private static void Write(IGame game, string field, string text, bool isOpen = false)
    {
        if (!isOpen)
            game.Press(Key.Enter);
        for (var count = 0; count < 24 && !game.TryUntil(() => MenuText.Selected(game.Sidebar) == $"{field}: |", .2); count++)
            game.Press(Key.Backspace);
        game.Type(text);
        UntilMarked(game, $"{field}: {text}|");
        game.Press(Key.Enter);
    }

    private static void OpenTab(IGame game, string tab)
    {
        if (game.Sidebar.Contains(tab + Open, StringComparison.Ordinal))
            return;
        // The tabs are above the rows. The way up from the actions leads over the rows.
        for (var step = 0; step < 24 && !IsTab(); step++)
            game.Press(Key.Up);
        for (var step = 0; step < 5 && MenuText.Selected(game.Sidebar) != tab + Open; step++)
            game.Press(Key.Right);
        UntilMarked(game, tab + Open);

        bool IsTab() => MenuText.Selected(game.Sidebar)?.EndsWith(Open, StringComparison.Ordinal) == true;
    }

    private static void OpenKeys(IGame game)
    {
        game.Select("Keys");
        game.Press(Key.Enter);
        UntilPage(game, "Keys");
        game.Adjust("Group", "World");
    }

    private static string Spaced(string size) => size.Replace("x", " x ", StringComparison.Ordinal);
}
