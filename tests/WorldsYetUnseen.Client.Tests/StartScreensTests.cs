using Groundwork.Core;
using WorldsYetUnseen.Interface;

namespace WorldsYetUnseen.Client.Tests;

/// <summary>The pages before a world over worlds in memory, played by mouse and keyboard.</summary>
internal static class StartScreensTests
{
    private const string Time = "2027-01-01 20:15";
    private static readonly InterfacePage Room = InterfacePage.Fit(1920, 1080);

    internal sealed class Library(params WorldEntry[] worlds) : IWorldLibrary
    {
        private int _running;
        internal List<WorldEntry> Here { get; } = [.. worlds];
        internal List<WorldEntry> Trash { get; } = [];
        internal List<string> Calls { get; } = [];
        internal WorldStep Opening { get; set; } = new(WorldOpening.Ready);
        internal WorldStep Answered { get; set; } = new(WorldOpening.Ready);
        internal ManualResetEventSlim Gate { get; } = new(true);
        internal int PageSize { get; init; } = 32;
        private int _read;

        public string Title { get; init; } = "Worlds";
        public ValueList<WorldKind> Kinds { get; init; } = StartSpecimen.Kinds;

        // Two calls at the same time could meet at the files of one world.
        private T Call<T>(string name, Func<T> work)
        {
            Check(Interlocked.Increment(ref _running) == 1, $"{name} runs beside another call");
            try
            {
                Gate.Wait();
                lock (Calls)
                    Calls.Add(name);
                return work();
            }
            finally { Interlocked.Decrement(ref _running); }
        }

        internal string Log { get { lock (Calls) return string.Join(' ', Calls.Where(static call => !call.StartsWith("list", StringComparison.Ordinal) && !call.StartsWith("inspect", StringComparison.Ordinal))); } }
        internal bool Called(string name) { lock (Calls) return Calls.Contains(name); }

        private static WorldEntry Plain(WorldEntry world) => new(world.Id, world.Name) { Saved = world.Saved };

        public WorldShelf List(bool deleted, string keep) => Call("list", () =>
        {
            _read = 0;
            return Part(deleted);
        });

        public WorldShelf ListMore(bool deleted) => Call("more", () => Part(deleted));

        private WorldShelf Part(bool deleted)
        {
            var all = deleted ? Trash : Here;
            WorldEntry[] part = [.. all.Skip(_read).Take(PageSize).Select(Plain)];
            _read += part.Length;
            return new([.. part], _read < all.Count, !deleted && Trash.Count > 0);
        }

        public WorldEntry Inspect(bool deleted, WorldEntry world) => Call($"inspect:{world.Id}", () =>
            (deleted ? Trash : Here).First(entry => entry.Id == world.Id) with { Condition = WorldCondition.Good, Profile = "Far Horizon", Seed = 7 });

        public WorldNews Rename(string id, string name) => Call($"rename:{id}:{name}", () =>
        {
            Here[Here.FindIndex(entry => entry.Id == id)] = new(id, name);
            return new WorldNews(id, "World name saved.");
        });

        public WorldNews Copy(string id) => Call($"copy:{id}", () =>
        {
            var copy = $"copy{(Here.Any(static entry => entry.Id == "copy") ? "2" : "")}";
            Here.Add(new(copy, "Copy"));
            return new WorldNews(copy, "Copied.");
        });

        public WorldNews Delete(string id) => Call($"delete:{id}", () => Move(Here, Trash, id, new(id, "Deleted.")));
        public WorldNews Restore(string id) => Call($"restore:{id}", () => Move(Trash, Here, id, new(id, "Restored.")));

        private static WorldNews Move(List<WorldEntry> from, List<WorldEntry> to, string id, WorldNews news)
        {
            to.Add(from.First(entry => entry.Id == id));
            from.RemoveAll(entry => entry.Id == id);
            return news;
        }

