using System.Globalization;
using Groundwork.Core;
using WorldsYetUnseen.Interface;

namespace WorldsYetUnseen.Client;

internal enum StartAction
{
    None,
    Exit,
    /// <summary>A world is open in <see cref="StartScreens.Library"/>.</summary>
    World,
    /// <summary><see cref="StartScreens.Mission"/> starts or goes on.</summary>
    Mission
}

internal enum WorldOpening
{
    /// <summary>The library holds the open world.</summary>
    Ready,
    /// <summary>The player chooses between two saves.</summary>
    Autosave,
    /// <summary>The player decides about a save of an old version.</summary>
    Import,
    Refused
}

/// <summary>How far a world is open.</summary>
internal sealed record WorldStep(WorldOpening Opening)
{
    internal AutosaveState? Autosave { get; init; }
    internal string Reason { get; init; } = "";
}

/// <param name="More">True when <see cref="IWorldLibrary.ListMore"/> finds more.</param>
/// <param name="Deleted">True while there are deleted worlds.</param>
/// <param name="Problem">Why the list could not be read, or nothing.</param>
internal sealed record WorldShelf(ValueList<WorldEntry> Worlds, bool More = false, bool Deleted = false, string Problem = "");

/// <summary>What happened to one world.</summary>
/// <param name="Id">The world to select now.</param>
/// <param name="Notice">What the player has to know.</param>
internal readonly record struct WorldNews(string Id, string Notice);

/// <summary>The worlds of one folder. Every call reads or writes files, so it runs beside the menu. Only one runs at a time.</summary>
internal interface IWorldLibrary : IDisposable
{
    string Title { get; }
    ValueList<WorldKind> Kinds { get; }
    /// <param name="keep">A world that has to be in the first part, or nothing.</param>
    WorldShelf List(bool deleted, string keep);
    WorldShelf ListMore(bool deleted);
    /// <summary>Reads the details of a world without changing anything.</summary>
    WorldEntry Inspect(bool deleted, WorldEntry world);
    WorldNews Rename(string id, string name);
    WorldNews Copy(string id);
    WorldNews Delete(string id);
    /// <returns>A restored world has an id. Without one it stays deleted.</returns>
    WorldNews Restore(string id);
    ulong DrawSeed(int kind);
    /// <param name="seed">Null for a random one.</param>
    WorldStep Create(int kind, string name, ulong? seed);
    WorldStep Open(string id);
    /// <summary>Goes on after <see cref="WorldOpening.Autosave"/>.</summary>
    /// <param name="answer">The id of the chosen row.</param>
    WorldStep Answer(string answer);
    /// <summary>Gives up the world that is open or half open.</summary>
    void Close();
}

/// <param name="World">Id of the world, or null for the mission.</param>
internal sealed record LastGame(SavedGame Game, string? World);

internal interface IStartLibrary
{
    IWorldLibrary Worlds { get; }
    IWorldLibrary TestWorlds { get; }
    /// <summary>What to do in a mission.</summary>
    ValueList<MissionStep> Briefing { get; }
    LastGame? FindLast();
    /// <summary>The missions in the order of their numbers, which are also their ids.</summary>
    ValueList<MissionEntry> ReadMissions();
}

/// <summary>
/// The pages before a world opens. Each round the host passes the input to <see cref="Handle"/> and then shows the
/// result of <see cref="Show"/>. Files are read and written beside it, so the picture never stands still. Not thread-safe.
/// </summary>
internal sealed class StartScreens
{
    private enum Screen { Start, Worlds, Deleted, New, Rename, Autosave, Import, Missions, Briefing, Settings }

    private readonly Menu _menu = new();
    private readonly MenuNotice _notice = new();
    private readonly SettingsScreens? _settings;
    private readonly IStartLibrary _games;
    private readonly MenuShortcut _rename, _copy, _delete, _refresh;
    // The player came to these pages from here.
    private Screen _screen, _newFrom, _openFrom;
    private LastGame? _last;
    private ValueList<MissionEntry> _missions = [];
    private WorldShelf _shelf = new([]);
    private string _selected = "";
    private NewWorldState _new = new([], 0);
    private AutosaveState _autosave = new("");
    private string _opening = "";
    private string? _select, _edit;

