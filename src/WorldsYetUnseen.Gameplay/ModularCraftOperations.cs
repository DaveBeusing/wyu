using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay;

/// <summary>Manual actuator mapping only. No stabilization, guidance, research, resource network or flight computer.</summary>
public static class ModularCraftOperations
{
    public const double TranslationForceNewtons = 16;
    public const double UpForceNewtons = 800;
    public const double RotationJetForceNewtons = 0.25;
    public const double RotationLeverMeters = 0.25;
    public const long TranslationDebitMilliJoules = 100;
    public const long RotationDebitMilliJoules = 200;
    private const ModularCraftCommand KnownCommands = (ModularCraftCommand)4095;

    public static bool IsValid(ModularCraftState state) =>
        state.EnergyMilliJoules is >= 0 and <= ModularCraftFixture.MaximumEnergyMilliJoules &&
        AggregateDynamics.IsValid(ModularCraftFixture.Definition, state.Body);

    public static bool TryPlan(ModularCraftState state, ModularCraftCommand command, out ModularCraftActuation actuation)
    {
        actuation = default;
        if (!IsValid(state) || state.Body.Tick == ulong.MaxValue || (command & ~KnownCommands) != 0)
            return false;
        var wrench = default(AggregateWrench);
        long debit = 0;
        Translation(ModularCraftCommand.Forward, new(TranslationForceNewtons, 0, 0));
        Translation(ModularCraftCommand.Backward, new(-TranslationForceNewtons, 0, 0));
        Translation(ModularCraftCommand.Left, new(0, -TranslationForceNewtons, 0));
        Translation(ModularCraftCommand.Right, new(0, TranslationForceNewtons, 0));
        Translation(ModularCraftCommand.Up, new(0, 0, UpForceNewtons));
        Translation(ModularCraftCommand.Down, new(0, 0, -TranslationForceNewtons));
        // Force couples cancel net force; signs follow the declared forward/right/up basis.
        Couple(ModularCraftCommand.YawLeft, new(0, -RotationLeverMeters, 0), new(-RotationJetForceNewtons, 0, 0));
        Couple(ModularCraftCommand.YawRight, new(0, -RotationLeverMeters, 0), new(RotationJetForceNewtons, 0, 0));
        Couple(ModularCraftCommand.PitchUp, new(0, 0, RotationLeverMeters), new(-RotationJetForceNewtons, 0, 0));
        Couple(ModularCraftCommand.PitchDown, new(0, 0, RotationLeverMeters), new(RotationJetForceNewtons, 0, 0));
        Couple(ModularCraftCommand.RollLeft, new(0, RotationLeverMeters, 0), new(0, 0, RotationJetForceNewtons));
        Couple(ModularCraftCommand.RollRight, new(0, RotationLeverMeters, 0), new(0, 0, -RotationJetForceNewtons));
        if (debit > state.EnergyMilliJoules)
            return false;
        actuation = new(state, wrench, debit, command);
        return true;

        void Translation(ModularCraftCommand flag, PlanetVector force)
        {
            if ((command & flag) == 0) return;
            wrench += At(force, ModularCraftFixture.Definition.MassProperties.LocalCenterOfMass);
            debit += TranslationDebitMilliJoules;
        }
        void Couple(ModularCraftCommand flag, PlanetVector lever, PlanetVector force)
        {
            if ((command & flag) == 0) return;
            var center = ModularCraftFixture.Definition.MassProperties.LocalCenterOfMass;
            wrench += At(force, Add(center, lever));
            wrench += At(Scale(force, -1), Add(center, Scale(lever, -1)));
            debit += RotationDebitMilliJoules;
        }
        AggregateWrench At(PlanetVector force, PlanetVector point) =>
            AggregateWrench.AtLocalPoint(ModularCraftFixture.Definition, state.Body, Rotate(state.Body.Orientation, force), point);
    }

    /// <summary>Stage both motion and debit after the caller verifies solver coverage/publication.
    /// A rejected/stale completion returns the original state; the caller owns the atomic Core commit.</summary>
    public static bool TryComplete(ModularCraftState state, ModularCraftActuation actuation,
        AggregateBodyState proposed, out ModularCraftState next)
    {
        next = state;
        if (!TryPlan(state, actuation.Command, out var expected) || expected != actuation ||
            proposed.BodyId != state.Body.BodyId || proposed.Revision != state.Body.Revision ||
            proposed.Tick != state.Body.Tick + 1 || !AggregateDynamics.IsValid(ModularCraftFixture.Definition, proposed))
            return false;
        next = new(proposed, state.EnergyMilliJoules - actuation.DebitMilliJoules);
        return true;
    }

    private static PlanetVector Add(PlanetVector a, PlanetVector b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    private static PlanetVector Scale(PlanetVector a, double s) => new(a.X * s, a.Y * s, a.Z * s);
    private static PlanetVector Cross(PlanetVector a, PlanetVector b) => new(a.Y*b.Z-a.Z*b.Y,a.Z*b.X-a.X*b.Z,a.X*b.Y-a.Y*b.X);
    private static PlanetVector Rotate(PlanetFlightOrientation q, PlanetVector v)
    {
        var axis = new PlanetVector(q.X, q.Y, q.Z);
        var t = Scale(Cross(axis, v), 2);
        return Add(v, Add(Scale(t, q.W), Cross(axis, t)));
    }
}
