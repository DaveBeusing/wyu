using static WorldsYetUnseen.Interface.Tests.Program;

namespace WorldsYetUnseen.Interface.Tests;

internal static class CompassTests
{
    private const double Radius = 4_000;
    // North is the X axis. At this place east is the negative Y axis.
    private static readonly GlobePoint Place = new(0, 0, Radius), North = new(1, 0, 0), East = new(0, -1, 0);

    internal static IEnumerable<(string Name, CompassState State)> Examples()
    {
        var home = new CompassMarker("Home beacon", 312, 4, -24);
        yield return ("compass-empty", new(40, 1, AlwaysVisible: true));
        yield return ("compass-home", new(350, 1, home));
        yield return ("compass-four", new(92, 1, new("Home beacon", 1840, -60, 151), new("Waypoint", 86, 41, 12), new("Your bundle", 214, 0, 12), new("Mark", 640, 2, -170)));
        yield return ("compass-pole", new(210, 0.2f, home with { Degrees = null, Meters = 40, Altitude = -40 }, new("Waypoint", null)));
    }

    internal static void DirectionsAreRightInAllQuadrants()
    {
        (GlobePoint View, double Heading)[] views =
        [
            (North, 0), (North + East, 45), (East, 90), (East - North, 135), (North * -1, 180), (North * -1 - East, 225), (East * -1, 270), (North - East, 315),
        ];
        foreach (var (view, heading) in views)
        {
            // Looking up or down does not turn the compass.
            foreach (var tilt in new[] { -3.0, 0, 3 })
            {
                var bearing = new CompassBearing(Place, view + new GlobePoint(0, 0, tilt));
                Check(Near(bearing.Heading, heading) && bearing.Letters == 1, $"Heading {bearing.Heading} instead of {heading}");
            }
            foreach (var (target, absolute) in views)
            {
                var marker = new CompassBearing(Place, view).Measure("Target", Place + target * 10);
                var turn = marker.Degrees!.Value - (absolute - heading);
                Check(Near(Math.IEEERemainder(turn, 360), 0), $"Target at {absolute} from {heading}: {marker.Degrees}");
            }
        }
    }

    internal static void LettersFadeAtBothPoles()
    {
        foreach (var pole in new[] { 1, -1 })
        {
            CompassBearing At(double degrees)
            {
                var (sin, cos) = Math.SinCos(degrees * Math.PI / 180);
                return new(new(pole * Radius * cos, 0, Radius * sin), new(0, 1, 0));
            }
            Check(At(5).Letters == 1 && At(1.01).Letters == 1 && At(0.4).Letters == 0, "The letters do not fade at a pole");
            Check(At(0.75).Letters is > 0.4f and < 0.6f, "The letters do not fade softly");
            var exact = At(0);
            Check(exact.Heading is null && exact.Letters == 0, "A pole has a direction");
            Check(Near(exact.Measure("Target", new(pole * Radius, 100, 0)).Degrees, 0), "Markers vanish at a pole");
        }
    }

    internal static void TargetsWithoutADirectionStayVisible()
    {
        var bearing = new CompassBearing(Place, North);
        var above = bearing.Measure("Target", new(0, 0, Radius + 40));
        var below = bearing.Measure("Target", new(0, 0, Radius - 40));
        var opposite = bearing.Measure("Target", new(0, 0, -Radius));
        Check(above is { Degrees: null, Altitude: 40, Meters: 40 } && below is { Degrees: null, Altitude: -40 } && opposite is { Degrees: null, Meters: 2 * Radius }, "Vertical targets");
        Check(bearing.Measure("Target", new(0.01, 0, -Radius)).Degrees is null, "The opposite side has a direction");
        Check(Near(bearing.Measure("Target", new(10, 0, -Radius)).Degrees, 0), "The way around the planet is wrong");
        var upright = new CompassBearing(Place, new(0, 0, 1));
        Check(upright.Heading is null && upright.Measure("Target", Place + North * 10) is { Degrees: null, Meters: 10 }, "A view straight up has a direction");
        Check(new CompassBearing(default, North).Measure("Target", Place).Meters is null, "The centre of the planet has directions");
        Check(Texts(new(0, 1, above)).Contains("40 m ↑") && Texts(new(0, 1, below)).Contains("40 m ↓"), "The arrow is missing");
        Check(Texts(new(0, 1, new("Home beacon", 200, 20, 0))).Contains("200 m"), "A gentle slope has an arrow");
        Check(Texts(new(0, 1, new("Home beacon", null))).Contains("OUT OF RANGE"), "A far target vanishes");
    }

