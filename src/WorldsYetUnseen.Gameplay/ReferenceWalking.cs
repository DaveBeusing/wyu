using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay;

/// <summary>Walking steps on the Far Horizon surface and, with their own limits, in the cave worlds. No renderer or window is needed.</summary>
public static class ReferenceWalking
{
    // A level step gains less than a micrometre of height, because the ground is curved.
    private const double MaximumRise = 0.00001;

    // Contact can leave a remainder of far less than a micrometre per step. The player does not move with it.
    private const double MinimumTravel = 0.0001;

    // A way out of a gap may lead over an edge of this height within this many steps.
    private const double MaximumClimbOut = 0.25;
    private const double ObstacleReach = 0.3;
    private const int ObstacleDirections = 8;
    private const int MaximumClimbOutSteps = 16;

    /// <summary>
    /// Plans one exact step and drops it. The exact step is rare, so its code would otherwise be compiled in the middle of a
    /// walk and hold up that frame. Call it once within an open tick, before the player walks. Returns false while terrain
    /// queries are held, so that the caller can try again.
    /// </summary>
    public static bool TryPrepareExactStep(VolumeStreamingCoordinator terrain, PlanetWalkState state, VolumeQueryLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(terrain);
        _ = terrain.TryPlanMovement(state, 1, 0, VolumeWalkingPolicy.ExactSlide, out var status, limits ?? VolumeQueryLimits.Default);
        return status is not (VolumeQueryStatus.CoverageUnavailable or VolumeQueryStatus.Invalid);
    }

    /// <summary>
    /// Plans one walking step. Close to several surfaces the ordinary sweep can use up its budget without an answer.
    /// It can also end in contact at its final clearance check. That holds the player without gravity, so the same input
    /// would hold them again on every later tick. The exact time-of-impact step then decides the same input within the
    /// same limits. If it gives no answer either, the player stays held.
    /// The ordinary sweep also stops all motion at any contact ahead, even where gentle ground only bends upwards. The
    /// exact step then follows the surface. It counts only if it ends on walkable ground, so it never climbs steep ground.
    /// On a steep edge without walkable ground below, the same contact also stops the fall, in every direction and on every
    /// later tick. There the exact step also counts without ground, as long as it does not lead upwards.
    /// A wall that leans a little under a falling player stops the fall in the same way, even without input.
    /// Between steep ground and a wall every way out can lead upwards at first. The exact step may then rise, but only if the
    /// same input soon leads to walkable ground or lower down. A wall or a long steep slope never does, so it is not climbed.
    /// An explicitly selected preview policy is used alone.
    /// </summary>
    public static VolumeMovementDraft? TryPlanMovement(VolumeStreamingCoordinator terrain, PlanetWalkState state,
        double forward, double right, out VolumeQueryStatus status,
        VolumeWalkingPolicy policy = VolumeWalkingPolicy.None,
        Func<VolumeCapsule, VolumeCapsule, VolumeSweepResult>? obstacles = null, VolumeQueryLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(terrain);
        var queries = limits ?? VolumeQueryLimits.Default;
        var draft = Plan(policy, out status);
        var stopped = status == VolumeQueryStatus.Clear && draft is not null &&
            (forward != 0 || right != 0 || !draft.Result.Grounded) && Distance(draft.Result.State.Position, state.Position) < MinimumTravel;
        if (policy != VolumeWalkingPolicy.None || !stopped && status is not (VolumeQueryStatus.BudgetExceeded or VolumeQueryStatus.Contact))
            return draft;
        var exact = Plan(VolumeWalkingPolicy.ExactSlide, out var exactStatus);
        if (draft is not null && (exact is null || stopped && !exact.Result.Grounded &&
            (draft.Result.Grounded || Rises(exact) && !(BesideObstacle() && LeadsOut(exact)))))
            return draft;
        status = exactStatus;
        return exact;

        bool Rises(VolumeMovementDraft step) => Height(step.Result.State.Position) > Height(state.Position) + MaximumRise;

        // Steep ground alone always leaves a way back down, and the look ahead costs many steps.
        // The body has to move for this: trees and rocks let everybody out of an overlap, so a body at rest never meets them.
        bool BesideObstacle()
        {
            if (obstacles is null)
                return false;
            var up = Scale(state.Position, 1 / Height(state.Position));
            var side = Math.Abs(up.X) < 0.7 ? new PlanetVector(0, up.Z, -up.Y) : new PlanetVector(-up.Z, 0, up.X);
            side = Scale(side, 1 / Height(side));
            var ahead = new PlanetVector(up.Y * side.Z - up.Z * side.Y, up.Z * side.X - up.X * side.Z, up.X * side.Y - up.Y * side.X);
            var body = Body(state.Position);
            if (Meets(up) || Meets(Scale(up, -1)))
                return true;
            for (var direction = 0; direction < ObstacleDirections; direction++)
            {
                var (sine, cosine) = Math.SinCos(direction * Math.Tau / ObstacleDirections);
                if (Meets(Add(Scale(ahead, cosine), Scale(side, sine))))
                    return true;
            }
            return false;

            bool Meets(PlanetVector direction)
            {
                var way = Scale(direction, ObstacleReach);
                return obstacles(body, new(Add(body.A, way), Add(body.B, way), body.Radius)).Status != VolumeQueryStatus.Clear;
            }

            VolumeCapsule Body(PlanetVector foot) => new(Add(foot, Scale(up, PlanetSurfaceWalker.BodyRadius)),
                Add(foot, Scale(up, PlanetSurfaceWalker.BodyHeight - PlanetSurfaceWalker.BodyRadius)), PlanetSurfaceWalker.BodyRadius);
        }

        // Follows the same input ahead without taking the steps.
        bool LeadsOut(VolumeMovementDraft first)
        {
            var start = Height(state.Position);
            var from = state;
            var step = first;
            for (var count = 1; ; count++)
            {
                var next = step.Result.State;
                var rise = Height(next.Position) - start;
                if (rise > MaximumClimbOut || Distance(next.Position, from.Position) < MinimumTravel)
                    return false;
                if (step.Result.Grounded || rise < -MaximumRise)
                    return true;
                if (count >= MaximumClimbOutSteps || PlanFrom(next, VolumeWalkingPolicy.ExactSlide, out var ahead) is not { } following ||
                    ahead != VolumeQueryStatus.Clear)
                    return false;
                (from, step) = (next, following);
            }
        }

        VolumeMovementDraft? Plan(VolumeWalkingPolicy selected, out VolumeQueryStatus result) => PlanFrom(state, selected, out result);

        VolumeMovementDraft? PlanFrom(PlanetWalkState from, VolumeWalkingPolicy selected, out VolumeQueryStatus result) => obstacles is null
            ? terrain.TryPlanMovement(from, forward, right, selected, out result, queries)
            : terrain.TryPlanMovementWithStaticObstacles(from, forward, right, obstacles, selected, out result, queries);
    }

    private static PlanetVector Add(PlanetVector a, PlanetVector b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);

    private static PlanetVector Scale(PlanetVector value, double factor) => new(value.X * factor, value.Y * factor, value.Z * factor);

    private static double Height(PlanetVector position) => Distance(position, default);

    private static double Distance(PlanetVector a, PlanetVector b) =>
        Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y) + (a.Z - b.Z) * (a.Z - b.Z));
}
