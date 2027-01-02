using System.Globalization;
using System.Text;

namespace WorldsYetUnseen.Interface;

/// <summary>Instruments at the lower center for the automatic flight and for the craft pilot. One view draws both, so a change
/// between foot, flight and orbit leaves nothing behind.</summary>
public sealed class InstrumentView(ITextMeasure measure) : InterfaceView<InstrumentState>(measure)
{
    private const float WideWidth = 640, CompactWidth = 560, Padding = 12, LabelHeight = 28, ValueHeight = 40, TrackHeight = 4, RowGap = 8;
    private static readonly TextStyle Value = TextStyle.Heading with { EqualDigits = true };
    private static readonly string[] LegNames = ["TAKEOFF", "ENTERING ORBIT", "IN ORBIT", "BRAKING", "DESCENT", "LANDING", "LANDED"];
    private static readonly (CraftThrust Thrust, string Name)[] Drives =
    [
        (CraftThrust.Forward, "FORWARD"), (CraftThrust.Back, "BACK"), (CraftThrust.Left, "LEFT"),
        (CraftThrust.Right, "RIGHT"), (CraftThrust.Up, "UP"), (CraftThrust.Down, "DOWN"),
    ];

    private SteadyNumber _height, _speed, _yaw, _pitch, _roll;

    /// <summary>The room of the highest instrument. Notices stay above it while an instrument is shown.</summary>
    public static Box Area(in InterfacePage page) => Panel(page, 2 * Padding + 3 * LabelHeight + ValueHeight + 2 * RowGap);

    private static Box Panel(in InterfacePage page, float height)
    {
        var width = page.IsCompact ? CompactWidth : WideWidth;
        return Box.At((page.Width - width) / 2, page.Height - page.Margin - height, width, height);
    }

    protected override void Draw(InstrumentState state, in InterfacePage page, Sketch sketch)
    {
        if (state.Flight is { } flight)
            DrawFlight(flight, page, sketch);
        else if (state.Craft is { } craft)
            DrawCraft(craft, page, sketch);
        else
            (_height, _speed, _yaw, _pitch, _roll) = (default, default, default, default, default);
    }

    private void DrawFlight(in FlightReadings flight, in InterfacePage page, Sketch sketch)
    {
        var palette = page.Palette;
        var panel = Panel(page, 2 * Padding + 2 * LabelHeight + ValueHeight + TrackHeight + 2 * RowGap);
        sketch.Fill(panel, palette.Panel, Metrics.Corner);
        var inside = panel.Inset(Padding);
        if (flight.Aborted)
            Warn(inside, "FLIGHT ABORTED", palette.Signal, sketch);
        else
            sketch.Write(inside, LegNames[(int)flight.Leg], TextStyle.Label, palette.Paper);
        Right(inside, flight.Aborted ? "LEAVING WITHOUT SAVING" : "ESC  LEAVE WITHOUT SAVING", palette.Muted, sketch);

        // One line for each leg. Flown legs are full, and the present one is higher.
        var y = inside.Top + LabelHeight + RowGap;
        const int legs = (int)FlightLeg.Landed;
        var step = (inside.Width + Metrics.Step) / legs;
        for (var leg = 0; leg < legs; leg++)
        {
            var now = leg == (int)flight.Leg;
            var extra = now ? Metrics.Line : 0;
            sketch.Fill(Box.At(inside.Left + leg * step, y - extra, step - Metrics.Step, TrackHeight + 2 * extra),
                leg <= (int)flight.Leg ? palette.Paper : palette.Muted.WithOpacity(0.35f));
        }
        y += TrackHeight + RowGap;
        Read(Cell(inside, 0, 2, y), "HEIGHT ABOVE PAD", Meters(ref _height, flight.Height), palette.Paper, palette, sketch);
        Read(Cell(inside, 1, 2, y), "SPEED", Speed(flight.Speed) + " m/s", palette.Paper, palette, sketch);
    }

