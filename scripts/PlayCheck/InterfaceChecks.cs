using System.Diagnostics;

namespace WorldsYetUnseen.PlayCheck;

/// <summary>The interface that the game draws into its own picture.</summary>
internal sealed partial class Checks
{
    internal const string InterfaceOption = "--game-interface";
    private const string InterfaceTimes = "WYU_DIAG_INTERFACE", GpuTimes = "WYU_DIAG_GPU", InterfaceView = "open-valley";
    private const string Fallback = "shows its separate panels instead of the new interface";
    // Limits of #496 and of the engine. Between the two measured sizes the larger limit counts.
    private const double MaximumInterfaceCpu = .2, MaximumInterfaceGpu = .1, MaximumLargeInterfaceGpu = .3;
    private const int FewestPictures = 200, GpuSeconds = 5;

    /// <summary>Length of the log before the present run.</summary>
    private long _logStart;

    private string GameLog => Path.Combine(report.Root, "client.log");

    private void InterfaceStays() =>
        Check("The interface stays inside the game", 498, "no return to the separate panels", () =>
        {
            using var log = new FileStream(GameLog, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            log.Position = _logStart;
            using var reader = new StreamReader(log);
            var line = MenuText.Lines(reader.ReadToEnd()).FirstOrDefault(static line => line.Contains(Fallback, StringComparison.Ordinal));
            Require(line is null, line ?? "");
            return "stayed";
        });

    // On foot, through a whole flight and back on foot. Every new picture of the interface is in the table.
    private void InterfaceInTheGame()
    {
        Directory.CreateDirectory(data);
        if (!contains(InterfaceTimes))
        {
            Check("The interface is drawn in the game", 498, "from the first step to the landing", () => throw new FeatureMissingException("This build does not measure its interface."));
            return;
        }
        var table = Path.Combine(data, "interface.csv");
        long entered, landed;
        using (var game = launch(["--scene-view", InterfaceView, InterfaceOption], new() { [InterfaceTimes] = table }))
        {
            game.EnterWorld();
            entered = Stopwatch.GetTimestamp();
            game.Hold(Key.W, 4);
            report.AddPicture("interface-foot", "On foot with diagnostics. All words are inside the game", game.Capture());
            game.Press(Key.F6);
            game.UntilText("Flight: ", 20);
            game.UntilText("Flight: Injection", 60);
            report.AddPicture("interface-flight", "Instruments in flight, without the display on foot", game.Capture());
            game.UntilText("Touchdown confirmed", 90);
            game.Wait(1000);
            report.AddPicture("interface-landed", "After the landing: the display on foot is back, without instruments", game.Capture());
            landed = Stopwatch.GetTimestamp();
            game.Close();
        }
        InterfaceStays();
        Check("The interface never vanishes between walking and flying", 496, $"a display, instruments or a text in each of at least {FewestPictures} pictures", () =>
        {
            var times = new InterfaceTable(File.ReadLines(table));
            var shown = times.Column("timestamp").Zip(times.Column("screen")).Where(row => row.First >= entered && row.First <= landed).ToArray();
            // Diagnostics and the reticle are drawn all the time, so the number of quads would hide a gap.
            var empty = shown.Count(static row => row.Second == 0);
            var seen = $"{empty} of {shown.Length} pictures have none";
            Require(shown.Length >= FewestPictures && empty == 0, seen);
            return seen;
        });
        Check("The interface needs little CPU time", 496, Invariant($"at most {MaximumInterfaceCpu} ms for 99 % of its pictures"), () =>
        {
            var times = new InterfaceTable(File.ReadLines(table)).Column("cpu_ms");
            var (median, high) = (InterfaceTable.Percentile(times, .5), InterfaceTable.Percentile(times, .99));
            var seen = Invariant($"median {median:F3} ms, p99 {high:F3} ms, worst {times.Max():F3} ms, {times.Length} pictures");
            Require(times.Length >= FewestPictures && high <= MaximumInterfaceCpu, seen);
            return seen;
        });
        Check("The interface needs little GPU time", 496, Invariant($"at most {MaximumInterfaceGpu} ms more per frame, {MaximumLargeInterfaceGpu} ms above 1920x1080"), () =>
        {
            RequireFeature(contains(GpuTimes), "This build does not write GPU times.");
            // This order cancels a steady drift, such as a graphics card that gets warm.
            var (first, second, third, last) = (Gpu(1, false), Gpu(2, true), Gpu(3, true), Gpu(4, false));
            var (with, without) = ((second.Milliseconds + third.Milliseconds) / 2, (first.Milliseconds + last.Milliseconds) / 2);
            var limit = first.Size.Width * first.Size.Height > 1920 * 1080 ? MaximumLargeInterfaceGpu : MaximumInterfaceGpu;
            var seen = Invariant($"median {with:F2} ms with and {without:F2} ms without at {first.Size.Width}x{first.Size.Height}. Repeats differ by {Math.Abs(second.Milliseconds - third.Milliseconds):F2} and {Math.Abs(first.Milliseconds - last.Milliseconds):F2} ms");
            Require(with - without <= limit, seen);
            return seen;
        });

        ((int Width, int Height) Size, double Milliseconds) Gpu(int number, bool inside)
        {
            var file = Path.Combine(data, $"interface-gpu-{number}.csv");
            // An interrupted run starts again with the same names.
            File.Delete(file);
            string[] view = ["--scene-view", InterfaceView];
            using var game = launch(inside ? [.. view, InterfaceOption] : view, new() { [GpuTimes] = file });
            game.EnterWorld();
            // Plants, clouds and distant hills settle first.
            game.Wait(6000 + GpuSeconds * 1000);
            var size = game.ClientSize;
            game.Close();
            var rows = new InterfaceTable(File.ReadLines(file));
            var drawn = rows.Column("seconds").Zip(rows.Column("gpu_ms")).ToArray();
            var end = drawn.Length == 0 ? 0 : drawn.Max(static row => row.First);
            // A frame without a time stamp has a negative time.
            return (size, InterfaceTable.Percentile(drawn.Where(row => row.Second >= 0 && row.First > end - GpuSeconds).Select(static row => row.Second), .5));
        }
    }
}
