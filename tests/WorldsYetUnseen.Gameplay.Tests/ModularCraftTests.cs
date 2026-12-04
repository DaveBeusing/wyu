using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay.Tests;

internal static class ModularCraftTests
{
    internal static void AggregateFixtureAndGrid()
    {
        var definition = ModularCraftFixture.Definition;
        Require(definition.Elements.Length == 6 && ModularCraftFixture.Components.Length == 6,
            "Six explicitly connected grid components form the prescribed aggregate.");
        Near(80, definition.MassProperties.Mass);
        Equal(new(0.25, 0.1875, 0.25), definition.MassProperties.LocalCenterOfMass);
        var inertia = definition.MassProperties.Inertia;
        Near(145d / 48, inertia.XX); Near(10d / 3, inertia.YY); Near(145d / 48, inertia.ZZ);
        Near(0, inertia.XY); Near(0, inertia.XZ); Near(0.625, inertia.YZ);
        foreach (var component in ModularCraftFixture.Components)
        {
            var element = definition.Elements[(int)component.Id - 1];
            Equal(new(0.25, 0.25, 0.25), element.Size);
            Equal(new((component.X + 0.5) * ConstructionGridBounds.CellMeters,
                (component.Y + 0.5) * ConstructionGridBounds.CellMeters,
                (component.Z + 0.5) * ConstructionGridBounds.CellMeters), element.LocalCenter);
        }
        var state = Initial();
        Require(ModularCraftOperations.IsValid(state) && state.Body.Tick == 0 &&
            state.EnergyMilliJoules == ModularCraftFixture.MaximumEnergyMilliJoules,
            "Creation admits canonical state and exactly one bounded test reserve.");
    }

    internal static void ManualActuatorsProducePhysicalWrenches()
    {
        var state = Initial();
        Require(ModularCraftOperations.TryPlan(state, ModularCraftCommand.Forward, out var forward), "Forward plan.");
        Equal(new(16, 0, 0), forward.Wrench.Force); Equal(default, forward.Wrench.Torque);
        Require(forward.DebitMilliJoules == 100, "One commanded translation actuator has the fixed fixture debit.");
        Require(ModularCraftOperations.TryPlan(state, ModularCraftCommand.Up, out var up), "Up plan.");
        Equal(new(0, 0, 800), up.Wrench.Force);
        CheckCouple(state, ModularCraftCommand.YawLeft, new(0, 0, -0.125));
        CheckCouple(state, ModularCraftCommand.PitchUp, new(0, -0.125, 0));
        CheckCouple(state, ModularCraftCommand.RollLeft, new(0.125, 0, 0));
        Require(ModularCraftOperations.TryPlan(state, ModularCraftCommand.Forward | ModularCraftCommand.Backward |
            ModularCraftCommand.YawLeft | ModularCraftCommand.YawRight, out var opposed), "Opposed actuators.");
        Equal(default, opposed.Wrench.Force); Equal(default, opposed.Wrench.Torque);
        Require(opposed.DebitMilliJoules == 600, "Opposing enabled jets cancel force/torque but both consume reserve.");

        var half = Math.Sqrt(0.5);
        var rotated = ModularCraftFixture.Create(new(0, 0, 17), new(0, 0, half, half));
        Require(ModularCraftOperations.TryPlan(rotated, ModularCraftCommand.Forward, out var world), "Rotated forward.");
        Equal(new(0, 16, 0), world.Wrench.Force); Equal(default, world.Wrench.Torque);
        // Body is already spinning: no manual command must not apply hidden stabilization.
        var drifting = state with { Body = state.Body with { LinearMomentum = new(80, 0, 0), AngularMomentum = new(0, 0, 0.1) } };
        Require(ModularCraftOperations.TryPlan(drifting, ModularCraftCommand.None, out var coast), "Coast while moving.");
        Equal(default, coast.Wrench.Force); Equal(default, coast.Wrench.Torque);
        Require(coast.DebitMilliJoules == 0, "Inertial coasting has no propulsion debit.");
    }