    // One job at a time changes files. The pages wait for it, and its result is taken over in the next round.
    private Task<Action>? _job;
    private string _busy = "";
    private (Task<WorldEntry> Task, WorldShelf Shelf)? _reading;
    private Task<LastGame?>? _finding;
    private StartAction _done;

    /// <param name="target">Where the settings go. Null shows the worlds alone, without a page before them.</param>
    /// <param name="name">A key as the keyboard shows it.</param>
    internal StartScreens(IStartLibrary games, ISettingsTarget? target, Func<InputControl, string> name, string notice = "")
    {
        (_games, Library) = (games, games.Worlds);
        _settings = target is null ? null : new(target, name, _notice);
        (_rename, _copy, _delete, _refresh) = (Key(InputControl.F2), Key(InputControl.F3), Key(InputControl.Delete), Key(InputControl.F5));
        if (target is null)
            OpenShelf(Screen.Worlds);
        else
            _finding = Task.Run(games.FindLast);
        _notice.Say(notice);

        MenuShortcut Key(InputControl control) => new((int)control, name(control));
    }

    /// <summary>Where the open world is after <see cref="StartAction.World"/>.</summary>
    internal IWorldLibrary Library { get; private set; }
    internal int Mission { get; private set; }

    /// <summary>The look to draw with, or null without settings.</summary>
    internal InterfaceSettings? Look => _settings?.Look(_menu.IsSliding);

    /// <summary>True while typed characters are wanted.</summary>
    internal bool WantsText => _menu.WantsText;

    /// <summary>True while files are read or written for the page.</summary>
    internal bool IsWorking => _job is not null || _reading is not null || _finding is not null;

    /// <summary>Ends when the first page is complete. Without it, Continue would come in above the focus.</summary>
    internal Task FindLastAsync() => _finding ?? Task.CompletedTask;

    internal MenuState Show(in InterfacePage room)
    {
        for (var round = 0; ; round++)
        {
            var shown = _menu.Show(Build(), room);
            if (round == 4)
                return shown;
            if (_select is { } row)
            {
                _select = null;
                _menu.Select(row);
                continue;
            }
            if (_edit is { } field)
            {
                _edit = null;
                _menu.Type(field);
                continue;
            }
            // The page depends on the selected row, which only the menu knows.
            var selected = _screen is Screen.Worlds or Screen.Deleted ? StartPages.WorldOf(shown.Selected?.Id) ?? "" : _selected;
            var changed = selected != _selected;
            _selected = selected;
            if (changed | _notice.Settle(shown) | _settings?.Settle(shown) == true)
                continue;
            ReadDetails();
            return shown;
        }
    }

    internal StartAction Handle(ReadOnlySpan<MenuEvent> events, bool interrupted = false)
    {
        if (TakeResults())
        {
            // What was pressed meanwhile was meant for the page before.
            _menu.Handle([], interrupted: true);
            return _done;
        }
        foreach (var request in _menu.Handle(events, interrupted))
        {
            if (_job is not null || _done != StartAction.None)
                continue;
            _notice.Say("");
            var next = _screen switch
            {
                Screen.Start => OnStart(request),
                Screen.Worlds => OnWorlds(request),
                Screen.Deleted => OnDeleted(request),
                Screen.New => OnNew(request),
                Screen.Rename => OnRename(request),
                Screen.Autosave or Screen.Import => OnOpening(request),
                Screen.Missions => OnMissions(request),
                Screen.Briefing => OnBriefing(request),
                _ => OnSettings(request),
            };
            if (next != StartAction.None)
                _done = next;
        }
        // The text field is the whole page, so nothing is left when the player gives up typing.
        if (_screen == Screen.Rename && _job is null && _edit is null && !_menu.WantsText)
            _screen = Screen.Worlds;
        return _done;
    }

    /// <summary>Waits for the files, also after the window was closed.</summary>
    internal async Task SettleAsync()
    {
        if (_finding is { } finding)
            await finding.ConfigureAwait(false);
        if (_reading is { } reading)
            await reading.Task.ConfigureAwait(false);
        if (_job is { } job)
            await job.ConfigureAwait(false);
    }

