namespace WorldsYetUnseen.Interface;

/// <summary>Pause, settings and keys in every state, for previews and tests.</summary>
public static class SettingsSpecimen
{
    private const string Time = "2027-01-01 20:15";

    public static IReadOnlyList<string> Tabs { get; } = [SettingsPages.Display, SettingsPages.Interface, SettingsPages.Sound, SettingsPages.Controls, SettingsPages.World];

    public static SettingsState Settings { get; } = new(new(), new()) { Windows = ["960 x 540", "1280 x 720", "1600 x 900", "Full screen"] };

    public static KeysState Keys { get; } = new(["Movement", "World", "Building", "Inventory", "Workbench", "Waypoints and spectator", "Craft", "General"], 1,
    [
        new("Dig", "Dig, mine, interact", "E", "E"), new("Fill", "Fill", "F", "Q") { Conflict = "Scan" }, new("HoleSize", "Small or large hole", "H", "H"),
        new("FirstMaterial", "Fill with basalt", "1", "1"), new("SecondMaterial", "Fill with ochre stone", "2", "2"), new("Scan", "Scan", "F", "F") { Conflict = "Fill" },
        new("Flight", "Flight", "F6", "F6"), new("UseDevice", "Use a device", "U", "U"), new("Inventory", "Inventory", "I", "I"), new("Waypoints", "Waypoints", "Page Down", "M"),
    ]) { Changed = true };

    /// <summary>Every page, with the row that has the focus.</summary>
    public static IEnumerable<(string Name, MenuPage Page, string? Row)> Pages()
    {
        var unsaved = new PauseState { LastSave = Time, Unsaved = "12 minutes since the last save" };
        yield return ("pause", PausePages.PausePage(unsaved), null);
        yield return ("pause-save", PausePages.PausePage(new() { LastSave = Time }), PausePages.Save);
        yield return ("pause-saving", PausePages.PausePage(unsaved with { Saving = PauseSaving.Leave }), PausePages.Leave);
        yield return ("pause-read-only", PausePages.PausePage(unsaved with { LastSave = "", CannotSave = "This recovered world is read-only." }), PausePages.Save);
        yield return ("leave", PausePages.LeavePage(unsaved), PausePages.LeaveUnsaved);
        yield return ("leave-read-only", PausePages.LeavePage(unsaved with { CannotSave = "This recovered world is read-only." }), null);

        foreach (var tab in Tabs)
            yield return ($"settings-{tab}", SettingsPages.SettingsPage(Settings with { Tab = tab }), null);
        yield return ("settings-edited", SettingsPages.SettingsPage(Settings with
        {
            Tab = SettingsPages.Interface, Draft = new() { Size = 150, HighContrast = true, Hud = HudMode.Essential }, Notice = "Settings could not be saved",
        }), null);
        yield return ("settings-opacity", SettingsPages.SettingsPage(Settings with { Tab = SettingsPages.Interface, Draft = new() { HighContrast = true } }), nameof(SettingsValues.Opacity));
        yield return ("settings-rain", SettingsPages.SettingsPage(Settings with { Tab = SettingsPages.World, Draft = new() { Rain = true, Clouds = 1 } }), nameof(SettingsValues.Rain));
        yield return ("settings-conflict", SettingsPages.SettingsPage(Settings with
        {
            Tab = SettingsPages.Controls, StandardKeys = false, KeysEdited = true, KeyConflict = "F is set for \"Fill\" and \"Scan\". Change one under Keys.",
        }), null);

        yield return ("keys", KeysPages.KeysPage(Keys), null);
        yield return ("keys-conflict", KeysPages.KeysPage(Keys with { Selected = "Fill" }), "Fill");
        yield return ("keys-refused", KeysPages.KeysPage(Keys with { Selected = "Dig", Refused = "Dig", Reason = "This key is reserved. Choose another one." }), "Dig");
    }
}
