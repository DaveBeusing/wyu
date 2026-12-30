using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    // A walker covers the remaining 4 m in one second. Builds take a fraction of that.
    private const double WalkAheadStartMeters = 8;
    private const double WalkAheadReachMeters = 6;
    private static readonly bool WalkPrebuild = Environment.GetEnvironmentVariable("WYU_WALK_PREBUILD") != "off";

    private WalkAheadTerrain? _walkAhead;
    private ulong _walkAheadOrigin;

    private sealed record WalkAheadTerrain(VolumeStreamingWork Work, Task<bool> Build);

    /// <summary>Builds the terrain of the next render origin while the player keeps walking.</summary>
    /// <remarks>The result is only a donor, at most one per origin. The load at the new origin selects, admits and
    /// publishes its own terrain, and builds whatever the donor does not match.</remarks>
    private void PrepareWalkTerrain(VolumeStreamingCoordinator terrain, PlanetVector previous, PlanetWalkState state,
        CancellationToken token)
    {
        var origin = terrain.View.Frame;
        if (!WalkPrebuild || LooseBodySession || _walkAhead is not null || _walkAheadOrigin == origin.Revision ||
            !TryPredictRebase(origin.Origin, previous, state.Position, out var target))
            return;
        _walkAheadOrigin = origin.Revision;
        var selection = SelectTerrain(target, state.Heading);
        PrepareDistantAhead(selection, token);
        if (TryStageAhead(terrain, selection) is { } work)
            _walkAhead = new(work, ExecuteTerrainAsync(work, token, "walk-prebuild"));
    }

    /// <summary>Extends the last step to the distance at which the render origin moves.</summary>
    internal static bool TryPredictRebase(PlanetVector origin, PlanetVector previous, PlanetVector position, out PlanetVector target)
    {
        target = default;
        var offset = Subtract(position, origin);
        var step = Subtract(position, previous);
        var distance = Length(offset);
        var stride = Length(step);
        if (distance < WalkAheadStartMeters || distance > PlanetLocalFrame.RebaseDistanceMeters || stride < 1e-6)
            return false;
        var direction = Scale(step, 1 / stride);
        var along = Dot(offset, direction);
        var travel = Math.Sqrt(along * along - distance * distance +
            PlanetLocalFrame.RebaseDistanceMeters * PlanetLocalFrame.RebaseDistanceMeters) - along;
        // A player walking back towards the origin gets another chance after turning around.
        if (travel > WalkAheadReachMeters)
            return false;
        target = Add(position, Scale(direction, travel));
        return true;
    }

    /// <summary>Hands over the finished donor. The caller disposes it after the load.</summary>
    private async ValueTask<VolumeStreamingWork?> TakeWalkTerrainAsync()
    {
        if (_walkAhead is not { Build: { IsCompletedSuccessfully: true, Result: true } } ahead)
        {
            await DropWalkTerrainAsync().ConfigureAwait(false);
            return null;
        }
        _walkAhead = null;
        return ahead.Work;
    }

    /// <summary>Cancels the donor and waits until its reservation is released.</summary>
    internal async ValueTask DropWalkTerrainAsync()
    {
        if (_walkAhead is not { } ahead)
            return;
        _walkAhead = null;
        ahead.Work.Dispose();
        // The regular load repeats a failed build and reports its error.
        await ((Task)ahead.Build).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
    }
}
