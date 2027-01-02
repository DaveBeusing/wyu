namespace WorldsYetUnseen.Interface;

/// <summary>Writes the instruments as plain text for the present sidebar. Test scripts and players know these words.</summary>
public static class InstrumentText
{
    public const string Escape = "Esc leaves without saving", NoStabilization = "No stabilization";

    /// <summary>Null means that there is nothing to show.</summary>
    public static string? Sidebar(in InstrumentState state) =>
        state.Flight is { } flight ? Flight(flight) : state.Craft is { } craft ? Craft(craft) : null;

    private static string Flight(in FlightReadings flight) => FormattableString.Invariant(
        $"Flight: {(flight.Aborted ? "Aborted" : flight.Leg)}\nPad altitude {flight.Height:F1} m\nSpeed {flight.Speed:F1} m/s\n{(flight.Aborted ? "Leaving without saving" : Escape)}");

    private static string Craft(in CraftReadings craft)
    {
        var mode = craft.Mode == CraftMode.Held && craft.Reason is { } reason ? $"Held: {reason}" : craft.Mode.ToString();
        var charge = craft.Charge switch { CraftCharge.Enough => "", CraftCharge.Low => " · low", _ => " · not enough for the drives" };
        return FormattableString.Invariant(
            $"Modular craft pilot · manual · {mode}\nSpeed {craft.Speed:F1} m/s | Charge {Math.Floor(craft.ChargeLeft * 100):F0} %{charge}\nYaw {craft.Yaw:+0.0;-0.0;0.0} °/s | Pitch {craft.Pitch:+0.0;-0.0;0.0} °/s | Roll {craft.Roll:+0.0;-0.0;0.0} °/s\nThrust: {craft.Thrust}\n{NoStabilization}. Releasing thrust coasts.\n{craft.Controls}").TrimEnd();
    }
}
