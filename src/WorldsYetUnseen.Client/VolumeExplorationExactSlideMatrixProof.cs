using Groundwork.Voxels;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    // Nine inputs per captured actor: rest, four axes and four diagonals, at the captured unit speed.
    private static readonly (double Forward, double Right)[] ExactSlideInputs =
    [
        (0, 0), (1, 0), (-1, 0), (0, 1), (0, -1),
        (Math.Sqrt(.5), Math.Sqrt(.5)), (Math.Sqrt(.5), -Math.Sqrt(.5)),
        (-Math.Sqrt(.5), Math.Sqrt(.5)), (-Math.Sqrt(.5), -Math.Sqrt(.5)),
    ];

    /// <summary>
    /// Plans, never publishes, the captured input and nine control inputs with the opt-in ExactSlide
    /// policy under the unchanged 2M/64 limits. Every query must complete (never BudgetExceeded),
    /// rest must hold, and every directional input, including the captured blocked one, must move.
    /// </summary>
    internal static (int Moved, int Held) VerifyExactSlideMatrix(VolumeStreamingCoordinator terrain,
        PlanetWalkState state, double capturedForward, double capturedRight, string capture)
    {
        Require(VolumeQueryLimits.Default.TriangleTests == 2_000_000 && VolumeQueryLimits.Default.Iterations == 64,
            "ExactSlide matrix requires unchanged default limits.");
        int moved = 0, held = 0;
        double minimumTravel = double.PositiveInfinity;
        foreach (var (forward, right) in ExactSlideInputs.Prepend((capturedForward, capturedRight)))
        {
            var draft = terrain.TryPlanMovement(state, forward, right, VolumeWalkingPolicy.ExactSlide, out var status);
            Require(status == VolumeQueryStatus.Clear && draft is not null,
                $"{capture}: ExactSlide input ({forward:0.###}, {right:0.###}) refused: {status}.");
            var result = draft!.Result;
            Require(result.Status is PlanetWalkStatus.Moved or PlanetWalkStatus.Held,
                $"{capture}: ExactSlide input ({forward:0.###}, {right:0.###}) returned {result.Status}.");
            var position = result.State.Position;
            Require(double.IsFinite(position.X) && double.IsFinite(position.Y) && double.IsFinite(position.Z),
                $"{capture}: ExactSlide produced a non-finite pose.");
            bool rest = forward == 0 && right == 0;
            Require(rest ? result.Status == PlanetWalkStatus.Held : result.Status == PlanetWalkStatus.Moved,
                $"{capture}: ExactSlide input ({forward:0.###}, {right:0.###}) returned {result.Status}.");
            if (rest) { held++; continue; }
            moved++;
            double dx = position.X - state.Position.X, dy = position.Y - state.Position.Y, dz = position.Z - state.Position.Z;
            minimumTravel = Math.Min(minimumTravel, Math.Sqrt(dx * dx + dy * dy + dz * dz));
        }
        Require(minimumTravel > 0, $"{capture}: ExactSlide reported Moved without changing position.");
        Console.WriteLine(FormattableString.Invariant(
            $"PASS: {capture} ExactSlide matrix: captured input plus {ExactSlideInputs.Length} controls completed within 2M/64, {moved} Moved (minimum travel {minimumTravel:0.####} m), {held} Held at rest, no BudgetExceeded."));
        return (moved, held);
    }
}
