using Groundwork.Core;
using WorldsYetUnseen.Interface;

namespace WorldsYetUnseen.Client.Tests;

/// <summary>The pages of a paused game with the real settings and keys, played by mouse and keyboard.</summary>
internal static class PauseScreensTests
{
    private static readonly InterfacePage Room = InterfacePage.Fit(1920, 1080);
    private static readonly PauseState Unsaved = new() { LastSave = "2027-01-01 20:15", Unsaved = "12 minutes of play" };

    /// <summary>Applies to memory, and can refuse like a full disk.</summary>
    private sealed class Target : ISettingsTarget
    {
        internal string? Refusal { get; set; }
        internal int Applied { get; private set; }
        public AlphaSettings Current { get; set; } = AlphaSettings.Defaults with { MasterVolume = 0.555f, SizeIndex = 1 };
        public string AppliedNotice => "Settings saved";
        public string? BrightnessNote => null;
        public string? SkyStatus => "stars";
        public bool Fits((int Width, int Height) size) => size.Width < 1600;

        public bool TryApply(AlphaSettings draft, out string? error)
        {
            if ((error = Refusal) is not null)
                return false;
            Check(draft.IsValid, "Only valid settings are applied");
            (Current, Applied) = (draft, Applied + 1);
            return true;
        }
    }

    private sealed class Player
    {
        internal Target Target { get; } = new();
        internal PauseScreens Screens { get; }
        internal PauseState Facts { get; set; } = Unsaved;
        internal MenuState State { get; private set; }

        internal Player()
        {
            Screens = new(Target, static control => control.ToString());
            Screens.Open();
            State = Screens.Show(Facts, Room);
        }

        internal string Text => MenuView.Read(State);

        internal SessionMenuAction Press(MenuKey key, InputControl control = InputControl.None) => Send(MenuEvent.Press(key, (int)control));

        internal SessionMenuAction Click(string id)
        {
            var layout = new MenuLayout(State.Page, Room, State.First);
            var (item, action, tab) = (Find(State.Page.Items), Find(State.Page.Actions), Find(State.Page.Tabs));
            var box = item >= 0 ? layout.Item(item) : action >= 0 ? layout.Action(action) : tab >= 0 ? layout.Tab(tab) : throw new InvalidOperationException($"{id} is not on the page {State.Page.Id}");
            var (x, y) = ((box.Left + 20) * Room.Scale, (box.Top + 10) * Room.Scale);
            return Send(MenuEvent.Down(x, y), MenuEvent.Up(x, y));

            int Find(IEnumerable<MenuControl> controls) => controls.ToList().FindIndex(control => control.Id == id);
        }

        /// <summary>Walks to a row and turns it, both with the arrow keys.</summary>
        internal void Turn(string id, int steps)
        {
            var row = State.Page.Items.ToList().FindIndex(control => control.Id == id);
            Check(row >= 0, $"{id} is not on the page {State.Page.Id}");
            while (State.Focused?.Id != id)
                Press(State.Region == MenuRegion.Tabs || State.Region == MenuRegion.Items && State.Focus < row ? MenuKey.Down : MenuKey.Up);
            for (var step = 0; step < Math.Abs(steps); step++)
                Press(steps < 0 ? MenuKey.Left : MenuKey.Right);
        }

        private SessionMenuAction Send(params MenuEvent[] events)
        {
            var action = Screens.Handle(events);
            if (Screens.IsOpen)
                State = Screens.Show(Facts, Room);
            return action;
        }
    }

    internal static void ApplyCancelAndUndo()
    {
        var player = new Player();
        var before = player.Target.Current;
        player.Click(PausePages.Settings);
        Check(player.State.Page.Actions[0].Unavailable is not null, "Nothing to apply yet");
        player.Click(SettingsPages.Sound);
        player.Turn(nameof(SettingsValues.Effects), -3);
        Check(player.Text.Contains("Effects: 70 %", StringComparison.Ordinal) && player.Target.Current == before, "The draft changes, the game does not");
        player.Press(MenuKey.Escape);
        Check(player.State.Page.Id == "pause" && player.Target is { Applied: 0 } && player.Target.Current == before, "Cancel keeps the settings");

        player.Click(PausePages.Settings);
        player.Click(SettingsPages.Sound);
        Check(player.Text.Contains("Effects: 100 %", StringComparison.Ordinal), "A cancelled change is forgotten");
        player.Turn(nameof(SettingsValues.Effects), -3);
        player.Click(SettingsPages.Undo);
        Check(player.Text.Contains("Effects: 100 %", StringComparison.Ordinal), "Undo");
        player.Turn(nameof(SettingsValues.Effects), -2);
        player.Click(SettingsPages.Apply);
        Check(player.Target.Current == before with { EffectsVolume = 0.8f }, $"Only the touched volume changes: {player.Target.Current}");
        Check(player.State.Page is { Id: "pause", Notice: "Settings saved" }, "Apply closes the page and says so");
        player.Press(MenuKey.Down);
        Check(player.State.Page.Notice.Length == 0, "The notice ends when the player goes on");

        player.Click(PausePages.Settings);
        player.Click(SettingsPages.Standard);
        player.Click(SettingsPages.Apply);
        Check(player.Target.Current == AlphaSettings.Defaults, "Standard settings");
    }

