using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    // Whether the previous step ended on ground. A save does not hold it: the first step after Continue finds out again.
    private bool _footing;
    private BreathState _breath;
    // Downward speed that the water leaves in the planned step, or null while walking. Only the ground can take more of it.
    private double? _waterFall;

    /// <summary>Depth of the feet below the sea or a lake, zero or less out of the water. It fills every place below its level,
    /// also a dug one, because the picture shows it there.</summary>
    private double WaterDepth(PlanetVector foot) =>
        cave is null && reference?.WaterLevel(foot) is { } level ? planet.Descriptor.RadiusMeters + level - Length(foot) : 0;

    private bool IsUnderWater(PlanetVector foot) => WaterDepth(foot) > ReferenceSwimming.EyeMeters;

    /// <summary>One step in the water, or null with <paramref name="swims"/> false where the player walks.</summary>
    /// <param name="vertical">From -1 (dive) to 1 (rise). Who has no air left rises.</param>
    private VolumeMovementDraft? PlanSwimmingStep(VolumeStreamingCoordinator terrain, PlanetWalkState state, ref double forward,
        ref double right, double vertical, Func<VolumeCapsule, VolumeCapsule, VolumeSweepResult>? obstacles,
        out VolumeQueryStatus status, out bool swims)
    {
        status = VolumeQueryStatus.Clear;
        swims = false;
        _waterFall = null;
        var depth = WaterDepth(state.Position);
        if (depth <= 0)
            return null;
        var step = ReferenceSwimming.Plan(depth, Dot(state.Velocity, Unit(state.Position)), _footing, _breath.IsEmpty ? 1 : vertical);
        (forward, right) = (forward * step.InputScale, right * step.InputScale);
        if (step.VerticalSpeed is not { } speed)
            return null;
        swims = true;
        _waterFall = -speed;
        var draft = terrain.TryPlanMovementInWater(state, forward, right, speed, out status, obstacles);
        // In a narrow gap the way up or down stays open while the way ahead has no answer.
        return draft is null && (forward != 0 || right != 0) && status is VolumeQueryStatus.BudgetExceeded or VolumeQueryStatus.Contact
            ? terrain.TryPlanMovementInWater(state, 0, 0, speed, out status, obstacles) : draft;
    }

    /// <summary>Runs once for each committed step on foot.</summary>
    private void ObserveSwimming(PlanetWalkResult result)
    {
        _footing = result.Grounded;
        _breath = _breath.After(1, IsUnderWater(result.State.Position));
    }

    private string? SwimmingHint(PlanetVector foot)
    {
        if (_breath.Used == 0)
            return WaterDepth(foot) > ReferenceSwimming.FloatMeters - .1 && !_footing
                ? $"{Keys.Name(GameKey.Second)} dive · {Keys.Name(GameKey.Climb)} rise" : null;
        var seconds = (BreathState.Capacity - _breath.Used + SurvivalState.StepsPerSecond - 1) / SurvivalState.StepsPerSecond;
        return _breath.IsEmpty ? "No air left. This costs health until you reach the surface." :
            _breath.IsWarned && IsUnderWater(foot) ? $"Air for {seconds} s. Swim up: {Keys.Name(GameKey.Climb)}" : $"Air {seconds} s";
    }
}
