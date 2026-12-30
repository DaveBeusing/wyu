using Groundwork.Voxels;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    private const int HomeBeaconMilliseconds = 100;
    private PlanetVector? _home;
    private bool _homeKnown;
    private long _nextHomeBeacon;
    private string? _homeBeacon;

    /// <summary>A new game knows its real start. A continued one predicts it from the seed.</summary>
    private PlanetWalkState StartAtHome(PlanetWalkState start)
    {
        (_home, _homeKnown) = (start.Position, true);
        return start;
    }

    /// <summary>Text for the home beacon while walking. It is read ten times a second, not on every frame.</summary>
    private string? ReadHomeBeacon(PlanetWalkState state)
    {
        if (_constructionOpen)
            return null;
        var now = Environment.TickCount64;
        if (now < _nextHomeBeacon)
            return _homeBeacon;
        _nextHomeBeacon = now + HomeBeaconMilliseconds;
        if (!_homeKnown)
        {
            _home = cave is not null ? HomeBeacon.FindCave()
                : _sceneView?.Place is { } place ? planet.FindStart(place.X, place.Z) : HomeBeacon.Find(planet);
            _homeKnown = true;
        }
        return _homeBeacon = _home is { } home ? HomeBeacon.Describe(state.Position, home, () => ReadLookDirection(state)) : null;
    }

    /// <summary>Joins the parts of the sidebar that are present, with an empty line between them.</summary>
    private static string? JoinSidebar(string? first, string? second) =>
        first is null ? second : second is null ? first : $"{first}\n\n{second}";
}
