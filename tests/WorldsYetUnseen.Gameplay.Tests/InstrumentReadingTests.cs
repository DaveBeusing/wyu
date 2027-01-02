using Groundwork.Voxels;
using WorldsYetUnseen.Client;
using WorldsYetUnseen.Interface;

namespace WorldsYetUnseen.Gameplay.Tests;

internal static class InstrumentReadingTests
{
    internal static void TurnRatesFollowTheKeys()
    {
        var half = Math.Sqrt(0.5);
        foreach (var orientation in new PlanetFlightOrientation[] { PlanetFlightOrientation.Identity, new(0, 0, half, half), new(half, 0, 0, half), new(0.5, 0.5, 0.5, 0.5) })
        {
            var start = ModularCraftFixture.Create(new(0, 0, 17), orientation);
            Check(Turn(ModularCraftCommand.YawRight) is { Yaw: > 1, Thrust: CraftThrust.Yaw } yaw && Math.Abs(yaw.Pitch) < yaw.Yaw / 2, "Yaw");
            Check(Turn(ModularCraftCommand.YawLeft).Yaw < -1 && Turn(ModularCraftCommand.PitchUp).Pitch > 1 && Turn(ModularCraftCommand.PitchDown).Pitch < -1, "Pitch");
            Check(Turn(ModularCraftCommand.RollRight).Roll > 1 && Turn(ModularCraftCommand.RollLeft).Roll < -1, "Roll");
            var forward = Turn(ModularCraftCommand.Forward);
            Check(Math.Abs(forward.Speed - 0.2) < 0.01 && forward.Yaw == 0 && forward.Thrust == CraftThrust.Forward, $"Forward: {forward}");

            CraftReadings Turn(ModularCraftCommand command)
            {
                var state = start;
                for (var step = 0; step < 60; step++)
                {
                    Check(ModularCraftOperations.TryPlan(state, command, out var plan), "Plan");
                    var moved = AggregateDynamics.Step(ModularCraftFixture.Definition, state.Body, plan.Wrench, default).State;
                    Check(ModularCraftOperations.TryComplete(state, plan, moved, out state), "Complete");
                }
                return CraftInstruments.Read(state, command, false, CraftMode.Ready, null, "");
            }
        }
    }

    internal static void ChargeNamesWhatTheDrivesCanDo()
    {
        var full = ModularCraftFixture.Create(new(0, 0, 17), PlanetFlightOrientation.Identity);
        Check(Read(full) is { Charge: CraftCharge.Enough, ChargeLeft: 1 }, "Full");
        Check(Read(full with { EnergyMilliJoules = 99_999 }).Charge == CraftCharge.Low, "Low");
        Check(Read(full with { EnergyMilliJoules = 99 }).Charge == CraftCharge.Empty && Read(full with { EnergyMilliJoules = 0 }).Charge == CraftCharge.Empty, "Empty");
        Check(Read(full with { EnergyMilliJoules = 150 }, refused: true).Charge == CraftCharge.Empty, "A turn needs more than is left");

        static CraftReadings Read(ModularCraftState state, bool refused = false) => CraftInstruments.Read(state, default, refused, CraftMode.Ready, null, "");
    }

    internal static void EveryLegHasItsName()
    {
        foreach (var phase in Enum.GetValues<ProceduralFlightPhase>())
            Check(((FlightLeg)phase).ToString() == phase.ToString(), $"{phase} has another name on the display");
        Check(Enum.GetValues<FlightLeg>().Length == Enum.GetValues<ProceduralFlightPhase>().Length, "The display knows another leg");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