        public ulong DrawSeed(int kind) => Call("seed", () => 4711UL);
        public WorldStep Create(int kind, string name, ulong? seed) => Call($"create:{kind}:{name}:{seed}", () => Opening);
        public WorldStep Open(string id) => Call($"open:{id}", () => Opening);
        public WorldStep Answer(string answer) => Call($"answer:{answer}", () => Answered);
        public void Close() => Call("close", () => 0);
        public void Dispose() { }
    }

    private sealed class Games(Library worlds) : IStartLibrary
    {
        internal Library Real { get; } = worlds;
        internal Library Test { get; } = new(new WorldEntry("t1", "Trial")) { Title = "Test worlds" };
        internal LastGame? Last { get; set; }
        public IWorldLibrary Worlds => Real;
        public IWorldLibrary TestWorlds => Test;
        public ValueList<MissionStep> Briefing => [new("Dig", "Step one."), new("Fly", "Step two.")];
        public LastGame? FindLast() => Last;
        public ValueList<MissionEntry> ReadMissions() => [new("0", "Rescue", "All of it.", Time), new("1", "Short", "The end of it."), new(StartPages.TestWorlds, "Test worlds", "Apart.")];
    }

    private sealed class Target : ISettingsTarget
    {
        public AlphaSettings Current { get; private set; } = AlphaSettings.Defaults;
        public string AppliedNotice => "Settings saved";
        public string? BrightnessNote => null;
        public string? SkyStatus => null;
        public bool Fits((int Width, int Height) size) => true;

        public bool TryApply(AlphaSettings draft, out string? error)
        {
            (Current, error) = (draft, null);
            return true;
        }
    }

    private sealed class Player
    {
        internal Games Games { get; }
        internal StartScreens Screens { get; }
        internal MenuState State { get; private set; } = null!;
        internal StartAction Action { get; private set; }

        internal Player(Library worlds, LastGame? last = null, bool settings = true, string notice = "")
        {
            Games = new(worlds) { Last = last };
            Screens = new(Games, settings ? new Target() : null, static control => control.ToString(), notice);
            // As in the game, the first page waits for the last save.
            Screens.FindLastAsync().GetAwaiter().GetResult();
            Settle();
        }

        internal string Page => State.Page.Id;
        internal string Text => MenuView.Read(State);

        /// <summary>Plays rounds without input until every file is read.</summary>
        internal void Settle()
        {
            for (var round = 0; ; round++)
            {
                Send();
                if (!Screens.IsWorking || Action != StartAction.None)
                    return;
                Check(round < 5000, "The pages never become ready");
                Thread.Sleep(1);
            }
        }

        internal void Send(params MenuEvent[] events)
        {
            Action = Screens.Handle(events);
            State = Screens.Show(Room);
        }

        internal void Press(MenuKey key, InputControl control = InputControl.None)
        {
            Send(MenuEvent.Press(key, (int)control));
            Settle();
        }

        internal void Type(string text)
        {
            Check(Screens.WantsText, "The page wants no text");
            Send([.. text.EnumerateRunes().Select(MenuEvent.Type)]);
            Press(MenuKey.Enter);
        }

        internal void Click(string id)
        {
            var layout = new MenuLayout(State.Page, Room, State.First);
            var (item, action) = (Find(State.Page.Items), Find(State.Page.Actions));
            Check(item >= 0 || action >= 0, $"{id} is not on the page {Page}");
            var box = item >= 0 ? layout.Item(item) : layout.Action(action);
            var (x, y) = ((box.Left + 20) * Room.Scale, (box.Top + 10) * Room.Scale);
            Send(MenuEvent.Down(x, y), MenuEvent.Up(x, y));
            Settle();

            int Find(IEnumerable<MenuControl> controls) => controls.ToList().FindIndex(control => control.Id == id);
        }

        internal void Confirm()
        {
            Press(MenuKey.Right);
            Press(MenuKey.Enter);
        }
    }

    private static Library Two() => new(new WorldEntry("a", "Alpha") { Saved = Time }, new WorldEntry("b", "Beta") { Saved = Time });