    private void DrawCraft(in CraftReadings craft, in InterfacePage page, Sketch sketch)
    {
        var palette = page.Palette;
        var panel = Area(page);
        sketch.Fill(panel, palette.Panel, Metrics.Corner);
        var inside = panel.Inset(Padding);
        Warn(inside, "NO STABILIZATION", palette.Signal, sketch);
        var (icon, tone) = craft.Charge switch
        {
            CraftCharge.Enough => (Icon.None, palette.Paper),
            CraftCharge.Low => (Icon.Warning, palette.Signal),
            _ => (Icon.Error, palette.Danger),
        };
        var (mode, modeTone) = craft switch
        {
            { Mode: CraftMode.Paused } => ("PAUSED", palette.Paper),
            { Mode: CraftMode.Held } => (craft.Reason is { } reason ? $"HELD  {reason}" : "HELD", palette.Paper),
            { Charge: CraftCharge.Low } => ("LOW CHARGE", tone),
            { Charge: CraftCharge.Empty } => ("NOT ENOUGH CHARGE", tone),
            _ => ("MANUAL", palette.Muted),
        };
        Right(inside, mode, modeTone, sketch);

        var y = inside.Top + LabelHeight + RowGap;
        var thrust = craft.Thrust;
        bool Works(CraftThrust jets) => (thrust & jets) != 0;
        Read(Cell(inside, 0, 5, y), "SPEED m/s", Speed(craft.Speed), palette.Paper, palette, sketch);
        Read(Cell(inside, 1, 5, y), "YAW °/s", Turn(ref _yaw, craft.Yaw, "→ ", "← "), palette.Paper, palette, sketch, Works(CraftThrust.Yaw));
        Read(Cell(inside, 2, 5, y), "PITCH °/s", Turn(ref _pitch, craft.Pitch, "↑ ", "↓ "), palette.Paper, palette, sketch, Works(CraftThrust.Pitch));
        Read(Cell(inside, 3, 5, y), "ROLL °/s", Turn(ref _roll, craft.Roll, "→ ", "← "), palette.Paper, palette, sketch, Works(CraftThrust.Roll));
        // Rounded down, so a full number is never promised too early.
        var charge = Cell(inside, 4, 5, y);
        sketch.Draw(icon, charge.Right - Metrics.Icon, charge.Top, tone);
        Read(charge, "CHARGE", string.Create(CultureInfo.InvariantCulture, $"{Math.Floor(Math.Clamp(craft.ChargeLeft, 0, 1) * 100):0} %"), tone, palette, sketch);

        y += LabelHeight + ValueHeight + RowGap;
        for (var index = 0; index < Drives.Length; index++)
        {
            var cell = Cell(inside, index, Drives.Length, y) with { Bottom = y + LabelHeight };
            var works = Works(Drives[index].Thrust);
            if (works)
                sketch.Fill(cell, palette.Paper, Metrics.Corner);
            else
                sketch.Outline(cell, palette.Muted.WithOpacity(0.35f), corner: Metrics.Corner);
            sketch.Write(cell, Drives[index].Name, TextStyle.Label with { Alignment = TextAlignment.Center }, works ? palette.Ink : palette.Muted);
        }
    }

    private static Box Cell(Box inside, int index, int count, float top)
    {
        var step = (inside.Width + Metrics.Step) / count;
        return new(inside.Left + index * step, top, inside.Left + (index + 1) * step - Metrics.Step, inside.Bottom);
    }

    private static void Read(Box cell, string name, string value, Tone tone, Palette palette, Sketch sketch, bool works = false)
    {
        // A working jet looks like a working drive.
        if (works)
            sketch.Fill(new(cell.Left - 4, cell.Top, cell.Right, cell.Top + LabelHeight), palette.Paper, Metrics.Corner);
        sketch.Write(cell, name, TextStyle.Label, works ? palette.Ink : palette.Muted);
        sketch.Write(cell with { Top = cell.Top + LabelHeight }, value, Value, tone);
    }

    private static void Warn(Box inside, string text, Tone tone, Sketch sketch)
    {
        sketch.Draw(Icon.Warning, inside.Left, inside.Top, tone);
        sketch.Write(inside with { Left = inside.Left + Metrics.Icon + Metrics.Step }, text, TextStyle.Label, tone);
    }

    private static void Right(Box inside, string text, Tone tone, Sketch sketch) =>
        sketch.Write(inside with { Left = inside.Left + inside.Width / 2 }, text, TextStyle.Label with { Alignment = TextAlignment.Right, MaximumLines = 1 }, tone);

    private static string Meters(ref SteadyNumber number, double meters) => number.Scale(Math.Abs(meters), 10, 1000) switch
    {
        0 => string.Create(CultureInfo.InvariantCulture, $"{number.Read(meters, 0.1):0.0;-0.0;0.0} m"),
        1 => string.Create(CultureInfo.InvariantCulture, $"{number.Read(meters, 1):0;-0;0} m"),
        _ => string.Create(CultureInfo.InvariantCulture, $"{number.Read(meters / 1000, 0.01):0.00;-0.00;0.00} km"),
    };

    private string Speed(double speed) => _speed.Scale(speed, 10) == 0
        ? string.Create(CultureInfo.InvariantCulture, $"{_speed.Read(speed, 0.1):0.0}") : string.Create(CultureInfo.InvariantCulture, $"{_speed.Read(speed, 1):0}");

    // The arrow names the direction and the number only the size.
    private static string Turn(ref SteadyNumber number, double degrees, string positive, string negative)
    {
        var fine = number.Scale(Math.Abs(degrees), 10) == 0;
        var shown = number.Read(degrees, fine ? 0.1 : 1);
        var size = Math.Abs(shown).ToString(fine ? "0.0" : "0", CultureInfo.InvariantCulture);
        return shown > 0 ? positive + size : shown < 0 ? negative + size : size;
    }

    protected override void Describe(InstrumentState state, StringBuilder text) => text.Append(InstrumentText.Sidebar(state));
}

/// <summary>A rounded number that does not flicker. It keeps its step until the value has clearly left it.</summary>
public struct SteadyNumber
{
    private const double Hold = 0.7;
    private double _index, _step;
    private int _scale;

    /// <summary>Chooses between fine, coarse and very coarse steps. Back to a finer one it goes only clearly below the limit.</summary>
    public int Scale(double size, double coarse, double veryCoarse = double.PositiveInfinity)
    {
        const double back = 0.95;
        _scale = size >= veryCoarse || _scale == 2 && size >= veryCoarse * back ? 2
            : size >= coarse || _scale > 0 && size >= coarse * back ? 1 : 0;
        return _scale;
    }

    public double Read(double value, double step)
    {
        var exact = value / step;
        if (step != _step || Math.Abs(exact - _index) > Hold)
            (_index, _step) = (Math.Round(exact), step);
        return _index * step;
    }
}
