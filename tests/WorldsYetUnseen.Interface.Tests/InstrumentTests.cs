using static WorldsYetUnseen.Interface.Tests.Program;

namespace WorldsYetUnseen.Interface.Tests;

internal static class InstrumentTests
{
    private static readonly CraftReadings Craft = new(CraftMode.Ready, CraftThrust.Forward | CraftThrust.Up | CraftThrust.Yaw, 3.4, 12.3, -0.4, 0, 0.834, CraftCharge.Enough);

    internal static IEnumerable<(string Name, InstrumentState State)> Examples()
    {
        (FlightLeg Leg, double Height, double Speed)[] legs =
        [
            (FlightLeg.Ascent, 8.4, 3.2), (FlightLeg.Injection, 160, 118.4), (FlightLeg.Orbit, 1280, 204.7), (FlightLeg.Brake, 161.2, 96),
            (FlightLeg.Descent, 74, 12.6), (FlightLeg.FinalApproach, 1.24, 0.45), (FlightLeg.Landed, 0, 0),
        ];
        foreach (var (leg, height, speed) in legs)
            yield return ($"flight-{leg}", new FlightReadings(leg, height, speed));
        yield return ("flight-aborted", new FlightReadings(FlightLeg.Brake, 158, 88, Aborted: true));
        yield return ("craft", Craft);
        yield return ("craft-low", Craft with { Thrust = CraftThrust.None, Yaw = -131, Roll = 4.1, ChargeLeft = 0.07, Charge = CraftCharge.Low });
        yield return ("craft-empty", Craft with { Thrust = CraftThrust.None, ChargeLeft = 0, Charge = CraftCharge.Empty });
        yield return ("craft-held", Craft with { Mode = CraftMode.Held, Thrust = CraftThrust.None, Reason = "CoverageUnavailable" });
    }

    internal static void OnlyOneInstrumentIsShown()
    {
        var page = InterfacePage.Fit(1920, 1080);
        var view = new InstrumentView(new ViewTests.WideMeasure());
        foreach (var (name, state) in Examples())
        {
            view.Update(default, page);
            Check(view.Marks.Length == 0 && view.Mirror.Length == 0, $"Something stays on foot before {name}");
            view.Update(state, page);
            var flight = name.StartsWith("flight", StringComparison.Ordinal);
            Check(Count("HEIGHT ABOVE PAD") == (flight ? 1 : 0) && Count("NO STABILIZATION") == (flight ? 0 : 1) && Count("SPEED") + Count("SPEED m/s") == 1, $"{name} shows another instrument");
            Check(InstrumentView.Area(page).Contains(view.Marks[0].Box), $"{name} leaves its room");
        }

        int Count(string text) => view.Marks.ToArray().Count(mark => mark.Text == text);
    }

    internal static void EveryTextHasItsOwnPlace()
    {
        foreach (var page in new[] { InterfacePage.Fit(960, 540), InterfacePage.Fit(1920, 1080) })
        foreach (var (name, state) in Examples())
        {
            var view = new InstrumentView(new ViewTests.WideMeasure());
            view.Update(state, page);
            var texts = view.Marks.ToArray().Where(mark => mark.Kind == MarkKind.Text && mark.Style.Alignment == TextAlignment.Left).ToArray();
            foreach (var mark in texts)
                Check(mark.Box.Height < 1.5 * mark.Style.Size, $"{name} breaks \"{mark.Text}\" on {page.Width} units");
        }
    }

    internal static void DigitsDoNotFlicker()
    {
        var number = new SteadyNumber();
        Check(number.Read(0.45, 0.1) is var first && number.Read(0.449, 0.1) == first && number.Read(0.451, 0.1) == first, "A value between two steps flickers");
        Check(Math.Abs(number.Read(0.58, 0.1) - 0.6) < 1e-9 && number.Read(128.4, 1) == 128 && number.Read(-3, 1) == -3, "A number keeps an old value");
        // Around a limit the form of the number stays as well.
        var height = new InstrumentView(new ViewTests.WideMeasure());
        foreach (var (low, high, unit) in new[] { (9.99, 10.01, "10 m"), (999.8, 1000.4, "1.00 km") })
        {
            foreach (var meters in new[] { high, low, high, low })
            {
                height.Update(new FlightReadings(FlightLeg.Ascent, meters, 0), InterfacePage.Fit(1920, 1080));
                Check(height.Marks.ToArray().Any(mark => mark.Text == unit), $"{meters} m is not {unit}");
            }
        }
        for (var value = 0.0; value < 50; value += 0.013)
            Check(Math.Abs(number.Read(value, 0.1) - value) <= 0.0701, "A number is wrong by more than its step");
    }

    internal static void TheTextKeepsItsWords()
    {
        Check(InstrumentText.Sidebar(default) is null, "Text on foot");
        // The play check waits for "Flight: " and for "Flight: Injection".
        Check(InstrumentText.Sidebar(new FlightReadings(FlightLeg.Injection, 160.04, 42.31)) ==
            "Flight: Injection\nPad altitude 160.0 m\nSpeed 42.3 m/s\nEsc leaves without saving", "The flight text");
        Check(InstrumentText.Sidebar(new FlightReadings(FlightLeg.Orbit, 160, 42, Aborted: true))!.StartsWith("Flight: Aborted\n", StringComparison.Ordinal), "The aborted flight");
        Check(InstrumentText.Sidebar(Craft with { Mode = CraftMode.Held, Reason = "Busy", Charge = CraftCharge.Empty, ChargeLeft = 0.00005, Controls = "W forward" }) ==
            "Modular craft pilot · manual · Held: Busy\nSpeed 3.4 m/s | Charge 0 % · not enough for the drives\nYaw +12.3 °/s | Pitch -0.4 °/s | Roll 0.0 °/s\n" +
            "Thrust: Forward, Up, Yaw\nNo stabilization. Releasing thrust coasts.\nW forward", "The craft text");
    }
}
