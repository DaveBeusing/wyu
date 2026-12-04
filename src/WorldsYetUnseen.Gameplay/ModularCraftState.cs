using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay;

/// <summary>One prescribed pilot's canonical physics state and bounded electrical test reserve.
/// The reserve is fixture configuration, not an inventory item or production energy network.</summary>
public readonly record struct ModularCraftState(AggregateBodyState Body, long EnergyMilliJoules);

[Flags]
public enum ModularCraftCommand : ushort
{
    None = 0,
    Forward = 1,
    Backward = 2,
    Left = 4,
    Right = 8,
    Up = 16,
    Down = 32,
    YawLeft = 64,
    YawRight = 128,
    PitchUp = 256,
    PitchDown = 512,
    RollLeft = 1024,
    RollRight = 2048,
}

/// <summary>A bounded, unpublished actuator request. Resource debit belongs to the same commit as motion.</summary>
public readonly record struct ModularCraftActuation(ModularCraftState Expected, AggregateWrench Wrench,
    long DebitMilliJoules, ModularCraftCommand Command);