    internal static void ContinueGoesOnWithTheLastGame()
    {
        var player = new Player(new());
        Check(player.State.Focused?.Id == StartPages.NewWorld, "Without a save the first row is a new world");

        player = new(Two(), new(new("Beta", Time), "b"));
        Check(player.State.Focused?.Id == StartPages.Continue && player.Text.Contains("Beta", StringComparison.Ordinal), "Continue has the focus and names the world");
        player.Press(MenuKey.Enter);
        Check(player.Action == StartAction.World && player.Games.Real.Log == "open:b" && ReferenceEquals(player.Screens.Library, player.Games.Real), "Continue opens the world");

        player = new(Two(), new(new("Rescue", Time), null));
        player.Press(MenuKey.Enter);
        Check(player is { Action: StartAction.Mission, Screens.Mission: 0 }, "Continue goes on with the mission");

        player = new(Two(), notice: "The mission cannot be loaded.");
        Check(player.State.Page.Notice.Length > 0, "The reason of the last failure shows");
        player.Press(MenuKey.Escape);
        Check(player.Action == StartAction.None && player.Page == "start", "Escape never leaves the game");
        player.Click(StartPages.Exit);
        Check(player.Action == StartAction.Exit, "Exit");
    }

    internal static void WorldsAreNamedCopiedAndDeleted()
    {
        var player = new Player(Two());
        var worlds = player.Games.Real;
        player.Click(StartPages.Worlds);
        Check(player.State.Selected?.Id == StartPages.RowOf("a") && player.Text.Contains("Seed 7", StringComparison.Ordinal), $"The first world shows its details: {player.Text}");
        Check(!worlds.Called("inspect:b"), "Only the selected world is read");
        player.Press(MenuKey.Down);
        Check(worlds.Called("inspect:b"), "The next one is read when it is selected");

        player.Press(MenuKey.Other, InputControl.F2);
        Check(player.Page == "rename" && player.Screens.WantsText, "F2 starts to type at once");
        player.Press(MenuKey.Escape);
        Check(player.Page == "worlds" && worlds.Log.Length == 0, "Escape keeps the name");
        player.Press(MenuKey.Other, InputControl.F2);
        player.Press(MenuKey.End);
        player.Type(" 2");
        Check(worlds.Log == "rename:b:Beta 2" && player.Page == "worlds" && player.State.Page.Notice == "World name saved.", $"The name is saved: {worlds.Log}");
        Check(player.State.Selected?.Id == StartPages.RowOf("b"), "The world stays selected");
        player.Press(MenuKey.Other, InputControl.F2);
        player.Press(MenuKey.Enter);
        Check(worlds.Log == "rename:b:Beta 2", "The same name writes nothing");

        player.Press(MenuKey.Other, InputControl.F3);
        Check(worlds.Log.EndsWith("copy:b", StringComparison.Ordinal) && player.State.Selected?.Id == StartPages.RowOf("copy") && player.State.Page.Notice == "Copied.", "The copy is selected");
        player.Press(MenuKey.Delete, InputControl.Delete);
        Check(player.State.Mode == MenuMode.Ask, "Deleting asks");
        player.Press(MenuKey.Enter);
        Check(worlds.Trash.Count == 0, "The first answer keeps the world");
        player.Press(MenuKey.Delete, InputControl.Delete);
        player.Confirm();
        Check(worlds.Log.EndsWith("delete:copy", StringComparison.Ordinal) && player.State.Selected?.Id == StartPages.RowOf("b") && player.State.Page.Notice == "Deleted.", "A neighbor is selected");

        player.Click(StartPages.Deleted);
        Check(player.Page == "deleted" && player.State.Selected?.Id == StartPages.RowOf("copy"), "The deleted world is listed");
        player.Press(MenuKey.Enter);
        Check(player.Page == "worlds" && player.State.Selected?.Id == StartPages.RowOf("copy") && player.State.Page.Notice == "Restored.", "It comes back and is selected");

        player.Press(MenuKey.Escape);
        Check(player.Page == "start", "Back to the start");
    }

