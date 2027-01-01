namespace WorldsYetUnseen.Interface;

/// <summary>What the instruments show in one frame. There is at most one of them, and none on foot.</summary>
public readonly record struct InstrumentState
{
    public FlightReadings? Flight { get; private init; }
    public CraftReadings? Craft { get; private init; }

    public static implicit operator InstrumentState(FlightReadings flight) => new() { Flight = flight };
    public static implicit operator InstrumentState(CraftReadings craft) => new() { Craft = craft };
}

/// <summary>The legs of the automatic flight in their order.</summary>
public enum FlightLeg { Ascent, Injection, Orbit, Brake, Descent, FinalApproach, Landed }

/// <param name="Height">Metres above the pad.</param>
/// <param name="Speed">Metres per second.</param>
/// <param name="Aborted">The player has left the flight, and the session ends.</param>
public readonly record struct FlightReadings(FlightLeg Leg, double Height, double Speed, bool Aborted = false);

public enum CraftMode { Ready, Paused, Held }

/// <summary>How much charge is left for the drives. The rules of the game decide it, never the display.</summary>
public enum CraftCharge { Enough, Low, Empty }

/// <summary>The drives and the jets for turning that work in this frame.</summary>
[Flags]
public enum CraftThrust { None = 0, Forward = 1, Back = 2, Left = 4, Right = 8, Up = 16, Down = 32, Yaw = 64, Pitch = 128, Roll = 256 }

/// <param name="Speed">Metres per second.</param>
/// <param name="Yaw">Degrees per second, positive to the right.</param>
/// <param name="Pitch">Degrees per second, positive upwards.</param>
/// <param name="Roll">Degrees per second, positive to the right.</param>
/// <param name="ChargeLeft">Part of a full charge, 0 to 1.</param>
/// <param name="Reason">Why the craft is held, or null.</param>
/// <param name="Controls">The keys in words. Only the text shows them.</param>
public readonly record struct CraftReadings(CraftMode Mode, CraftThrust Thrust, double Speed, double Yaw, double Pitch, double Roll,
    double ChargeLeft, CraftCharge Charge, string? Reason = null, string Controls = "");
