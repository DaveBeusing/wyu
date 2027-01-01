using System.Text;
using Groundwork.Core;
using Groundwork.Voxels;
using WorldsYetUnseen.Interface;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    private const int WaypointRows = 7;
    private bool _waypointsOpen;
    private int _waypointRow;
    private string? _waypointFeedback;
    private WorldNameEditor? _waypointName;
    private int? _waypointRenamed;

    /// <summary>Whether a list holds the player in place and owns the sidebar.</summary>
    private bool PanelOpen => _inventoryOpen || _waypointsOpen || _workbench != 0;

    private void CloseWaypoints()
    {
        _waypointsOpen = false;
        _waypointName = null;
        _waypointFeedback = null;
    }

    /// <summary>The list of waypoints. Row 0 is the home beacon, which always exists and is never saved.</summary>
    private async Task<bool> HandleWaypointsAsync(VolumeStreamingCoordinator terrain, PlanetWalkState player,
        InputSnapshot input, CancellationToken token)
    {
        bool Pressed(GameKey key) => Keys.Pressed(input, key);
        if (!_waypointsOpen)
        {
            if (!Pressed(GameKey.Waypoints))
                return false;
            _waypointsOpen = true;
        }
        else if (_waypointName is { } editor)
        {
            var action = editor.Handle(input);
            if (action != WorldNameAction.None)
                _waypointName = null;
            if (action == WorldNameAction.Accept)
            {
                var name = editor.Text.Trim();
                _waypointFeedback = await ChangeWaypointsAsync(terrain, _waypointRenamed is { } renamed
                    ? state => (state.TryRename(renamed, name, out var next), next)
                    : state => (state.TryAdd(player.Position, name, out var next), next),
                    _waypointRenamed is null ? $"{name} set here." : $"Renamed to {name}.", token).ConfigureAwait(false);
            }
        }
        else if (Pressed(GameKey.Waypoints) || PrototypeMenu.Pressed(input, InputControl.Escape))
        {
            CloseWaypoints();
            if (overlay is not null)
                overlay.Menu = null;
            return true;
        }
        else if (ReadInventory() is { } root)
            await SelectWaypointActionAsync(terrain, root.Waypoints, input, token).ConfigureAwait(false);

        if (overlay is not null)
            overlay.Menu = _waypointName?.Menu ?? WaypointMenu(player);
        return true;
    }

    private async Task SelectWaypointActionAsync(VolumeStreamingCoordinator terrain, WaypointState waypoints,
        InputSnapshot input, CancellationToken token)
    {
        bool Pressed(GameKey key) => Keys.Pressed(input, key);
        if (PrototypeMenu.Pressed(input, InputControl.Up) || PrototypeMenu.Pressed(input, InputControl.Down))
            _waypointRow += PrototypeMenu.Pressed(input, InputControl.Up) ? -1 : 1;
        _waypointRow = Math.Clamp(_waypointRow, 0, waypoints.Items.Length);
        int? selected = _waypointRow == 0 ? null : _waypointRow - 1;
        if (Pressed(GameKey.NewWaypoint))
        {
            if (WaypointRefusal() is { } refusal)
                _waypointFeedback = refusal;
            else if (_caveExitWaypoint >= 0)
                _waypointFeedback = "Finish the climb before you set a waypoint.";
            else if (waypoints.Items.Length >= WaypointState.Maximum)
                _waypointFeedback = WaypointResultText(WaypointChangeStatus.Full);
            else
                EditName(null, waypoints.SuggestName(), "Name this waypoint");
        }
        else if (Pressed(GameKey.RenameWaypoint) || Pressed(GameKey.DeleteWaypoint))
        {
            if (WaypointRefusal() is { } refusal)
                _waypointFeedback = refusal;
            else if (selected is not { } index)
                _waypointFeedback = "The home beacon cannot be renamed or deleted.";
            else if (Pressed(GameKey.RenameWaypoint))
                EditName(index, waypoints.Items[index].Name, "Rename this waypoint");
            else
                _waypointFeedback = await ChangeWaypointsAsync(terrain, state => (state.TryRemove(index, out var next), next),
                    $"{waypoints.Items[index].Name} deleted.", token).ConfigureAwait(false);
        }
        else if (PrototypeMenu.Pressed(input, InputControl.Enter) || PrototypeMenu.Pressed(input, InputControl.NumpadEnter))
        {
            // Choosing the target again, or the home beacon, leaves only the home beacon on the display.
            var target = selected == waypoints.Target ? null : selected;
            _waypointFeedback = target == waypoints.Target ? "The home beacon always shows." : await ChangeWaypointsAsync(terrain,
                state => (state.TrySelect(target, out var next), next),
                target is { } shown ? $"Showing the way to {waypoints.Items[shown].Name}." : "Showing only the home beacon.", token).ConfigureAwait(false);
        }

        void EditName(int? renamed, string name, string title)
        {
            _waypointRenamed = renamed;
            _waypointFeedback = null;
            _waypointName = new(name, title, "A waypoint needs a name");
        }
    }

    private string? WaypointRefusal() => slot?.ReadOnly == true ? "This world is read-only." : null;

    /// <summary>Commits one change with the world state, so that every save holds it.</summary>
    private async Task<string> ChangeWaypointsAsync(VolumeStreamingCoordinator terrain,
        Func<WaypointState, (WaypointChangeStatus Status, WaypointState Next)> change, string done, CancellationToken token)
    {
        if (WaypointRefusal() is { } refusal)
            return refusal;
        if (ReadInventory() is not { } current)
            return "The world is not ready. Try again.";
        var (status, next) = change(current.Waypoints);
        if (status != WaypointChangeStatus.Applied)
            return WaypointResultText(status);
        terrain.BeginTick(await BeginAsync(token).ConfigureAwait(false));
        var cut = await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false);
        if (!CommitInventoryRoot(cut, current, current with { Waypoints = next }, token))
            return "The change was held. Nothing changed. Try again.";
        _nextWayfinding = 0;
        return done;
    }

    private static string WaypointResultText(WaypointChangeStatus status) => status switch
    {
        WaypointChangeStatus.Full => $"All {WaypointState.Maximum} waypoints are in use. Delete one first.",
        WaypointChangeStatus.InvalidName => $"The name needs 1 to {WorldName.MaximumLength} letters, digits, spaces or . , -",
        WaypointChangeStatus.NameInUse => "Another waypoint already has this name.",
        WaypointChangeStatus.NotFound => "This waypoint no longer exists.",
        WaypointChangeStatus.InvalidPosition => "A waypoint cannot be set here.",
        _ => throw new ArgumentOutOfRangeException(nameof(status)),
    };

    private string WaypointMenu(PlanetWalkState player)
    {
        var waypoints = ReadInventory()?.Waypoints ?? WaypointState.Empty;
        _waypointRow = Math.Clamp(_waypointRow, 0, waypoints.Items.Length);
        var text = new StringBuilder(FormattableString.Invariant($"Waypoints {waypoints.Items.Length}/{WaypointState.Maximum}\n\n"));
        var first = Math.Clamp(_waypointRow - WaypointRows / 2, 0, Math.Max(0, waypoints.Items.Length + 1 - WaypointRows));
        for (var row = first; row <= Math.Min(waypoints.Items.Length, first + WaypointRows - 1); row++)
        {
            var place = row == 0 ? FindHome() : waypoints.Items[row - 1].Position;
            var name = row == 0 ? "Home beacon" : waypoints.Items[row - 1].Name;
            var distance = place is { } there ? FormattableString.Invariant($" · {FlightVector.Length(FlightVector.Subtract(there, player.Position)):0} m") : "";
            text.Append(row == _waypointRow ? "> " : "  ").Append(name).Append(distance)
                .Append(row != 0 && waypoints.Target == row - 1 ? " · shown" : "").Append('\n');
        }
        return text.Append(FormattableString.Invariant($"\nUp/Down select · Enter show the way\n{Keys.Name(GameKey.NewWaypoint)} set one here · {Keys.Name(GameKey.RenameWaypoint)} rename · {Keys.Name(GameKey.DeleteWaypoint)} delete\n{Keys.Name(GameKey.Waypoints)}/Esc close"))
            .Append(_waypointFeedback is null ? "" : $"\n\n{_waypointFeedback}").ToString();
    }

    private string? DescribeTargetWaypoint(PlanetWalkState state) => FindTargetWaypoint(state) is { } place ? HudText.Place(place) : null;

    private HudPlace? FindTargetWaypoint(PlanetWalkState state)
    {
        if (ReadInventory()?.Waypoints is not { Target: { } target } waypoints ||
            PlanetBearing.Measure(state.Position, waypoints.Items[target].Position, () => ReadLookDirection(state)) is not { } bearing)
            return null;
        return bearing.ToPlace(HudPlaceKind.Waypoint, waypoints.Items[target].Name, waypoints.Items[target].Position);
    }
}
