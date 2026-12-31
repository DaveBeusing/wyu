using Groundwork.Voxels;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    private const int WayfindingMilliseconds = 100;
    private PlanetVector? _home;
    private bool _homeKnown;
    private long _nextWayfinding;
    private string? _wayfinding;

    /// <summary>A new game knows its real start. A continued one predicts it from the seed.</summary>
    private PlanetWalkState StartAtHome(PlanetWalkState start)
    {
        (_home, _homeKnown) = (start.Position, true);
        return start;
    }

    /// <summary>Text for the last bundle, the home beacon and the chosen waypoint while walking. It is read ten times a second, not on every frame.</summary>
    private string? ReadWayfinding(PlanetWalkState state)
    {
        if (_constructionOpen)
            return null;
        var now = Environment.TickCount64;
        if (now < _nextWayfinding)
            return _wayfinding;
        _nextWayfinding = now + WayfindingMilliseconds;
        var home = FindHome() is { } place ? HomeBeacon.Describe(state.Position, place, () => ReadLookDirection(state)) : null;
        return _wayfinding = JoinSidebar(JoinSidebar(DescribeBundle(state), home), DescribeTargetWaypoint(state));
    }

    private PlanetVector? FindHome()
    {
        if (!_homeKnown)
        {
            _home = cave is not null ? HomeBeacon.FindCave()
                : _sceneView?.Place is { } place ? planet.FindStart(place.X, place.Z) : HomeBeacon.Find(planet);
            _homeKnown = true;
        }
        return _home;
    }

    /// <summary>Joins the parts of the sidebar that are present, with an empty line between them.</summary>
    private static string? JoinSidebar(string? first, string? second) =>
        first is null ? second : second is null ? first : $"{first}\n\n{second}";
}
