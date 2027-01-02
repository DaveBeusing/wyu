namespace WorldsYetUnseen.PlayCheck;

/// <summary>Judges one recorded flight and compares it with an earlier one of the same route.</summary>
internal static class FlightCheck
{
    internal const string Usage = "       PlayCheck --flight <new output directory> <recording> [<earlier recording of the same route>]";
    private const int Issue = 508;
    private const double ShiftLimit = 2, ColorLimit = 2, HoldLimit = 100, FrameLimit = 1;
    private const int ShownJumps = 5, ShownPictures = 12;
    private static readonly string[] Changes = ["to-orbit", "to-ground"];

    internal static int Run(string[] arguments)
    {
        if (arguments is not ([_, _] or [_, _, _]) || Directory.Exists(arguments[0]) || arguments.Skip(1).Any(static path => !File.Exists(Path.Combine(path, "frames.csv"))))
        {
            Console.Error.WriteLine("Usage:\n" + Usage);
            return 2;
        }
        var report = new Report(Path.GetFullPath(arguments[0]));
        var flight = new FlightRecording(arguments[1]);
        Judge(report, flight);
        if (arguments.Length == 3)
            Compare(report, flight, new(arguments[2]));
        return report.Results.Any(static result => result.Outcome == Outcome.Failed) ? 1 : 0;
    }

    internal static void Judge(Report report, FlightRecording flight)
    {
        Add(report, "Flight completed", flight.Problem is null, "lands again", flight.Problem ?? $"{flight.Name}, {flight.Frames.Count} frames");
        if (flight.HasPictures)
        {
            foreach (var change in Changes)
                JudgeChange(report, flight, change);
            JudgeColors(report, flight);
            var ticks = flight.PictureTicks.ToArray();
            foreach (var tick in Enumerable.Range(0, Math.Min(ShownPictures, ticks.Length)).Select(index => ticks[index * ticks.Length / Math.Min(ShownPictures, ticks.Length)]))
                AddPicture(report, $"tick-{tick:D5}", $"Step {tick}", flight.ReadTick(tick)!.Value);
        }
        else
            JudgeTimes(report, flight);
    }

    private static void JudgeChange(Report report, FlightRecording flight, string change)
    {
        var limit = FormattableString.Invariant($"95 % of the outlines move by at most {ShiftLimit} px, mean color by at most {ColorLimit} %");
        if (flight.Read($"{change}-before") is not { } before || flight.Read($"{change}-after") is not { } after)
        {
            report.Add(new("flight", $"Same picture {change}", Issue, Outcome.NotRun, limit, "the recording has no pictures of this change"));
            return;
        }
        AddPicture(report, $"{change}-before", $"Last picture before the change {change}", before);
        AddPicture(report, $"{change}-after", $"First picture after the change {change}, same step and camera", after);
        if ((before.Width, before.Height) != (after.Width, after.Height))
        {
            Add(report, $"Same picture {change}", false, limit, "the pictures have different sizes");
            return;
        }
        var shift = OutlineShift.Measure(before.Pixels, after.Pixels, before.Width, before.Height);
        var index = flight.Frames.ToList().FindIndex(frame => frame.Change == change);
        var color = index > 0 ? Jump(flight.Frames[index - 1], flight.Frames[index]) : double.NaN;
        if (shift.Blocks == 0 && color <= ColorLimit)
        {
            report.Add(new("flight", $"Same picture {change}", Issue, Outcome.NotRun, limit, FormattableString.Invariant($"too dark or empty for outlines, color {color:0.00} %")));
            return;
        }
        // Outlines that vanish are no small movement. A few are lost at the edge of haze and clouds.
        Add(report, $"Same picture {change}", shift is { Blocks: > 0, Lost: <= .05 } && shift.P95 <= ShiftLimit && color <= ColorLimit, limit + ", 5 % of them are lost",
            FormattableString.Invariant($"median {shift.Median:0.0} px, 95 % {shift.P95:0.0} px, largest {shift.Largest:0.0} px, lost {shift.Lost:0.0%} of {shift.Blocks} blocks, color {color:0.00} %"));
    }

    private static void JudgeColors(Report report, FlightRecording flight)
    {
        var jumps = flight.Frames.Zip(flight.Frames.Skip(1)).Select(static pair => (pair.Second, Size: Jump(pair.First, pair.Second)))
            .OrderByDescending(static jump => jump.Size).ToArray();
        Add(report, "No jump of the mean color", jumps.Length != 0 && jumps[0].Size <= ColorLimit, FormattableString.Invariant($"at most {ColorLimit} % between two frames"),
            jumps.Length == 0 ? "no frames" : string.Join(", ", jumps.Take(ShownJumps).Select(static jump =>
                FormattableString.Invariant($"{jump.Size:0.00} % at step {jump.Second.Tick} ({jump.Second.Phase}, {jump.Second.View})"))));
    }

    /// <summary>The largest change of mean red, green or blue in any third of the picture, in percent of white. A third shows
    /// missing ground that the sky above it would hide in the mean of the whole picture.</summary>
    internal static double Jump(FlightFrame first, FlightFrame second) =>
        first.Colors.Zip(second.Colors).Max(static pair => Math.Abs(pair.First - pair.Second)) / 2.55;