    private StartAction OnStart(MenuRequest request)
    {
        switch (request.Id)
        {
            case StartPages.Continue when _last is { World: { } world }:
                Library = _games.Worlds;
                Open(world, _last.Game.Name);
                break;
            case StartPages.Continue when _last is not null:
                Mission = 0;
                return StartAction.Mission;
            case StartPages.NewWorld:
                Library = _games.Worlds;
                OpenNew();
                break;
            case StartPages.Worlds:
                Library = _games.Worlds;
                OpenShelf(Screen.Worlds);
                break;
            case StartPages.Mission:
                Run("", _games.ReadMissions, missions => (_missions, _screen) = (missions, Screen.Missions));
                break;
            case StartPages.Settings: OpenSettings(SettingsPages.Display); break;
            case StartPages.Controls: OpenSettings(SettingsPages.Controls); break;
            case StartPages.Exit: return StartAction.Exit;
        }
        return StartAction.None;
    }

    private StartAction OnWorlds(MenuRequest request)
    {
        if (request.Kind == MenuRequestKind.Close)
        {
            if (_settings is null)
                return StartAction.Exit;
            if (ReferenceEquals(Library, _games.TestWorlds))
                _screen = Screen.Missions;
            else
                OpenStart();
            return StartAction.None;
        }
        var (library, id, world) = (Library, _selected, _shelf.Worlds.FirstOrDefault(entry => entry.Id == _selected));
        switch (request.Id)
        {
            case StartPages.NewWorld: OpenNew(); break;
            case StartPages.Rename: (_screen, _edit) = (Screen.Rename, StartPages.Name); break;
            case StartPages.Copy: Change("Copying the world…", () => library.Copy(id)); break;
            case StartPages.Delete: Change("Deleting the world…", () => library.Delete(id)); break;
            case StartPages.Deleted: OpenShelf(Screen.Deleted); break;
            default: OnShelf(request, world); break;
        }
        return StartAction.None;
    }

    private StartAction OnDeleted(MenuRequest request)
    {
        if (request.Kind == MenuRequestKind.Close)
            OpenShelf(Screen.Worlds);
        else if (request.Id == StartPages.Restore || StartPages.WorldOf(request.Id) is not null)
        {
            var (library, id) = (Library, _selected);
            Run("Restoring the world…", () =>
            {
                var news = library.Restore(id);
                return (news, Shelf: library.List(deleted: news.Id.Length == 0, id));
            }, done =>
            {
                if (done.news.Id.Length > 0)
                    _screen = Screen.Worlds;
                Fill(done.Shelf, id, done.news.Notice);
            });
        }
        else
            OnShelf(request, null);
        return StartAction.None;
    }

    private void OnShelf(MenuRequest request, WorldEntry? world)
    {
        var (library, deleted) = (Library, _screen == Screen.Deleted);
        switch (request.Id)
        {
            case StartPages.Refresh:
                OpenShelf(_screen);
                break;
            case StartPages.More:
                Run("Reading more worlds…", () => library.ListMore(deleted), more =>
                {
                    var known = _shelf.Worlds.Select(static entry => entry.Id).ToHashSet(StringComparer.Ordinal);
                    WorldEntry[] added = [.. more.Worlds.Where(entry => known.Add(entry.Id))];
                    _shelf = _shelf with { Worlds = [.. _shelf.Worlds, .. added], More = more.More, Problem = more.Problem };
                    _select = added.Length > 0 ? StartPages.RowOf(added[0].Id) : null;
                });
                break;
            default:
                if (StartPages.WorldOf(request.Id) is { } id && world is not null)
                    Open(id, world.Title);
                break;
        }
    }

    private StartAction OnRename(MenuRequest request)
    {
        if (request.Kind != MenuRequestKind.Type)
            return StartAction.None;
        _screen = Screen.Worlds;
        var (library, id, name) = (Library, _selected, request.Text.Trim());
        if (_shelf.Worlds.FirstOrDefault(entry => entry.Id == id) is { } world && world.Name != name)
            Change("Saving the name…", () => library.Rename(id, name));
        return StartAction.None;
    }

