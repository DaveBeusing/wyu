using System.Collections.Immutable;
using System.Text;
using Groundwork.Core;
using Groundwork.Voxels;
using WorldsYetUnseen.Interface;
using Icon = WorldsYetUnseen.Interface.Icon;

namespace WorldsYetUnseen.Client;

/// <summary>What the screen needs to know of the world.</summary>
/// <param name="View">Where the player looks, for the directions.</param>
/// <param name="Refusal">Why nothing can be changed, or null.</param>
/// <param name="Climbing">The player is on the automatic way out of a cave, and no place can be marked there.</param>
internal sealed record WaypointWorld(WaypointState Waypoints, PlanetVector Player, PlanetVector View, PlanetVector? Home, string? Refusal = null, bool Climbing = false);

internal enum WaypointAction : byte { Add, Rename, Delete, Follow }

/// <param name="Waypoint">The waypoint that the player saw, or null for a new one and for the home beacon.</param>
/// <param name="Name">The new name.</param>
internal readonly record struct WaypointCommand(WaypointAction Action, Waypoint? Waypoint, string Name = "")
{
    /// <summary>The change and its message. Without a change the message names the reason.</summary>
    internal (WaypointState? Next, string Message) Apply(WaypointState state, PlanetVector player)
    {
        var index = Waypoint is { } wanted ? state.Items.IndexOf(wanted) : -1;
        // Choosing the target again, or the home beacon, leaves only the home beacon on the display.
        int? target = index < 0 || index == state.Target ? null : index;
        var (status, done) = Action switch
        {
            _ when Waypoint is not null && index < 0 => (WaypointChangeStatus.NotFound, ""),
            WaypointAction.Add => (state.TryAdd(player, Name, out state), $"{Name} set here."),
            WaypointAction.Rename => (state.TryRename(index, Name, out state), $"Renamed to {Name}."),
            WaypointAction.Delete => (state.TryRemove(index, out state), $"{Waypoint?.Name} deleted."),
            _ => (state.TrySelect(target, out state), target is null ? "Showing only the home beacon." : $"Showing the way to {Waypoint?.Name}."),
        };
        return status == WaypointChangeStatus.Applied ? (state, done) : (null, Result(status));
    }

    internal static string Result(WaypointChangeStatus status) => status switch
    {
        WaypointChangeStatus.Full => $"All {WaypointState.Maximum} waypoints are in use. Delete one first.",
        WaypointChangeStatus.InvalidName => $"The name needs 1 to {WorldName.MaximumLength} letters, digits, spaces or . , -",
        WaypointChangeStatus.NameInUse => "Another waypoint already has this name.",
        WaypointChangeStatus.NotFound => "This waypoint no longer exists.",
        WaypointChangeStatus.InvalidPosition => "A waypoint cannot be set here.",
        _ => throw new ArgumentOutOfRangeException(nameof(status)),
    };
}

/// <summary>The places that the player marked, with the home beacon first. It shows, selects and asks for names. The host does every command.</summary>
internal sealed class WaypointScreen
{
    internal const string PageId = "waypoints", NamePage = "waypoint-name", Title = "Waypoints";
    private const string Home = "home", Follow = "follow", New = "new", Rename = "rename", Delete = "delete", Name = "name", Save = "save";
    private const int PanelRows = 7;
    private readonly Menu _menu = new();
    private WaypointWorld? _world;
    private (WaypointWorld World, string? Selected, string Notice, (Waypoint? Renamed, string Text, string? Error)? Naming, KeyBindings Keys) _built;
    private MenuPage? _page;
    private string _notice = "";
    // The waypoint that gets another name, or null for a new one, with the text so far.
    private (Waypoint? Renamed, string Text, string? Error)? _naming;

    internal bool IsOpen { get; private set; }

    /// <summary>True while the keys are text.</summary>
    internal bool IsTyping => _naming is not null;

    internal string Notice => _notice;

    internal void Open() => (IsOpen, _notice, _naming) = (true, "", null);

    internal void Close()
    {
        (IsOpen, _notice, _naming, _world) = (false, "", null, null);
        _menu.Cancel();
    }

    /// <summary>Says what the last command did.</summary>
    internal void Tell(string text) => _notice = text;

    internal MenuState Show(WaypointWorld world, KeyBindings keys, in InterfacePage room)
    {
        _world = world;
        var state = _menu.Show(Build(world, keys), room);
        if (_built.Selected != _menu.Selected)
            state = _menu.Show(Build(world, keys), room);
        if (_naming is null || state.Mode == MenuMode.Edit)
            return state;
        // The page is only there to ask for the name, so the player types at once.
        _menu.Type(Name);
        return _menu.Show(_page!, room);
    }

