using System.Text;
using Groundwork.Core;
using WorldsYetUnseen.Interface;
using WorldsYetUnseen.PlayCheck;
using static WorldsYetUnseen.PlayCheck.GameDriver;

namespace WorldsYetUnseen.Client.Tests;

/// <summary>The play check drives the real pages of the new interface, so a changed page is found before a run on the reference machine.</summary>
internal static class PlayCheckMenuTests
{
    private static readonly GameMenus Menus = new PageMenus();

    internal static void WorldsAreCreatedOpenedAndNamed()
    {
        // The names of the game and the order of its list.
        ValueList<WorldKind> kinds = [new("Ember Seams", ""), new("Far Horizon", ""), new("Summit Sea", ""), new("Ember Caves", "", 42)];
        Create(NewWorld.Coal, "create:0::42");
        Create(NewWorld.FarHorizon, "create:1::42");
        Create(NewWorld.Cave, "create:3::");

        var worlds = new StartScreensTests.Library(new WorldEntry("a", "") { Saved = "2027-01-01 20:15" }, new WorldEntry("b", "Beta")) { Title = "Test worlds" };
        using var game = new PageGame(worlds);
        Menus.SelectSaved(game);
        Menus.Rename(game, "testwelt");
        Menus.SelectSaved(game);
        Menus.Rename(game, "other");
        // A repeated run finds the name of the first attempt.
        Menus.Rename(game, "other");
        Menus.SelectSaved(game);
        game.Press(Key.Enter);
        game.Until(() => game.Started, "the open world");
        Check(worlds.Log == "rename:a:testwelt rename:a:other open:a", worlds.Log);

        void Create(NewWorld world, string expected)
        {
            var library = new StartScreensTests.Library { Title = "Test worlds", Kinds = kinds };
            using var start = new PageGame(library);
            Menus.Create(start, world);
            start.Until(() => start.Started, "the new world");
            Check(library.Log == expected, library.Log);
        }
    }

    internal static void SettingsAreChosenAndSaved()
    {
        using var game = new PageGame(new PauseScreensTests.Target { Current = AlphaSettings.Defaults, SkyStatus = "Active now: stars, clouds (high quality)" });
        Menus.Pause(game);
        Menus.ReadControls(game, fill: "Q");
        Menus.OpenSettings(game);
        Menus.ChooseWindow(game, "1280x720");
        Check(Menus.ShowsWindow(game, "1280x720") && !Menus.ShowsWindow(game, "960x540"), "The chosen size is shown");
        Menus.ChooseBrightness(game, 150);
        Check(Menus.ShowsBrightness(game, 150), "The chosen brightness is shown");
        Menus.ChooseBrightness(game, 100, Key.Left);
        Menus.ChooseSky(game, ("Clouds", "High"), ("Distant hills", "On"), ("Tree and rock shadows", "On"));
        Menus.ExpectSky(game, "stars, clouds (high quality)");
        Menus.ChangeFillKey(game, Key.K);
        GameMenus.Apply(game);
        var saved = game.Settings;
        Check(Menus.IsPaused(game) && saved is { SizeIndex: 1, FullScreen: false, Brightness: 100, Sky: { Clouds: CloudEffect.High, DistantHills: true, PropShadows: true } } &&
            saved.KeyMap[GameKey.Fill] == InputControl.K, $"{saved}");
        Menus.ReadControls(game, fill: "K");

        Menus.OpenSettings(game, Key.Up);
        Menus.ChooseWindow(game, "Full screen");
        GameMenus.Apply(game);
        Check(game.Settings.FullScreen, "Full screen");
        Menus.OpenSettings(game, Key.Up);
        Menus.ChooseWindow(game, "1280x720", Key.Left);
        GameMenus.Apply(game);
        Check(!game.Settings.FullScreen && game.Settings.SizeIndex == 1, "Back in the window");

        Menus.OpenSettings(game);
        Menus.ChooseBrightness(game, 120);
        Menus.CloseSettings(game);
        Check(game.Settings.Brightness == 100, "Closing keeps the settings");
        GameMenus.Resume(game);
        Check(!Menus.IsPaused(game), "The game goes on");
    }