    private static void JudgeTimes(Report report, FlightRecording flight)
    {
        foreach (var change in Changes)
            if (flight.Frames.FirstOrDefault(frame => frame.Change == change) is { } held)
                Add(report, $"No held picture {change}", held.Milliseconds <= HoldLimit, $"at most {HoldLimit} ms", FormattableString.Invariant($"{held.Milliseconds:0.0} ms"));
            else
                report.Add(new("flight", $"No held picture {change}", Issue, Outcome.NotRun, $"at most {HoldLimit} ms", "the recording does not reach this change"));
        var rest = Plain(flight).OrderByDescending(static frame => frame.Milliseconds).FirstOrDefault();
        if (rest is not null)
            Add(report, "No other held picture", rest.Milliseconds <= HoldLimit, $"at most {HoldLimit} ms",
                FormattableString.Invariant($"{rest.Milliseconds:0.0} ms at step {rest.Tick} ({rest.Phase}, {rest.View})"));
        foreach (var (section, times) in Sections(flight))
            report.Add(new("flight", $"Frame times {section}", Issue, Outcome.NotRun, "needs an earlier recording",
                FormattableString.Invariant($"median {At(times, .5):0.0} ms, 95 % {At(times, .95):0.0} ms, longest {times[^1]:0.0} ms, {times.Length} frames")));
    }

    internal static void Compare(Report report, FlightRecording flight, FlightRecording earlier)
    {
        if (flight.Name is null || flight.Name != earlier.Name || flight.HasPictures != earlier.HasPictures)
        {
            Add(report, "Comparable flights", false, "two landed recordings of one route and kind",
                $"{flight.Name ?? flight.Problem} against {earlier.Name ?? earlier.Problem}");
            return;
        }
        if (!flight.HasPictures)
        {
            var before = Sections(earlier).ToDictionary(static section => section.Name, static section => section.Times);
            foreach (var (section, times) in Sections(flight))
                if (before.TryGetValue(section, out var old))
                    Add(report, $"Frame times {section}", At(times, .5) <= At(old, .5) + FrameLimit && At(times, .95) <= At(old, .95) + FrameLimit,
                        FormattableString.Invariant($"median and 95 % at most {FrameLimit:0.0} ms above the earlier flight, display rate included"),
                        FormattableString.Invariant($"median {At(old, .5):0.0} to {At(times, .5):0.0} ms, 95 % {At(old, .95):0.0} to {At(times, .95):0.0} ms, longest {old[^1]:0.0} to {times[^1]:0.0} ms"));
            return;
        }
        // Pictures of two builds may differ on purpose, so their difference is shown and not judged.
        var differences = flight.PictureTicks.Intersect(earlier.PictureTicks).Select(tick =>
        {
            var (now, old) = (flight.ReadTick(tick)!.Value, earlier.ReadTick(tick)!.Value);
            return (Tick: tick, Now: now, Old: old, Size: (now.Width, now.Height) == (old.Width, old.Height) ? Picture(now).Difference(Picture(old), new(0, 0, 1, 1)) : double.NaN);
        }).ToArray();
        var largest = differences.OrderByDescending(static difference => difference.Size).Take(3).ToArray();
        report.Add(new("flight", "Pictures against the earlier flight", Issue, Outcome.NotRun, "judged by eye",
            differences.Length == 0 ? "no common steps" : FormattableString.Invariant($"{differences.Length} common steps, mean difference {differences.Average(static difference => difference.Size):0.00} of 255, largest ") +
                string.Join(", ", largest.Select(static difference => FormattableString.Invariant($"{difference.Size:0.00} at step {difference.Tick}")))));
        foreach (var (tick, now, old, _) in largest)
        {
            AddPicture(report, $"difference-{tick:D5}-earlier", $"Step {tick}, earlier flight", old);
            AddPicture(report, $"difference-{tick:D5}-now", $"Step {tick}, this flight", now);
        }
    }

    private static IEnumerable<FlightFrame> Plain(FlightRecording flight) => flight.Frames.Skip(1).Where(static frame => frame.Change.Length == 0);

    private static IEnumerable<(string Name, double[] Times)> Sections(FlightRecording flight) => Plain(flight)
        .GroupBy(static frame => $"{frame.Phase} ({frame.View})")
        .Select(static group => (group.Key, group.Select(static frame => frame.Milliseconds).Order().ToArray()));

    private static double At(double[] sorted, double share) => sorted[Math.Max(0, (int)Math.Ceiling(share * sorted.Length) - 1)];

    private static void Add(Report report, string name, bool passed, string limit, string observed) =>
        report.Add(new("flight", name, Issue, passed ? Outcome.Passed : Outcome.Failed, limit, observed));

    private static Picture Picture((int Width, int Height, byte[] Pixels) picture) => new(picture.Width, picture.Height, picture.Pixels);

    private static void AddPicture(Report report, string name, string shows, (int Width, int Height, byte[] Pixels) picture) =>
        report.AddPicture(name, shows, Picture(picture));
}