    internal static void CompletionStagesMotionAndDebitTogether()
    {
        var original = Initial();
        Require(ModularCraftOperations.TryPlan(original, ModularCraftCommand.Forward, out var plan), "Plan.");
        var step = AggregateDynamics.Step(ModularCraftFixture.Definition, original.Body, plan.Wrench, default);
        Require(step.Status == AggregateStatus.Advanced, "Groundwork produces the physical candidate.");
        Require(original.Body.Tick == 0 && original.EnergyMilliJoules == 1_000_000, "Planning never mutates committed state.");
        Require(ModularCraftOperations.TryComplete(original, plan, step.State, out var committed), "Stage verified motion/debit.");
        Require(committed.Body == step.State && committed.EnergyMilliJoules == 999_900, "One value contains both changes.");
        Require(!ModularCraftOperations.TryComplete(committed, plan, step.State, out var repeated) && repeated == committed,
            "A repeated stale completion cannot debit twice.");
        Reject(original, plan, original.Body);
        Reject(original, plan, step.State with { BodyId = 99 });
        Reject(original, plan, step.State with { Revision = 2 });
        Reject(original, plan, step.State with { Anchor = new(double.NaN, 0, 0) });
        Reject(original, plan with { DebitMilliJoules = -100 }, step.State);
        Reject(original, plan with { Wrench = default }, step.State);
        Reject(original with { EnergyMilliJoules = 999_999 }, plan, step.State);

        var empty = original with { EnergyMilliJoules = 0 };
        Require(ModularCraftOperations.TryPlan(empty, ModularCraftCommand.None, out var coast), "Empty reserve can coast.");
        var falling = AggregateDynamics.Step(ModularCraftFixture.Definition, empty.Body, coast.Wrench, new(0, 0, -1));
        Require(falling.Status == AggregateStatus.Advanced && falling.State.LinearMomentum.Z < 0 &&
            ModularCraftOperations.TryComplete(empty, coast, falling.State, out var fallen) && fallen.EnergyMilliJoules == 0,
            "Gravity can change motion without propulsion debit.");
    }

    internal static void InvalidAndInsufficientReserveStayBounded()
    {
        var state = Initial();
        Require(!ModularCraftOperations.IsValid(default) &&
            !ModularCraftOperations.IsValid(state with { EnergyMilliJoules = -1 }) &&
            !ModularCraftOperations.IsValid(state with { EnergyMilliJoules = 1_000_001 }), "Reserve and body admission are bounded.");
        Require(!ModularCraftOperations.TryPlan(state, (ModularCraftCommand)4096, out _) &&
            !ModularCraftOperations.TryPlan(state with { Body = state.Body with { Tick = ulong.MaxValue } },
                ModularCraftCommand.None, out _), "Unknown commands and exhausted tick space reject before arithmetic.");
        var low = state with { EnergyMilliJoules = 99 };
        Require(!ModularCraftOperations.TryPlan(low, ModularCraftCommand.Forward, out _), "Insufficient reserve cannot grant thrust.");
        low = low with { EnergyMilliJoules = 100 };
        Require(ModularCraftOperations.TryPlan(low, ModularCraftCommand.Forward, out var plan), "Exact debit is allowed.");
        var next = AggregateDynamics.Step(ModularCraftFixture.Definition, low.Body, plan.Wrench, default);
        Require(ModularCraftOperations.TryComplete(low, plan, next.State, out var empty) && empty.EnergyMilliJoules == 0,
            "Exact debit reaches zero without underflow.");
        Require(!ModularCraftOperations.TryPlan(empty, ModularCraftCommand.Up, out _) &&
            !ModularCraftOperations.TryPlan(state with { Body = state.Body with { AngularMomentum = new(double.PositiveInfinity, 0, 0) } },
                ModularCraftCommand.None, out _), "Empty and nonfinite states cannot emit a powered request.");
    }

    private static ModularCraftState Initial() => ModularCraftFixture.Create(new(0, 0, 17), PlanetFlightOrientation.Identity);
    private static void CheckCouple(ModularCraftState state, ModularCraftCommand command, PlanetVector torque)
    {
        Require(ModularCraftOperations.TryPlan(state, command, out var plan), "Manual pair.");
        Equal(default, plan.Wrench.Force); Equal(torque, plan.Wrench.Torque);
        Require(plan.DebitMilliJoules == 200, "Two rotation jets have a fixed pair debit.");
    }
    private static void Reject(ModularCraftState old, ModularCraftActuation plan, AggregateBodyState candidate) =>
        Require(!ModularCraftOperations.TryComplete(old, plan, candidate, out var result) && result == old,
            "Rejected completion preserves the complete original value.");
    private static void Near(double expected, double actual) => Require(Math.Abs(expected - actual) <= 1e-10, "Analytic scalar.");
    private static void Equal(PlanetVector expected, PlanetVector actual)
    {
        Near(expected.X, actual.X); Near(expected.Y, actual.Y); Near(expected.Z, actual.Z);
    }
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
}