    private StartAction OnNew(MenuRequest request)
    {
        var (library, kind) = (Library, _new.Kind);
        switch (request)
        {
            case { Kind: MenuRequestKind.Close }:
                if (_newFrom == Screen.Start)
                    OpenStart();
                else
                    _screen = _newFrom;
                break;
            case { Kind: MenuRequestKind.Change }:
                _new = _new with { Kind = request.Value };
                break;
            case { Kind: MenuRequestKind.Type, Id: StartPages.Name }:
                _new = _new with { Name = request.Text.Trim() };
                break;
            case { Kind: MenuRequestKind.Type }:
                _new = _new with { Seed = request.Text };
                break;
            case { Id: StartPages.Random }:
                Run("Looking for a seed…", () => library.DrawSeed(kind), seed => _new = _new with { Seed = seed.ToString(CultureInfo.InvariantCulture) });
                break;
            case { Id: StartPages.Create }:
                var name = _new.Name;
                ulong? typed = _new.Seed.Length == 0 ? null : ulong.Parse(_new.Seed, NumberStyles.None, CultureInfo.InvariantCulture);
                Run("Creating the world…", () => library.Create(kind, name, typed), step =>
                {
                    if (step.Opening == WorldOpening.Ready)
                        _done = StartAction.World;
                    else
                        _notice.Say(step.Reason);
                });
                break;
        }
        return StartAction.None;
    }

    private void Open(string id, string title)
    {
        var library = Library;
        (_openFrom, _opening) = (_screen, title);
        Run("Opening the world…", () => Refill(library.Open(id), library, id), done => Continue(done, id));
    }

    private StartAction OnOpening(MenuRequest request)
    {
        var (library, id) = (Library, _openFrom == Screen.Start ? _last?.World ?? "" : _selected);
        if (request.Kind == MenuRequestKind.Close)
        {
            library.Close();
            if (_openFrom == Screen.Start)
                OpenStart();
            else
                OpenShelf(Screen.Worlds);
        }
        else if (_screen == Screen.Import)
            return StartAction.World;
        else
            Run("Opening the world…", () => Refill(library.Answer(request.Id), library, id), done => Continue(done, id));
        return StartAction.None;
    }

    // A refused world may have changed, so the list shows it as it is now.
    private static (WorldStep Step, WorldShelf? Shelf) Refill(WorldStep step, IWorldLibrary library, string id) =>
        (step, step.Opening == WorldOpening.Refused ? library.List(deleted: false, id) : null);

    private void Continue((WorldStep Step, WorldShelf? Shelf) done, string id)
    {
        switch (done.Step)
        {
            case { Opening: WorldOpening.Ready }:
                _done = StartAction.World;
                break;
            case { Opening: WorldOpening.Autosave, Autosave: { } autosave }:
                (_screen, _autosave) = (Screen.Autosave, autosave);
                break;
            case { Opening: WorldOpening.Import }:
                _screen = Screen.Import;
                break;
            default:
                _screen = Screen.Worlds;
                Fill(done.Shelf!, id, done.Step.Reason);
                break;
        }
    }

    private StartAction OnMissions(MenuRequest request)
    {
        if (request.Kind == MenuRequestKind.Close)
            OpenStart();
        else if (request.Id == StartPages.TestWorlds)
        {
            Library = _games.TestWorlds;
            OpenShelf(Screen.Worlds);
        }
        else
        {
            Mission = int.Parse(request.Id, NumberStyles.None, CultureInfo.InvariantCulture);
            if (_missions[Mission].Saved.Length > 0)
                return StartAction.Mission;
            _screen = Screen.Briefing;
        }
        return StartAction.None;
    }

    private StartAction OnBriefing(MenuRequest request)
    {
        if (request.Id == StartPages.Start)
            return StartAction.Mission;
        if (request.Kind == MenuRequestKind.Close)
            _screen = Screen.Missions;
        // Enter reads on, and after the last step it is back at the start.
        else if (int.Parse(request.Id, NumberStyles.None, CultureInfo.InvariantCulture) + 1 is var next)
            _select = next < _games.Briefing.Count ? next.ToString(CultureInfo.InvariantCulture) : StartPages.Start;
        return StartAction.None;
    }

    private StartAction OnSettings(MenuRequest request)
    {
        _settings!.Handle(request);
        if (!_settings.IsOpen)
            _screen = Screen.Start;
        return StartAction.None;
    }

    private void OpenSettings(string tab)
    {
        _screen = Screen.Settings;
        _settings!.Open(tab);
    }

    private void OpenStart()
    {
        _screen = Screen.Start;
        _finding ??= Task.Run(_games.FindLast);
    }