    internal static void NothingHappensWhileFilesAreWritten()
    {
        var player = new Player(Two());
        var worlds = player.Games.Real;
        player.Click(StartPages.Worlds);
        worlds.Gate.Reset();
        player.Send(MenuEvent.Press(MenuKey.Other, (int)InputControl.F3));
        Check(player.State.Page.Notice == "Copying the world…", "The page says what it does");
        player.Send(MenuEvent.Press(MenuKey.Down));
        player.Send(MenuEvent.Press(MenuKey.Enter));
        player.Send(MenuEvent.Press(MenuKey.Escape));
        Check(player.Page == "worlds" && player.Action == StartAction.None, "Keys do nothing meanwhile");
        worlds.Gate.Set();
        player.Settle();
        Check(worlds.Log == "copy:a" && player.State.Selected?.Id == StartPages.RowOf("copy"), $"Only the copy was made: {worlds.Log}");

        // The result and a key arrive in the same round. The key belongs to the page before.
        worlds.Gate.Reset();
        player.Send(MenuEvent.Press(MenuKey.Other, (int)InputControl.F3));
        worlds.Gate.Set();
        player.Screens.SettleAsync().GetAwaiter().GetResult();
        player.Send(MenuEvent.Press(MenuKey.Enter));
        player.Settle();
        Check(!worlds.Log.Contains("open", StringComparison.Ordinal), "A key for the old page opens nothing");
    }

    internal static void AWorldWithTwoSavesAsksWhichOne()
    {
        var worlds = Two();
        worlds.Opening = new(WorldOpening.Autosave) { Autosave = new("Alpha") { Autosaved = Time, Saved = Time } };
        var player = new Player(worlds, new(new("Alpha", Time), "a"));
        player.Press(MenuKey.Enter);
        Check(player.Page == "autosave", "The choice opens");
        player.Press(MenuKey.Escape);
        Check(player.Page == "start" && worlds.Log == "open:a close", $"Back gives the world up: {worlds.Log}");

        player.Click(StartPages.Worlds);
        player.Press(MenuKey.Down);
        player.Press(MenuKey.Enter);
        worlds.Answered = new(WorldOpening.Autosave) { Autosave = new("Beta") { Saved = Time } };
        player.Press(MenuKey.Enter);
        Check(player.State.Focused?.Id == StartPages.Retry, "An autosave that became unreadable can be read again");
        worlds.Answered = new(WorldOpening.Refused) { Reason = "It does not match." };
        player.Press(MenuKey.Enter);
        Check(player.Page == "worlds" && player.State.Page.Notice == "It does not match." && player.State.Selected?.Id == StartPages.RowOf("b"), "A refusal returns to the world and says why");
        worlds.Answered = new(WorldOpening.Ready);
        player.Press(MenuKey.Enter);
        player.Click(StartPages.LastSave);
        Check(player.Action == StartAction.World && worlds.Log.EndsWith("open:b answer:last-save", StringComparison.Ordinal), $"The last save opens: {worlds.Log}");
    }

    internal static void OldAndRefusedWorlds()
    {
        var worlds = Two();
        worlds.Opening = new(WorldOpening.Refused) { Reason = "This world is in use." };
        var player = new Player(worlds, new(new("Beta", Time), "b"));
        player.Press(MenuKey.Enter);
        Check(player.Page == "worlds" && player.State.Selected?.Id == StartPages.RowOf("b") && player.State.Page.Notice == "This world is in use.", "Continue shows the world that did not open");
        worlds.Opening = new(WorldOpening.Import);
        player.Press(MenuKey.Enter);
        Check(player.Page == "import" && player.Action == StartAction.None, "An old save asks first");
        player.Press(MenuKey.Escape);
        Check(player.Page == "worlds" && worlds.Called("close"), "It can wait");
        player.Press(MenuKey.Enter);
        player.Press(MenuKey.Enter);
        Check(player.Action == StartAction.World, "Import goes on with the open world");
    }

