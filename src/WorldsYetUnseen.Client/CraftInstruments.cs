using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using WorldsYetUnseen.Interface;

namespace WorldsYetUnseen.Client;

/// <summary>Reads the instruments of the craft pilot from a committed state.</summary>
internal static class CraftInstruments
{
    /// <summary>About 17 seconds with one drive at 60 steps in a second.</summary>
    internal const long LowEnergyMilliJoules = ModularCraftFixture.MaximumEnergyMilliJoules / 10;

    /// <param name="works">The drives of the last step.</param>
    /// <param name="refused">The player asked for more drives than the charge can supply.</param>
    internal static CraftReadings Read(ModularCraftState state, ModularCraftCommand works, bool refused, CraftMode mode, string? reason, string controls)
    {
        var velocity = AggregateDynamics.GetLinearVelocity(ModularCraftFixture.Definition, state.Body);
        // The craft looks along +X with +Y on its right, so its turn rates are these axes of its own frame.
        var turn = ToCraft(state.Body.Orientation, AggregateDynamics.GetAngularVelocity(ModularCraftFixture.Definition, state.Body));
        var energy = state.EnergyMilliJoules;
        return new(mode, Thrust(works), FlightVector.Length(velocity), Degrees(turn.Z), Degrees(-turn.Y), Degrees(-turn.X),
            (double)energy / ModularCraftFixture.MaximumEnergyMilliJoules,
            refused || energy < ModularCraftOperations.TranslationDebitMilliJoules ? CraftCharge.Empty
                : energy < LowEnergyMilliJoules ? CraftCharge.Low : CraftCharge.Enough, reason, controls);
    }

    private static CraftThrust Thrust(ModularCraftCommand command)
    {
        var thrust = CraftThrust.None;
        if (command.HasFlag(ModularCraftCommand.Forward)) thrust |= CraftThrust.Forward;
        if (command.HasFlag(ModularCraftCommand.Backward)) thrust |= CraftThrust.Back;
        if (command.HasFlag(ModularCraftCommand.Left)) thrust |= CraftThrust.Left;
        if (command.HasFlag(ModularCraftCommand.Right)) thrust |= CraftThrust.Right;
        if (command.HasFlag(ModularCraftCommand.Up)) thrust |= CraftThrust.Up;
        if (command.HasFlag(ModularCraftCommand.Down)) thrust |= CraftThrust.Down;
        if ((command & (ModularCraftCommand.YawLeft | ModularCraftCommand.YawRight)) != 0) thrust |= CraftThrust.Yaw;
        if ((command & (ModularCraftCommand.PitchUp | ModularCraftCommand.PitchDown)) != 0) thrust |= CraftThrust.Pitch;
        if ((command & (ModularCraftCommand.RollLeft | ModularCraftCommand.RollRight)) != 0) thrust |= CraftThrust.Roll;
        return thrust;
    }

    private static double Degrees(double radians) => radians * 180 / Math.PI;

    private static PlanetVector ToCraft(PlanetFlightOrientation orientation, PlanetVector vector)
    {
        var axis = new PlanetVector(-orientation.X, -orientation.Y, -orientation.Z);
        var twice = FlightVector.Scale(Cross(axis, vector), 2);
        return FlightVector.Add(vector, FlightVector.Add(FlightVector.Scale(twice, orientation.W), Cross(axis, twice)));
    }

    private static PlanetVector Cross(PlanetVector a, PlanetVector b) => new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
}