    private void OpenNew() => (_newFrom, _screen, _new) = (_screen, Screen.New, new(Library.Kinds, 0));

    private void OpenShelf(Screen screen)
    {
        // The worlds of another list must not stay in sight.
        if (screen != _screen || _shelf.Worlds.Count == 0)
            _shelf = new([], Problem: "Reading the worlds…");
        _screen = screen;
        var (library, keep) = (Library, _selected);
        Run("", () => library.List(screen == Screen.Deleted, keep), shelf => Fill(shelf, keep, ""));
    }

    private void Change(string busy, Func<WorldNews> change)
    {
        var library = Library;
        Run(busy, () =>
        {
            var news = change();
            return (news, Shelf: library.List(deleted: false, news.Id));
        }, done => Fill(done.Shelf, done.news.Id, done.news.Notice));
    }

    private void Fill(WorldShelf shelf, string select, string notice)
    {
        // While the list was empty the focus was on an action. In a list, the neighbor of a world that is gone has it.
        var world = shelf.Worlds.FirstOrDefault(entry => entry.Id == select) ?? (_shelf.Worlds.Count == 0 && shelf.Worlds.Count > 0 ? shelf.Worlds[0] : null);
        (_shelf, _select) = (shelf, world is null ? null : StartPages.RowOf(world.Id));
        _notice.Say(notice);
    }

    private void Run<T>(string busy, Func<T> work, Action<T> finish)
    {
        // A read must not hold the files of a world that is moved.
        var reading = _reading?.Task;
        _busy = busy;
        _job = Task.Run(async () =>
        {
            if (reading is not null)
                await reading.ConfigureAwait(false);
            var result = work();
            return (Action)(() => finish(result));
        });
    }

    /// <returns>True when the page belongs to a finished job.</returns>
    private bool TakeResults()
    {
        if (_finding is { IsCompleted: true } found)
            (_last, _finding) = (found.GetAwaiter().GetResult(), null);
        if (_reading is { Task.IsCompleted: true } read)
        {
            _reading = null;
            var world = read.Task.GetAwaiter().GetResult();
            if (ReferenceEquals(read.Shelf, _shelf))
                _shelf = _shelf with { Worlds = [.. _shelf.Worlds.Select(entry => entry.Id == world.Id ? world : entry)] };
        }
        if (_job is not { IsCompleted: true } job)
            return false;
        (_job, _busy) = (null, "");
        job.GetAwaiter().GetResult()();
        return true;
    }

    private void ReadDetails()
    {
        if (_job is not null || _reading is not null || _screen is not (Screen.Worlds or Screen.Deleted) ||
            _shelf.Worlds.FirstOrDefault(entry => entry.Id == _selected) is not { Condition: WorldCondition.Unknown } world)
            return;
        var (library, deleted) = (Library, _screen == Screen.Deleted);
        _reading = (Task.Run(() => library.Inspect(deleted, world)), _shelf);
    }

    private MenuPage Build()
    {
        var notice = _busy.Length > 0 ? _busy : _notice.Text;
        return _screen switch
        {
            Screen.Start => StartPages.StartPage(new() { Last = _last?.Game, Notice = notice }),
            Screen.Worlds => StartPages.WorldsPage(Worlds(Library.Title), _rename, _copy, _delete, _refresh),
            Screen.Deleted => StartPages.DeletedPage(Worlds(""), _refresh),
            Screen.New => StartPages.NewWorldPage(_new with { Notice = notice }),
            Screen.Rename when _shelf.Worlds.FirstOrDefault(entry => entry.Id == _selected) is { } world => StartPages.RenamePage(world.Title, world.Name),
            Screen.Rename => StartPages.RenamePage("", ""),
            Screen.Autosave => StartPages.AutosavePage(_autosave),
            Screen.Import => StartPages.ImportPage(_opening),
            Screen.Missions => StartPages.MissionPage(_missions, notice),
            Screen.Briefing => StartPages.BriefingPage(_missions[Mission].Name, _games.Briefing),
            _ => _settings!.Build(),
        };

        WorldsState Worlds(string title) => new(_shelf.Worlds)
        {
            Title = title, Selected = _selected, More = _shelf.More, Deleted = _shelf.Deleted, Problem = _shelf.Problem, Notice = notice,
        };
    }
}