    /// <returns>At most one command. Later input belongs to the page that follows.</returns>
    internal WaypointCommand? Handle(ReadOnlySpan<MenuEvent> events, KeyBindings keys, bool interrupted = false)
    {
        if (interrupted)
        {
            _menu.Handle([], interrupted: true);
            return null;
        }
        foreach (ref readonly var entry in events)
        {
            if (_naming is { } naming)
            {
                var typed = _menu.Handle([entry]);
                if (typed.Count > 0)
                    return Accept(naming.Renamed, typed[0].Text.Trim());
                if (_menu.Mode == MenuMode.Edit)
                    continue;
                _naming = null;
                return null;
            }
            var (code, asking) = (entry.Kind == MenuEventKind.Key ? entry.Code : 0, _menu.Mode == MenuMode.Ask);
            // The way out also works when nothing could be shown yet.
            if (code != 0 && code == (int)keys[GameKey.Waypoints] || _world is null && entry is { Kind: MenuEventKind.Key, Key: MenuKey.Escape })
            {
                Close();
                return null;
            }
            if (_world is null)
                continue;
            // The key of something that is not possible now says why.
            var blocked = asking || code == 0 ? null : _page!.Actions.FirstOrDefault(action => action.Unavailable is not null && action.Shortcut?.Code == code);
            var focused = _menu.Focused;
            var requests = _menu.Handle([entry]);
            if (_menu.Focused != focused)
                _notice = "";
            if (blocked is not null)
                Tell(blocked.Unavailable!);
            foreach (var request in requests)
            {
                if (request.Kind == MenuRequestKind.Close)
                {
                    Close();
                    return null;
                }
                return Use(request.Id == _menu.Selected ? Follow : request.Id);
            }
        }
        return null;
    }

    private WaypointCommand? Use(string id)
    {
        var action = _page!.Actions.First(action => action.Id == id);
        var waypoint = Find(_world!.Waypoints, _menu.Selected);
        if (action.Unavailable is { } reason)
            Tell(reason);
        else if (id == Follow)
            return new(WaypointAction.Follow, waypoint);
        else if (id == Delete)
            return new(WaypointAction.Delete, waypoint);
        else
            (_naming, _notice) = (id == New ? (null, _world.Waypoints.SuggestName(), null) : (waypoint, waypoint!.Value.Name, null), "");
        return null;
    }

    private WaypointCommand? Accept(Waypoint? renamed, string name)
    {
        var command = new WaypointCommand(renamed is null ? WaypointAction.Add : WaypointAction.Rename, renamed, name);
        var (next, message) = command.Apply(_world!.Waypoints, _world.Player);
        _naming = next is null ? (renamed, name, message) : null;
        return next is null ? null : command;
    }

    // Names are unique, and a name keeps the selection where it is when others are deleted.
    private static string Id(Waypoint waypoint) => "w" + waypoint.Name;
    private static Waypoint? Find(WaypointState state, string? id)
    {
        foreach (var waypoint in state.Items)
            if (Id(waypoint) == id)
                return waypoint;
        return null;
    }

    private MenuPage Build(WaypointWorld world, KeyBindings keys)
    {
        var key = (world, _menu.Selected, _notice, _naming, keys);
        if (_page is not null && _built.Equals(key))
            return _page;
        _built = key;
        return _page = _naming is { } naming ? Ask(naming.Renamed is null, naming.Text, naming.Error) : List(world, Find(world.Waypoints, _menu.Selected), keys);
    }

    private static MenuPage Ask(bool isNew, string text, string? error) => new(NamePage, isNew ? "Name this waypoint" : "Rename this waypoint")
    {
        Back = "Cancel",
        Items = [new MenuTextField(Name, "Name", text, WorldName.MaximumLength) { Accepts = Accepts, Error = error, Detail = $"Up to {WorldName.MaximumLength} letters, digits, spaces and . , -" }],
        Actions = [new(Save, isNew ? "Set here" : "Rename")],
    };

    private static bool Accepts(Rune character) => character.IsBmp && WorldName.Accepts((char)character.Value);

