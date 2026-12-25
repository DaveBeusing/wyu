using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay;

/// <summary>Walking steps on the Far Horizon surface. No renderer or window is needed.</summary>
public static class ReferenceWalking
{
    /// <summary>
    /// Plans one walking step. Close to several surfaces the ordinary sweep can use up its budget without an answer.
    /// The exact time-of-impact step then decides the same input within the same limits.
    /// An explicitly selected preview policy is used alone.
    /// </summary>
    public static VolumeMovementDraft? TryPlanMovement(VolumeStreamingCoordinator terrain, PlanetWalkState state,
        double forward, double right, out VolumeQueryStatus status,
        VolumeWalkingPolicy policy = VolumeWalkingPolicy.None,
        Func<VolumeCapsule, VolumeCapsule, VolumeSweepResult>? obstacles = null)
    {
        ArgumentNullException.ThrowIfNull(terrain);
        var draft = Plan(policy, out status);
        return draft is null && status == VolumeQueryStatus.BudgetExceeded && policy == VolumeWalkingPolicy.None
            ? Plan(VolumeWalkingPolicy.ExactSlide, out status) : draft;

        VolumeMovementDraft? Plan(VolumeWalkingPolicy selected, out VolumeQueryStatus result) => obstacles is null
            ? terrain.TryPlanMovement(state, forward, right, selected, out result)
            : terrain.TryPlanMovementWithStaticObstacles(state, forward, right, obstacles, selected, out result);
    }
}