    internal static void AFailedSaveKeepsThePageAndTheSettings()
    {
        var player = new Player();
        var before = player.Target.Current;
        player.Target.Refusal = "Settings could not be saved";
        player.Click(PausePages.Settings);
        player.Turn(nameof(SettingsValues.Brightness), 2);
        player.Click(SettingsPages.Apply);
        Check(player.State.Page is { Id: "settings", Notice: "Settings could not be saved" } && player.Target.Current == before, "The page stays with the reason");
        Check(player.Text.Contains("Brightness: 120 %", StringComparison.Ordinal), "The draft stays for another try");
        player.Target.Refusal = null;
        player.Click(SettingsPages.Apply);
        Check(player.Target.Current == before with { Brightness = 120 }, "The second try works");
    }

    internal static void TheWindowKeepsItsSizeForTheWayBack()
    {
        var player = new Player();
        player.Click(PausePages.Settings);
        Check(((MenuChoice)player.State.Page.Items[0]).Options.SequenceEqual(["960 x 540", "1280 x 720", "Full screen"]), "Only sizes that fit");
        player.Turn(nameof(SettingsValues.Window), 1);
        player.Click(SettingsPages.Apply);
        Check(player.Target.Current is { FullScreen: true, SizeIndex: 1 }, "Full screen");
        player.Click(PausePages.Settings);
        player.Turn(nameof(SettingsValues.Window), -1);
        player.Click(SettingsPages.Apply);
        Check(player.Target.Current is { FullScreen: false, SizeIndex: 1 }, "Back to the same size");

        // Another display became too small for the size in use. It must not change because the page opens.
        player.Target.Current = player.Target.Current with { SizeIndex = 2 };
        player.Click(PausePages.Settings);
        Check(player.Text.Contains("Window: 1600 x 900", StringComparison.Ordinal) && player.State.Page.Actions[0].Unavailable is not null, "The size in use is listed");
    }

    internal static void TheLookChangesAtOnceAndComesBack()
    {
        var player = new Player();
        player.Click(PausePages.Settings);
        player.Click(SettingsPages.Interface);
        Check(player.State.Page.Items.Count == 3, "Settings without an effect in the game are left out");
        player.Turn(nameof(SettingsValues.Size), 2);
        player.Turn(nameof(SettingsValues.HighContrast), 1);
        Check(player.Screens.Look is { Size: 150, HighContrast: true } && player.Target.Current.Interface is null, "The draft shows at once");
        player.Press(MenuKey.Escape);
        Check(player.Screens.Look == InterfaceSettings.Standard, "Cancel takes the look back");

        // The mouse holds the slider: a new size would move it away.
        player.Click(PausePages.Settings);
        player.Click(SettingsPages.Interface);
        var layout = new MenuLayout(player.State.Page, Room, 0);
        var track = MenuLayout.Track(layout.Item(0));
        var (x, y) = ((track.Right - 2) * Room.Scale, (track.Top + 10) * Room.Scale);
        player.Screens.Handle([MenuEvent.Down(x, y)]);
        player.Screens.Show(player.Facts, Room);
        Check(player.Screens.Look.Size == 100, "The size waits for the release");
        player.Screens.Handle([MenuEvent.Up(x, y)]);
        player.Screens.Show(player.Facts, Room);
        Check(player.Screens.Look.Size == 200, "The release shows the new size");
    }