    internal static void LeavingSavesOrNot()
    {
        using (var game = new PageGame(new PauseScreensTests.Target()))
        {
            Menus.Pause(game);
            Menus.SaveAndLeave(game);
            Check(game.Action == SessionMenuAction.SaveAndLeave, $"{game.Action}");
        }
        using (var game = new PageGame(new PauseScreensTests.Target()))
        {
            Menus.Pause(game);
            Menus.LeaveUnsaved(game);
            Check(game.Action == SessionMenuAction.Leave, $"{game.Action}");
        }
    }

    /// <summary>The pages of the game without a window: keys go in, and the words for scripts come out.</summary>
    private sealed class PageGame : IGame
    {
        private static readonly InterfacePage Room = InterfacePage.Fit(1280, 720);
        private static readonly PauseState Facts = new() { Unsaved = "12 minutes of play" };
        private readonly StartScreens? _start;
        private readonly PauseScreens? _pause;
        private readonly PauseScreensTests.Target? _target;

        internal PageGame(IWorldLibrary worlds)
        {
            _start = new(new TestGames(worlds), null, static control => control.ToString());
            Round([]);
        }

        internal PageGame(PauseScreensTests.Target target) => (_target, _pause) = (target, new(target, static control => control.ToString()));

        internal bool Started { get; private set; }
        internal SessionMenuAction Action { get; private set; }
        internal AlphaSettings Settings => _target!.Current;

        public string Sidebar { get; private set; } = "";
        public string Performance => "";
        public string Console => "";
        public (int Width, int Height) ClientSize => (1280, 720);
        public (int Width, int Height) MonitorSize => (1920, 1080);
        public (double Scale, bool Physical) Display => (1, true);

        public void Send(Key key, bool down)
        {
            if (!down)
                return;
            if (_pause is { IsOpen: false })
            {
                Check(key == Key.Escape, $"{key} reaches the world");
                _pause.Open();
                Round([]);
                return;
            }
            var press = key switch
            {
                Key.Up => MenuEvent.Press(MenuKey.Up, (int)InputControl.Up),
                Key.Down => MenuEvent.Press(MenuKey.Down, (int)InputControl.Down),
                Key.Left => MenuEvent.Press(MenuKey.Left, (int)InputControl.Left),
                Key.Right => MenuEvent.Press(MenuKey.Right, (int)InputControl.Right),
                Key.Enter => MenuEvent.Press(MenuKey.Enter, (int)InputControl.Enter),
                Key.Escape => MenuEvent.Press(MenuKey.Escape, (int)InputControl.Escape),
                Key.Backspace => MenuEvent.Press(MenuKey.Backspace, (int)InputControl.Backspace),
                Key.F2 => MenuEvent.Press(MenuKey.Other, (int)InputControl.F2),
                _ => MenuEvent.Press(MenuKey.Other, key == Key.K ? (int)InputControl.K : 0),
            };
            // Letters and digits also bring their character.
            Round((int)key is >= 0x30 and <= 0x5A ? [press, MenuEvent.Type(Rune.ToLowerInvariant(new((char)key)))] : [press]);
        }

        public void Wait(int milliseconds)
        {
            if (_start is { IsWorking: true })
                Thread.Sleep(1);
            Round([]);
        }

        private void Round(MenuEvent[] events)
        {
            if (_start is not null && !Started)
            {
                Started = _start.Handle(events) == StartAction.World;
                Sidebar = MenuView.Read(_start.Show(Room));
            }
            else if (_pause is { IsOpen: true })
            {
                var action = _pause.Handle(events);
                if (action != SessionMenuAction.None)
                    Action = action;
                Sidebar = _pause.IsOpen ? MenuView.Read(_pause.Show(Facts, Room)) : "";
            }
        }

        public void Turn(double yaw, double pitch) => throw new NotSupportedException();
        public Picture Capture() => throw new NotSupportedException();
        public int? WaitForExit(int milliseconds) => throw new NotSupportedException();
        public void RequestClose() => throw new NotSupportedException();
        public void Dispose() => _start?.SettleAsync().GetAwaiter().GetResult();
    }

    /// <summary>As in the play check, the game only has the folder of the test worlds.</summary>
    private sealed class TestGames(IWorldLibrary worlds) : IStartLibrary
    {
        public IWorldLibrary Worlds => worlds;
        public IWorldLibrary TestWorlds => worlds;
        public ValueList<MissionStep> Briefing => [];
        public LastGame? FindLast() => null;
        public ValueList<MissionEntry> ReadMissions() => [];
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
