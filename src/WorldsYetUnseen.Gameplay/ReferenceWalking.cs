using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay;

/// <summary>Walking steps on the Far Horizon surface. No renderer or window is needed.</summary>
public static class ReferenceWalking
{
    /// <summary>
    /// Plans one walking step. Close to several surfaces the ordinary sweep can use up its budget without an answer.
    /// It can also end in contact at its final clearance check. That holds the player without gravity, so the same input
    /// would hold them again on every later tick. The exact time-of-impact step then decides the same input within the
    /// same limits. If it gives no answer either, the player stays held.
    /// An explicitly selected preview policy is used alone.
    /// </summary>
    public static VolumeMovementDraft? TryPlanMovement(VolumeStreamingCoordinator terrain, PlanetWalkState state,
        double forward, double right, out VolumeQueryStatus status,
        VolumeWalkingPolicy policy = VolumeWalkingPolicy.None,
        Func<VolumeCapsule, VolumeCapsule, VolumeSweepResult>? obstacles = null)
    {
        ArgumentNullException.ThrowIfNull(terrain);
        var draft = Plan(policy, out status);
        if (policy != VolumeWalkingPolicy.None || status is not (VolumeQueryStatus.BudgetExceeded or VolumeQueryStatus.Contact))
            return draft;
        var exact = Plan(VolumeWalkingPolicy.ExactSlide, out var exactStatus);
        if (exact is null && draft is not null)
            return draft;
        status = exactStatus;
        return exact;

        VolumeMovementDraft? Plan(VolumeWalkingPolicy selected, out VolumeQueryStatus result) => obstacles is null
            ? terrain.TryPlanMovement(state, forward, right, selected, out result)
            : terrain.TryPlanMovementWithStaticObstacles(state, forward, right, obstacles, selected, out result);
    }
}