    internal static void KeysFollowTheSameDraft()
    {
        var player = new Player();
        player.Click(PausePages.Controls);
        Check(player.State.Page.ActiveTab == SettingsPages.Controls, "Controls lead to the keys");
        player.Click(SettingsPages.Keys);
        player.Turn(KeysPages.Group, 1);
        Check(player.Text.Contains("Group: World", StringComparison.Ordinal), "The next group");

        Assign(player, GameKey.Scan, InputControl.Enter);
        Check(player.State.Focused is { Id: nameof(GameKey.Scan), Error: { } refused } && refused.Contains("reserved", StringComparison.Ordinal), "A reserved key is refused with its reason");
        player.Press(MenuKey.Down);
        Check(player.State.Page.Items.All(item => item.Error is null), "The reason ends when the player goes on");

        Assign(player, GameKey.Scan, InputControl.Q);
        Check(player.State.Page.Items.Count(item => item.Error is not null) == 2, "Both actions show the conflict");
        player.Press(MenuKey.Escape);
        Check(player.State.Page is { Id: "settings" } page && page.Actions[0].Unavailable?.Contains("Q is set for", StringComparison.Ordinal) == true, "A conflict cannot be applied");
        player.Click(SettingsPages.Keys);
        player.Turn(KeysPages.Group, 1);
        Select(player, GameKey.Scan);
        player.Click(KeysPages.StandardKey);
        Assign(player, GameKey.Scan, InputControl.K);
        player.Press(MenuKey.Escape);
        player.Click(SettingsPages.Apply);
        Check(player.Target.Current.KeyMap[GameKey.Scan] == InputControl.K && player.Target.Current.KeyMap[GameKey.Fill] == InputControl.Q, "The new key is applied");

        static void Select(Player player, GameKey key) => player.Turn(key.ToString(), 0);
        static void Assign(Player player, GameKey key, InputControl control)
        {
            while (player.State.Focused?.Id != KeysPages.Group)
                player.Press(MenuKey.Up);
            Select(player, key);
            player.Press(MenuKey.Enter, InputControl.Enter);
            player.Press(control == InputControl.Enter ? MenuKey.Enter : MenuKey.Other, control);
        }
    }

    internal static void LeavingAsksOnlyWhenSomethingIsLost()
    {
        var player = new Player();
        Check(player.Click(PausePages.Leave) == SessionMenuAction.None && player.Text.Contains("> Save and leave", StringComparison.Ordinal), "The question starts on the safe answer");
        player.Press(MenuKey.Down);
        Check(player.Text.Contains("This is lost for good: 12 minutes of play", StringComparison.Ordinal), "It names what would be lost");
        player.Press(MenuKey.Escape);
        Check(player is { State.Page.Id: "pause", Screens.IsOpen: true }, "Escape stays");
        player.Click(PausePages.Leave);
        Check(player.Click(PausePages.LeaveUnsaved) == SessionMenuAction.Leave && !player.Screens.IsOpen, "Leave without saving");

        player = new();
        player.Click(PausePages.Leave);
        Check(player.Click(PausePages.SaveAndLeave) == SessionMenuAction.SaveAndLeave, "Save and leave");
        player.Facts = Unsaved with { Saving = PauseSaving.Leave };
        player.Press(MenuKey.Down);
        Check(player.State.Page.Id == "pause" && player.Press(MenuKey.Enter) == SessionMenuAction.None, "A running save blocks everything else");
        Check(player.Press(MenuKey.Escape) == SessionMenuAction.CancelPendingLeave && player.Screens.IsOpen, "Escape only cancels the way out");
        player.Facts = Unsaved with { Saving = PauseSaving.Stay };
        player.Press(MenuKey.Down);
        Check(player.Press(MenuKey.Escape) == SessionMenuAction.None && player.Screens.IsOpen, "A save that stays open cannot be escaped");
        player.Facts = new() { LastSave = "2027-01-01 20:30" };
        player.Press(MenuKey.Down);
        Check(player.Click(PausePages.Leave) == SessionMenuAction.Leave, "Nothing is lost, so nothing is asked");

        player = new() { Facts = Unsaved with { CannotSave = "This recovered world is read-only." } };
        player.Press(MenuKey.Down);
        Check(player.Click(PausePages.Save) == SessionMenuAction.None, "A read-only world is not saved");
        player.Click(PausePages.Leave);
        Check(!player.Text.Contains("Save and leave", StringComparison.Ordinal), "No offer that cannot work");
        Check(player.Click(PausePages.Resume) == SessionMenuAction.None && player.State.Page.Id == "pause", "Stay returns to the pause");
        Check(player.Press(MenuKey.Escape) == SessionMenuAction.Resume && !player.Screens.IsOpen, "Escape resumes");
    }

    internal static void PlayTimesAreWords()
    {
        foreach (var (ticks, text) in new[] { (0UL, "less than a minute of play"), (3599UL, "less than a minute of play"), (3600UL, "1 minute of play"), (3600UL * 119, "119 minutes of play"), (3600UL * 125, "2 h 5 min of play") })
            Check(PauseScreens.DescribePlay(ticks) == text, $"{ticks}: {PauseScreens.DescribePlay(ticks)}");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
