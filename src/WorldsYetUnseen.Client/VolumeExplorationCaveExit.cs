using Groundwork.Voxels;
using WorldsYetUnseen.Interface;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    // Fixed shaft route beside the Ember Caves entrance. Every segment is checked against the current terrain.
    private static readonly PlanetVector CaveExitAnchor = new(4137.228939746989, 49.20778064671379, 34.914613340334895);
    private static readonly PlanetVector[] CaveExitRoute =
    [
        .. new PlanetVector[]
        {
            default,
            new(2.5, 2.5, 0),
            new(2.75, 2.5, -0.25),
            new(3, 2.75, -0.25),
            new(3.75, 2.75, -1),
            new(5.25, 4.25, -1),
            new(6.75, 4.25, -2.5),
            new(8.5, 6, -2.5),
            new(11.25, 6, -2.5),
            new(11.25, 11, -2.5),
        }.Select(offset => Add(CaveExitAnchor, offset)),
    ];

    private PlanetVector[] _caveExitRoute = CaveExitRoute;
    private int _caveExitWaypoint = -1;

    private string? ActiveCaveClimbHint => _caveExitWaypoint >= 0 ? "Climbing exit rope" : null;

    private static bool AtCaveExitRope(PlanetWalkState state) =>
        Length(Subtract(state.Position, CaveExitAnchor)) <= 1.2;

    private bool IsUnderground(PlanetWalkState state) =>
        cave is not null && CaveExit.Depth(cave.Field, state.Position) >= CaveExit.MinimumDepth;

    /// <summary>Starts the climb from any place in the cave. Next to the fixed rope its checked route is used.</summary>
    private void StartCaveClimb(VolumeStreamingCoordinator terrain, PlanetWalkState state)
    {
        if (AtCaveExitRope(state))
            _caveExitRoute = CaveExitRoute;
        else
        {
            using var lease = terrain.TryRead();
            _caveExitRoute = lease is null ? [] : CaveExit.Find(cave!.Field, lease, state.Position);
        }
        _caveExitWaypoint = _caveExitRoute.Length > 0 ? 0 : -1;
        if (_caveExitWaypoint < 0)
            Notice("No open way to the surface from here. Mine more space or move to a wider passage.", HudTopic.Movement, HudSeverity.Warning);
    }

    private PlanetVector? NextCaveClimb(PlanetWalkState state)
    {
        while (_caveExitWaypoint >= 0 && _caveExitWaypoint < _caveExitRoute.Length)
        {
            var remaining = Subtract(_caveExitRoute[_caveExitWaypoint], state.Position);
            var distance = Length(remaining);
            if (distance > 0.000001)
                return Scale(remaining, Math.Min(1, 0.12 / distance));
            _caveExitWaypoint++;
        }
        _caveExitWaypoint = -1;
        return null;
    }
}