    internal static void NewWorldsTakeKindNameAndSeed()
    {
        var player = new Player(new());
        var worlds = player.Games.Real;
        player.Press(MenuKey.Enter);
        Check(player.Page == "new-world", "New World");
        player.Press(MenuKey.Right);
        player.Press(MenuKey.Down);
        player.Press(MenuKey.Enter);
        player.Type("Überall");
        player.Click(StartPages.Random);
        Check(player.Text.Contains("4711", StringComparison.Ordinal), "The random seed shows");
        worlds.Opening = new(WorldOpening.Refused) { Reason = "No space." };
        player.Click(StartPages.Create);
        Check(player.Page == "new-world" && player.State.Page.Notice == "No space." && player.Text.Contains("Überall", StringComparison.Ordinal), "A failure keeps the page");
        worlds.Opening = new(WorldOpening.Ready);
        player.Click(StartPages.Create);
        Check(player.Action == StartAction.World && worlds.Log.EndsWith("create:1:Überall:4711", StringComparison.Ordinal), worlds.Log);

        player = new(new());
        player.Press(MenuKey.Enter);
        player.Click(StartPages.Create);
        Check(player.Games.Real.Log == "create:0::", "An empty seed is random");
    }

    internal static void MissionsExplainThemselvesOnce()
    {
        var player = new Player(new());
        player.Click(StartPages.Mission);
        player.Press(MenuKey.Enter);
        Check(player is { Action: StartAction.Mission, Screens.Mission: 0 }, "A saved mission goes on at once");

        player = new(new());
        player.Click(StartPages.Mission);
        player.Click("1");
        Check(player.Page == "briefing" && player.Text.Contains("Fly", StringComparison.Ordinal) && player.Action == StartAction.None, "A new one explains itself");
        player.Press(MenuKey.Escape);
        Check(player.Page == "missions", "Back");
        player.Click("1");
        player.Press(MenuKey.Down);
        player.Press(MenuKey.Enter);
        Check(player.Text.Contains("Step two.", StringComparison.Ordinal), "Enter reads on");
        player.Press(MenuKey.Enter);
        player.Press(MenuKey.Enter);
        Check(player is { Action: StartAction.Mission, Screens.Mission: 1 }, "Then it starts");

        player = new(Two());
        player.Click(StartPages.Worlds);
        player.Press(MenuKey.Escape);
        player.Click(StartPages.Mission);
        player.Click(StartPages.TestWorlds);
        Check(player.State.Page.Title == "Test worlds" && player.State.Page.Items.Count == 1, "Test worlds have their own list");
        player.Press(MenuKey.Enter);
        Check(player.Action == StartAction.World && ReferenceEquals(player.Screens.Library, player.Games.Test) && player.Games.Real.Log.Length == 0, "They open from their own folder");
    }

    internal static void LongListsGoOn()
    {
        var player = new Player(new([.. Enumerable.Range(0, 70).Select(static index => new WorldEntry($"w{index}", $"World {index}"))]));
        player.Click(StartPages.Worlds);
        Check(player.State.Page.Items.Count == 33, "The first part");
        player.Press(MenuKey.End);
        player.Press(MenuKey.Enter);
        Check(player.State.Page.Items.Count == 65 && player.State.Selected?.Id == StartPages.RowOf("w32"), "The next part follows, and its first world is selected");
        player.Press(MenuKey.End);
        player.Press(MenuKey.Enter);
        Check(player.State.Page.Items.Count == 70 && player.State.Selected?.Id == StartPages.RowOf("w64"), "The last part ends the list");
        player.Press(MenuKey.Other, InputControl.F5);
        Check(player.State.Page.Items.Count == 33, "Refresh starts again");
    }

    internal static void TheWorldsAloneAndTheSettings()
    {
        var player = new Player(Two(), settings: false);
        Check(player.Page == "worlds" && player.Screens.Look is null, "Without settings the worlds come first");
        player.Press(MenuKey.Escape);
        Check(player.Action == StartAction.Exit, "Leaving them ends the game");

        player = new(new());
        player.Click(StartPages.Controls);
        Check(player.State.Page is { Id: "settings", ActiveTab: SettingsPages.Controls }, "Controls opens its tab");
        player.Press(MenuKey.Escape);
        Check(player.Page == "start", "And closes again");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
