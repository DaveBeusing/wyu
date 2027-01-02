using Groundwork.Voxels;
using WorldsYetUnseen.Interface;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    private const int WayfindingMilliseconds = 100;
    private PlanetVector? _home;
    private bool _homeKnown;
    private long _nextWayfinding;
    private HudList<HudPlace> _wayfinding;
    private (PlanetVector, PlanetVector, float, float, CaveInventory?, (string, PlanetVector)?, bool Building) _wayfindingKey;

    /// <summary>A new game knows its real start. A continued one predicts it from the seed.</summary>
    private PlanetWalkState StartAtHome(PlanetWalkState start)
    {
        (_home, _homeKnown) = (start.Position, true);
        return start;
    }

    /// <summary>The last bundle, the home beacon, the chosen waypoint and a tracked mark while walking. They are measured ten times
    /// a second, not on every frame, and only when the player, the view or a place has changed.</summary>
    private HudList<HudPlace> ReadWayfinding(PlanetWalkState state)
    {
        var now = Environment.TickCount64;
        if (now < _nextWayfinding && _wayfindingKey.Building == _constructionOpen)
            return _wayfinding;
        var refresh = _nextWayfinding == 0;
        _nextWayfinding = now + WayfindingMilliseconds;
        var key = (state.Position, state.Heading, _yaw, _pitch, ReadInventory(), _consoleMarks?.Tracked, _constructionOpen);
        if (!refresh && _wayfindingKey == key)
            return _wayfinding;
        _wayfindingKey = key;
        return _wayfinding = MeasurePlaces(state);
    }

    private HudList<HudPlace> MeasurePlaces(PlanetWalkState state)
    {
        PlanetVector Look() => ReadLookDirection(state);
        var places = new List<HudPlace>(4);
        // While building only a tracked mark stays.
        if (!_constructionOpen)
        {
            if (FindBundle(state) is { } bundle)
                places.Add(bundle);
            if (FindHome() is { } start && HomeBeacon.Find(state.Position, start, Look) is { } home)
                places.Add(home);
            if (FindTargetWaypoint(state) is { } waypoint)
                places.Add(waypoint);
        }
        if (_consoleMarks?.Tracked is { } mark && PlanetBearing.Measure(state.Position, mark.Position, Look) is { } bearing)
            places.Add(bearing.ToPlace(HudPlaceKind.Mark, mark.Name, mark.Position));
        return new([.. places]);
    }

    private PlanetVector? FindHome()
    {
        if (!_homeKnown)
        {
            _home = cave is not null ? HomeBeacon.FindCave()
                : _sceneView is { Place: not null } or { Spot: not null } ? _sceneView.Starts(planet).Cast<PlanetVector?>().FirstOrDefault() : HomeBeacon.Find(planet);
            _homeKnown = true;
        }
        return _home;
    }
}
