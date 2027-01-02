using Groundwork.Core;
using Groundwork.Voxels;
using WorldsYetUnseen.Interface;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    private readonly WaypointScreen _waypoints = new();
    private (MenuState? State, KeyBindings Keys, string Text) _waypointsShown;

    /// <summary>Whether a list holds the player in place and owns the sidebar.</summary>
    private bool PanelOpen => _pack.IsOpen || _waypoints.IsOpen || _workbench.Device != 0;

    private void ClosePages()
    {
        _pack.Close();
        _workbench.Close();
        _waypoints.Close();
        _pages.Close();
    }

    /// <summary>The release of a held button never arrives while the window has no focus.</summary>
    private void InterruptPages()
    {
        _pack.Handle([], Keys, interrupted: true);
        _workbench.Handle([], Keys, interrupted: true);
        _waypoints.Handle([], Keys, interrupted: true);
    }

    private async Task<bool> HandleWaypointsAsync(VolumeStreamingCoordinator terrain, PlanetWalkState player,
        InputSnapshot input, CancellationToken token)
    {
        if (_waypoints.IsOpen)
        {
            if (_waypoints.Handle(_pages.Read(input, _waypoints.IsTyping), Keys, _pages.IsInterrupted(input)) is { } command)
                _waypoints.Tell(await ChangeWaypointsAsync(terrain, command, player.Position, token).ConfigureAwait(false));
        }
        else if (Keys.Pressed(input, GameKey.Waypoints))
            _waypoints.Open();
        else
            return false;

        if (_waypoints.IsOpen)
        {
            var world = new WaypointWorld(ReadInventory()?.Waypoints ?? WaypointState.Empty, player.Position, ReadLookDirection(player), FindHome(),
                slot?.ReadOnly == true ? "This world is read-only." : null, _caveExitWaypoint >= 0);
            var state = _waypoints.Show(world, Keys, _pages.Room);
            if (!ReferenceEquals(state, _waypointsShown.State) || Keys != _waypointsShown.Keys)
                _waypointsShown = (state, Keys, WaypointScreen.Panel(state, Keys));
            _pages.Show(state, _waypointsShown.Text, _waypoints.IsTyping);
        }
        else
            _pages.Close();
        return true;
    }

    /// <summary>Commits one change with the world state, so that every save holds it.</summary>
    private async Task<string> ChangeWaypointsAsync(VolumeStreamingCoordinator terrain, WaypointCommand command, PlanetVector player, CancellationToken token)
    {
        if (slot?.ReadOnly == true)
            return "This world is read-only.";
        if (ReadInventory() is not { } current)
            return "The world is not ready. Try again.";
        var (next, message) = command.Apply(current.Waypoints, player);
        if (next is null)
            return message;
        terrain.BeginTick(await BeginAsync(token).ConfigureAwait(false));
        var cut = await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false);
        if (!CommitInventoryRoot(cut, current, current with { Waypoints = next }, token))
            return "The change was held. Nothing changed. Try again.";
        _nextWayfinding = 0;
        return message;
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