    private MenuPage List(WaypointWorld world, Waypoint? selected, KeyBindings keys)
    {
        var state = world.Waypoints;
        var target = state.Target is { } index ? state.Items[index] : (Waypoint?)null;
        var fixedPlace = world.Refusal ?? (selected is null ? "The home beacon cannot be renamed or deleted." : null);
        return new(PageId, Title)
        {
            Back = "Close",
            Heading = new("PLACES", FormattableString.Invariant($"{state.Items.Length}/{WaypointState.Maximum}")),
            Items = [Row(world, Home, "Home beacon", Icon.Home, world.Home, null), .. state.Items.Select(waypoint => Row(world, Id(waypoint), waypoint.Name, Icon.Waypoint, waypoint.Position, waypoint == target))],
            Actions =
            [
                new(Follow, selected is null ? "Show only this" : selected == target ? "Stop showing" : "Show the way")
                {
                    Unavailable = selected is null && target is null ? "The home beacon always shows." : world.Refusal,
                    Detail = "The display points to the chosen place while you walk.",
                },
                new(New, "Set here")
                {
                    Shortcut = Key(GameKey.NewWaypoint), Detail = "Marks the place where you stand.",
                    Unavailable = world.Refusal ?? (world.Climbing ? "Finish the climb before you set a waypoint."
                        : state.Items.Length >= WaypointState.Maximum ? WaypointCommand.Result(WaypointChangeStatus.Full) : null),
                },
                new(Rename, "Rename") { Shortcut = Key(GameKey.RenameWaypoint), Unavailable = fixedPlace },
                new(Delete, "Delete")
                {
                    Shortcut = Key(GameKey.DeleteWaypoint), Unavailable = fixedPlace,
                    Question = selected is { } gone ? new($"Delete {gone.Name}? You can mark the place again only when you stand there.", "Delete") : null,
                },
            ],
            Notice = _notice,
        };

        MenuShortcut? Key(GameKey key) => keys[key] is var control and not InputControl.None ? new((int)control, KeyInput.Name(control)) : null;
    }

    private static MenuButton Row(WaypointWorld world, string id, string name, Icon icon, PlanetVector? place, bool? shown)
    {
        var bearing = place is { } there ? PlanetBearing.Measure(world.Player, there, () => world.View) : null;
        var value = new List<string>();
        var detail = "You are here.";
        if (bearing is { } measured)
        {
            value.Add(FormattableString.Invariant($"{measured.Distance:0} m"));
            if (measured.Direction is { } direction)
            {
                value.Add(direction.Replace("Bearing ", "", StringComparison.Ordinal).TrimEnd('.'));
                detail = direction.TrimEnd('.') + ".";
                if (Math.Abs(measured.Altitude) >= 1)
                    detail += FormattableString.Invariant($" {Math.Abs(measured.Altitude):0} m {(measured.Altitude > 0 ? "above" : "below")} you.");
            }
        }
        else
            detail = "This place is not known.";
        if (shown == true)
            value.Add("shown");
        return new(id, name) { Icon = icon, Value = string.Join(" · ", value), Detail = detail, NeedsDoubleClick = true, Verb = shown == true ? "Stop showing" : "Show the way" };
    }

    /// <summary>The short text of the present panel, until the game draws the interface itself.</summary>
    internal static string Panel(MenuState state, KeyBindings keys)
    {
        ArgumentNullException.ThrowIfNull(state);
        var page = state.Page;
        if (page.Id == NamePage)
        {
            var field = (MenuTextField)page.Items[0];
            var draft = state.Mode != MenuMode.Edit ? field.Text : state.IsMarked ? $"[{state.Draft}]" : state.Draft.Insert(state.Caret, "_");
            return $"{page.Title}\n\n> {draft}\n\n{field.Error ?? field.Detail}\n\nEnter to save · Backspace to edit\nEsc to go back";
        }
        var text = new StringBuilder(Title).Append(' ').Append(page.Heading!.Note).Append("\n\n");
        if (state is { Mode: MenuMode.Ask, Asking: MenuButton { Question: { } question } })
            return text.Append(question.Text).Append("\n\n").Append(state.OnConfirm ? "  " : "> ").Append(question.Cancel).Append('\n').Append(state.OnConfirm ? "> " : "  ").Append(question.Confirm)
                .Append("\n\nLeft/Right choose · Enter to answer").ToString();
        var first = Math.Clamp(state.Row - PanelRows / 2, 0, Math.Max(0, page.Items.Count - PanelRows));
        for (var index = first; index < Math.Min(page.Items.Count, first + PanelRows); index++)
            text.Append(index == state.Row ? "> " : "  ").Append(page.Items[index].Label).Append(((MenuButton)page.Items[index]).Value is { Length: > 0 } value ? $" · {value}" : "").Append('\n');
        text.Append('\n');
        if (state.Region == MenuRegion.Actions)
            text.Append("Enter: ").Append(state.Focused!.Label).Append('\n');
        else
            text.Append("Up/Down select · Enter show the way\n");
        var actions = page.Actions.Where(static action => action is { Unavailable: null, Shortcut: not null })
            .Select(static action => $"{action.Shortcut!.Value.Name} {action.Label.ToLowerInvariant()}").ToImmutableArray();
        if (!actions.IsEmpty)
            text.Append(string.Join(" · ", actions)).Append('\n');
        text.Append(keys.Name(GameKey.Waypoints)).Append("/Esc close");
        if (page.Notice.Length > 0)
            text.Append("\n\n").Append(page.Notice);
        return text.ToString();
    }
}
