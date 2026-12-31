using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    // A walker covers the remaining 4 m in one second. Builds take a fraction of that.
    private const double WalkAheadStartMeters = 8;
    private const double WalkAheadReachMeters = 6;
    // A faster descent is a fall, not a slope or a step. It gets the same second for its build.
    private const double FallMetersPerSecond = 6;
    private const int FallAheadSteps = 60;
    // A walker who turns crosses beside the predicted point. Up to here its terrain window still fits.
    private const double WalkPredictionToleranceMeters = 4;
    private static readonly bool WalkPrebuild = Environment.GetEnvironmentVariable("WYU_WALK_PREBUILD") != "off";

    // A player who turns around needs another window. The limit bounds the background work of a restless player.
    private const int WalkPredictionsPerOrigin = 3;
    private const int WalkPredictionMissSteps = 10;
    private WalkAheadTerrain? _walkAhead;
    private ulong _walkAheadOrigin;
    private int _walkPredictions, _walkMisses;
    private bool _walkStagePending;
    private (PlanetVector Target, VolumeStreamingSelection Selection)? _walkPrediction;

    private sealed record WalkAheadTerrain(VolumeStreamingWork Work, VolumeStreamingSelection Selection, Task<bool> Build);

    /// <summary>Builds the terrain of the next render origin while the player keeps walking.</summary>
    /// <remarks>The result is only a donor, at most one at a time. The load at the new origin selects, admits and
    /// publishes its own terrain, and builds whatever the donor does not match.</remarks>
    private void PrepareWalkTerrain(VolumeStreamingCoordinator terrain, PlanetVector previous, PlanetWalkState state,
        CancellationToken token)
    {
        if (!WalkPrebuild || MeasureR09 || LooseBodySession)
            return;
        PredictWalkTerrain(terrain.View.Frame, previous, state);
        if (!_walkStagePending || _walkPrediction is not { } next)
            return;
        if (_walkAhead is { } outdated)
        {
            if (outdated.Selection.Requests.SequenceEqual(next.Selection.Requests))
            {
                _walkStagePending = false;
                return;
            }
            // Its reservation returns when the cancelled build ends. A later step continues here.
            outdated.Work.Dispose();
            if (!outdated.Build.IsCompleted)
                return;
            _walkAhead = null;
        }
        _walkStagePending = false;
        PrepareDistantAhead(next.Selection, token);
        if (TryStageAhead(terrain, next.Selection) is { } work)
            _walkAhead = new(work, next.Selection, ExecuteTerrainAsync(work, token, "walk-prebuild", reusePublishedAhead: true));
    }

    // Uses only the walked path, never the progress of a build.
    private void PredictWalkTerrain(PlanetLocalFrame origin, PlanetVector previous, PlanetWalkState state)
    {
        if (_walkAheadOrigin != origin.Revision)
        {
            _walkAheadOrigin = origin.Revision;
            _walkPredictions = _walkMisses = 0;
            _walkPrediction = null;
            _walkStagePending = false;
        }
        var falling = IsFalling(previous, state.Position);
        if (!falling && _walkPredictions == WalkPredictionsPerOrigin ||
            !TryPredictRebase(origin.Origin, previous, state.Position, out var target))
            return;
        if (_walkPrediction is { } known)
        {
            // A single step beside an obstacle is not a turn. Caves need the exact window, so only the distance counts there.
            var fits = cave is null ? SupportsWalker(known.Selection, known.Target, target) :
                Length(Subtract(known.Target, target)) <= WalkPredictionToleranceMeters;
            _walkMisses = fits ? 0 : _walkMisses + 1;
            if (_walkMisses < WalkPredictionMissSteps)
                return;
        }
        _walkMisses = 0;
        // Short falls can end before their crossing. The walk after them keeps its own predictions.
        if (!falling)
            _walkPredictions++;
        _walkPrediction = (target, SelectTerrain(target, state.Heading));
        _walkStagePending = true;
    }

    /// <summary>Keeps the predicted terrain window if it still supports the player, so that nothing has to be built again.</summary>
    /// <remarks>The answer depends only on the walked path, never on how far the build ahead has come. Caves select
    /// around the body and keep their exact selection.</remarks>
    private VolumeStreamingSelection? TakeWalkSelection(ulong origin, PlanetVector position)
    {
        var prediction = _walkPrediction;
        _walkPrediction = null;
        return cave is null && _walkAheadOrigin == origin && prediction is { } known &&
            SupportsWalker(known.Selection, known.Target, position) ? known.Selection : null;
    }

    /// <summary>Tests whether every brick in the support halo of the player is present at full detail.</summary>
    internal static bool SupportsWalker(VolumeStreamingSelection selection, PlanetVector target, PlanetVector position)
    {
        if (!(Length(Subtract(target, position)) <= WalkPredictionToleranceMeters))
            return false;
        var foot = selection.Descriptor.SampleAt(position).Vertex;
        var halo = selection.SupportCells;
        var low = new LatticeCoordinate(foot.X - halo, foot.Y - halo, foot.Z - halo).Locate().Brick;
        var high = new LatticeCoordinate(foot.X + halo, foot.Y + halo, foot.Z + halo).Locate().Brick;
        var needed = (high.X - low.X + 1) * (high.Y - low.Y + 1) * (high.Z - low.Z + 1);
        foreach (var request in selection.Requests)
        {
            var brick = request.Brick;
            if (request.Stride == 1 && brick.X >= low.X && brick.X <= high.X && brick.Y >= low.Y && brick.Y <= high.Y &&
                brick.Z >= low.Z && brick.Z <= high.Z)
                needed--;
        }
        return needed == 0;
    }

    private static bool IsFalling(PlanetVector previous, PlanetVector position) =>
        -Dot(Subtract(position, previous), Unit(position)) > FallMetersPerSecond * PlanetSurfaceWalker.StepSeconds;

    /// <summary>Extends the last fixed step to the distance at which the render origin moves.</summary>
    /// <remarks>A walker keeps the direction. A falling player is followed along the accelerating fall instead, because a
    /// fall crosses the whole distance in a fraction of a second.</remarks>
    internal static bool TryPredictRebase(PlanetVector origin, PlanetVector previous, PlanetVector position, out PlanetVector target)
    {
        target = default;
        var offset = Subtract(position, origin);
        var step = Subtract(position, previous);
        var distance = Length(offset);
        var stride = Length(step);
        if (distance > PlanetLocalFrame.RebaseDistanceMeters || stride < 1e-6)
            return false;
        if (IsFalling(previous, position))
        {
            var gain = Scale(Unit(position), -PlanetSurfaceWalker.GravityStrength * PlanetSurfaceWalker.StepSeconds * PlanetSurfaceWalker.StepSeconds);
            target = position;
            for (var ahead = 0; ahead < FallAheadSteps; ahead++)
            {
                step = Add(step, gain);
                target = Add(target, step);
                if (Length(Subtract(target, origin)) > PlanetLocalFrame.RebaseDistanceMeters)
                    return true;
            }
            target = default;
            return false;
        }
        if (distance < WalkAheadStartMeters)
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

    /// <summary>Hands over the donor. The caller disposes it after the load.</summary>
    /// <remarks>A donor for the same window is worth its remaining time, because the load would start the same build again.</remarks>
    private async ValueTask<VolumeStreamingWork?> TakeWalkTerrainAsync(VolumeStreamingSelection next)
    {
        if (_walkAhead is { } running && running.Selection.Requests.SequenceEqual(next.Requests))
            await ((Task)running.Build).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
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
        // A terrain edit drops the donor but keeps the walked path, so the next step builds the edited terrain ahead again.
        _walkStagePending = _walkPrediction is not null;
        ahead.Work.Dispose();
        // The regular load repeats a failed build and reports its error.
        await ((Task)ahead.Build).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
    }
}
