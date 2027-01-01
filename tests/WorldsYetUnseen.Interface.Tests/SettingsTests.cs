using static WorldsYetUnseen.Interface.Tests.Program;

namespace WorldsYetUnseen.Interface.Tests;

internal static class SettingsTests
{
    private static readonly InterfacePage Wide = InterfacePage.Fit(1920, 1080);

    internal static void EverySettingCanBeChangedByItsRow()
    {
        var changed = new HashSet<string>();
        foreach (var tab in SettingsSpecimen.Tabs)
        {
            var state = SettingsSpecimen.Settings with { Tab = tab };
            var page = SettingsPages.SettingsPage(state);
            foreach (var item in page.Items)
            {
                Check(item.Detail.Length > 0 || item is MenuSlider && tab == SettingsPages.Sound, $"{item.Id} explains itself");
                if (item is MenuButton)
                    continue;
                // The menu turns it, the change reaches the draft, and the page shows it.
                var menu = new Menu();
                menu.Show(page, Wide);
                menu.Select(item.Id);
                menu.Show(page, Wide);
                var request = menu.Handle([MenuEvent.Press(MenuKey.Right)]);
                if (request.Count == 0)
                {
                    menu.Show(page, Wide);
                    request = menu.Handle([MenuEvent.Press(MenuKey.Left)]);
                }
                Check(request is [{ Kind: MenuRequestKind.Change }], $"{item.Id} changes");
                var draft = SettingsPages.Change(state.Draft, request[0]);
                Check(draft != state.Draft, $"{item.Id} reaches the draft");
                Check(!SettingsPages.SettingsPage(state with { Draft = draft }).Items.Single(entry => entry.Id == item.Id).Equals(item), $"{item.Id} shows its new value");
                changed.Add(item.Id);
            }
        }
        var all = typeof(SettingsValues).GetProperties().Select(property => property.Name).Where(name => name != "EqualityContract").ToHashSet();
        Check(changed.SetEquals(all), $"Without a row: {string.Join(' ', all.Except(changed))}");
    }

    internal static void ApplyNeedsAChangeWithoutAConflict()
    {
        var same = SettingsSpecimen.Settings;
        Check(Apply(same) is not null && SettingsPages.SettingsPage(same).Back == "Back", "Nothing to apply");
        Check(Apply(same with { Draft = new() { Size = 125 } }) is null && Apply(same with { KeysEdited = true }) is null, "A change can be applied");
        var conflict = same with { KeysEdited = true, KeyConflict = "Two actions" };
        Check(Apply(conflict) == "Two actions" && SettingsPages.SettingsPage(conflict).Back == "Cancel", "A conflict cannot be saved");

        static string? Apply(SettingsState state) => SettingsPages.SettingsPage(state).Actions.Single(action => action.Id == SettingsPages.Apply).Unavailable;
    }

    internal static void TheSizeChangesWhileThePageIsOpen()
    {
        var menu = new Menu();
        var state = SettingsSpecimen.Settings with { Tab = SettingsPages.Interface };
        menu.Show(SettingsPages.SettingsPage(state), Room());
        // Up to the largest size and back, with the keys alone.
        foreach (var (key, end) in new[] { (MenuKey.Right, 200), (MenuKey.Left, 100) })
        {
            while (state.Draft.Size != end)
            {
                var request = menu.Handle([MenuEvent.Press(key)]);
                Check(request is [{ Kind: MenuRequestKind.Change }], $"Stuck at {state.Draft.Size} %");
                state = state with { Draft = SettingsPages.Change(state.Draft, request[0]) };
                var shown = menu.Show(SettingsPages.SettingsPage(state), Room());
                var layout = new MenuLayout(shown.Page, Room(), shown.First);
                Check(shown.Focused?.Id == nameof(SettingsValues.Size) && shown.Focus >= layout.First && shown.Focus < layout.End, "The row stays selected and in view");
            }
        }

        InterfacePage Room() => InterfacePage.Fit(1920, 1080, 1, state.Draft.Size / 100f);
    }

    internal static void TheOpacityReachesThePanels()
    {
        var standard = InterfacePage.Fit(1920, 1080).Palette;
        Check(ReferenceEquals(standard, Palette.Standard), "The standard");
        var dense = InterfacePage.Fit(1920, 1080, opacity: 100).Palette;
        Check(dense.Panel.Alpha == 255 && dense.Menu.Alpha == 255 && standard.Menu.Alpha > standard.Panel.Alpha, "Solid panels");
        Check(ReferenceEquals(Palette.WithOpacity(0), standard) && ReferenceEquals(Palette.WithOpacity(900), dense), "Wrong values stay readable");
    }

    internal static void LeavingNamesWhatIsLostAndStartsSafe()
    {
        var unsaved = new PauseState { LastSave = "earlier", Unsaved = "12 minutes" };
        var menu = new Menu();
        var leave = menu.Show(PausePages.LeavePage(unsaved), Wide);
        Check(leave.Focused?.Id == PausePages.SaveAndLeave && leave.Page.Items[1].Detail.Contains("12 minutes", StringComparison.Ordinal), "Saving comes first");
        var locked = new Menu().Show(PausePages.LeavePage(unsaved with { CannotSave = "read-only" }), Wide);
        Check(locked.Focused?.Id == PausePages.Resume, "Without a save, staying comes first");
    }

    internal static void ARunningSaveLocksThePause()
    {
        var state = new PauseState { LastSave = "earlier" };
        foreach (var (saving, back) in new[] { (PauseSaving.No, true), (PauseSaving.Stay, false), (PauseSaving.Leave, true) })
        {
            var page = PausePages.PausePage(state with { Saving = saving });
            Check(page.Items.All(item => item.Unavailable is null == (saving == PauseSaving.No)), $"{saving}: rows");
            var menu = new Menu();
            menu.Show(page, Wide);
            Check(menu.Handle([MenuEvent.Press(MenuKey.Escape)]).Count == 1 == back, $"{saving}: Escape");
        }
        foreach (var item in PausePages.PausePage(state).Items)
        {
            var view = new MenuView(new ViewTests.WideMeasure());
            view.Update(StartSpecimen.Show(PausePages.PausePage(state), item.Id, Wide), Wide);
            Check(view.Mirror.Contains("earlier", StringComparison.Ordinal), $"The last save is visible on {item.Id}");
        }
    }
}
