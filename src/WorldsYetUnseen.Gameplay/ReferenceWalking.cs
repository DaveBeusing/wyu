using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay;

/// <summary>Walking steps on the Far Horizon surface and, with their own limits, in the cave worlds. No renderer or window is needed.</summary>
public static class ReferenceWalking
{
    // A level step gains less than a micrometre of height, because the ground is curved.
    private const double MaximumRise = 0.00001;

    // Contact can leave a remainder of far less than a micrometre per step. The player does not move with it.
    private const double MinimumTravel = 0.0001;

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
        if (draft is not null && (exact is null || stopped && !exact.Result.Grounded && (draft.Result.Grounded || Rises(exact))))
            return draft;
        status = exactStatus;
        return exact;

        bool Rises(VolumeMovementDraft step) => Height(step.Result.State.Position) > Height(state.Position) + MaximumRise;

        VolumeMovementDraft? Plan(VolumeWalkingPolicy selected, out VolumeQueryStatus result) => obstacles is null
            ? terrain.TryPlanMovement(state, forward, right, selected, out result, queries)
            : terrain.TryPlanMovementWithStaticObstacles(state, forward, right, obstacles, selected, out result, queries);
    }

    private static double Height(PlanetVector position) => Distance(position, default);

    private static double Distance(PlanetVector a, PlanetVector b) =>
        Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y) + (a.Z - b.Z) * (a.Z - b.Z));
}