    internal static void MarkersStackAndWaitAtTheEdges()
    {
        foreach (var compact in new[] { false, true })
        {
            var page = compact ? InterfacePage.Fit(960, 540) : InterfacePage.Fit(1920, 1080);
            for (var step = -180; step <= 180; step += 3)
            {
                CompassMarker At(double degrees) => new("Target", 1234, 800, Math.IEEERemainder(step + degrees, 360));
                var marks = Draw(new(step + 180, 1, At(0), At(0), At(4), At(90)), page).Where(mark => mark.Kind != MarkKind.Rectangle && (mark.Kind == MarkKind.Icon || mark.Style.EqualDigits)).ToArray();
                Check(marks.Length == 8, "A marker is missing");
                var panel = Draw(new(step + 180, 1, At(0), At(0), At(4), At(90)), page)[0].Box;
                for (var first = 0; first < marks.Length; first++)
                {
                    Check(panel.Contains(marks[first].Box), $"A marker leaves the panel at {step}: {marks[first]}");
                    for (var second = first + 1; second < marks.Length; second++)
                    {
                        var common = marks[first].Box.Intersect(marks[second].Box);
                        Check(common.Width <= 0 || common.Height <= 0, $"Markers cover each other at {step}: {marks[first]}, {marks[second]}");
                    }
                }
            }
        }
        Check(Texts(new(0, 1, new("Target", 50, 0, 61))).Contains("50 m →") && Texts(new(0, 1, new("Target", 50, 0, -61))).Contains("← 50 m"), "Edge arrows");
        Check(Texts(new(0, 1, new("Target", 50, 0, 59))).Contains("50 m"), "A visible target has an edge arrow");
    }

    internal static void TargetsBehindKeepTheirEdge()
    {
        var page = InterfacePage.Fit(1920, 1080);
        var view = new CompassView(new ViewTests.WideMeasure());
        var changes = 0;
        var before = Left(179.9);
        foreach (var degrees in new[] { -179.9, 179.9, -175, 176, -173, 179 })
        {
            changes += Left(degrees) == before ? 0 : 1;
            before = Left(degrees);
        }
        Check(changes == 0 && Left(-170) != before, "A target behind the player jumps between the edges");
        // Without a bearing nothing may stand where straight ahead is.
        var far = Draw(new(0, 1, new("Home beacon", null)), page).Single(mark => mark.Kind == MarkKind.Icon).Box;
        Check(far.Right < page.Width / 2 - 200, "A target out of range seems to be ahead");

        bool Left(double degrees)
        {
            view.Update(new(0, 1, new("Target", 50, 0, degrees)), page);
            return view.Marks.ToArray().Single(mark => mark.Kind == MarkKind.Icon).Box.Left < page.Width / 2;
        }
    }

    internal static void TheStripFollowsTheView()
    {
        var page = InterfacePage.Fit(1920, 1080);
        var middle = page.Width / 2;
        float Letter(double heading, string letter) => Draw(new(heading, 1, AlwaysVisible: true), page).Single(mark => mark.Text == letter).Box is var box ? (box.Left + box.Right) / 2 : 0;
        Check(Math.Abs(Letter(0, "N") - middle) < 0.01f && Math.Abs(Letter(359, "N") - Letter(1, "N") - 12) < 0.01f, "North jumps when the heading wraps");
        Check(Letter(0, "NE") > middle && Letter(0, "NW") < middle && Letter(90, "E") == Letter(0, "N"), "The letters are mirrored");
        // A marker and the letter of the same direction stand above each other.
        var icon = Draw(new(20, 1, new("Home beacon", 100, 0, 25)), page).Single(mark => mark.Kind == MarkKind.Icon).Box;
        Check(Math.Abs((icon.Left + icon.Right) / 2 - Letter(20, "NE")) < 0.01f, "Markers and letters disagree");
    }

    internal static void TurningBuildsNoText()
    {
        var view = new CompassView(new FixedMeasure());
        var page = InterfacePage.Fit(1920, 1080);
        CompassState At(double heading) => new(heading, 1, new("Home beacon", 312.2, 0, -24 + heading / 100), new("Waypoint", 86, 41, 12), new("Your bundle", 1214, 0, 12));
        for (var round = 0; round < 400; round++)
            view.Update(At(round % 360), page);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var round = 0; round < 400; round++)
            Check(view.Update(At(round % 360 + 0.5), page), "The strip stands still");
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(allocated == 0, $"Turning allocated {allocated} bytes");
    }

    internal static void TheTextNamesEveryTarget()
    {
        var view = new CompassView(new ViewTests.WideMeasure());
        view.Update(new(350, 1, new("Home beacon", 1840, -700, 151.4), new("Waypoint", 86, 41, -12), new("Your bundle", null)), InterfacePage.Fit(1920, 1080));
        Check(view.Mirror == "Heading N\nWaypoint 86 m, bearing -12°, above\nYour bundle out of range\nHome beacon 1.8 km, bearing +151°, below", view.Mirror);
        Check(Texts(new(0, 1, new("Target", 999.6, 0, 0))).Contains("1.0 km") && Texts(new(0, 1, new("Target", 999.4, 0, 0))).Contains("999 m"), "Rounding at one kilometre");
    }

    internal static void TheStripHidesWithoutATarget()
    {
        var page = InterfacePage.Fit(1920, 1080);
        Check(Draw(new(0, 1), page).Length == 0 && Draw(new(0, 1, AlwaysVisible: true), page).Length > 0, "Visibility");
    }

    private sealed class FixedMeasure : ITextMeasure
    {
        public TextSize Measure(string text, in TextStyle style, float maximumWidth = float.PositiveInfinity) => new(text.Length * 10, 26);
    }

    private static Mark[] Draw(CompassState state, InterfacePage page)
    {
        var view = new CompassView(new ViewTests.WideMeasure());
        view.Update(state, page);
        return view.Marks.ToArray();
    }

    private static string[] Texts(CompassState state) => [.. Draw(state, InterfacePage.Fit(1920, 1080)).Where(mark => mark.Kind == MarkKind.Text).Select(mark => mark.Text)];

    private static bool Near(double? value, double expected) => value is { } found && Math.Abs(found - expected) < 1e-6;
}
