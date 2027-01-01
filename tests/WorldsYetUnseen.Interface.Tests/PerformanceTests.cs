using static WorldsYetUnseen.Interface.Tests.Program;

namespace WorldsYetUnseen.Interface.Tests;

internal static class PerformanceTests
{
    // The F1 text of the game in a test world with weather, aurora, clouds and every status.
    private const string Longest = "Test World | Summit Sea\nBuild 0.1.1+85c29cd3c8b04f2f1f0e6b7a99b7d2d84a1f4c11\nNumpad Enter test actions\n" +
        "Seed 18446744073709551615 / gen 12\n4096 regions / LOD 1/2 1024/3072\nCPU 1234.5 / GPU 2345.6 MiB\n" +
        "Frame 16.7 ms / Waiting for terrain coverage at the edge of the loaded area\nX -4123456.7 Y -4123456.7 Z -4123456.7 / origin 184467\n" +
        "Weather: heavy snow and storm, wind 24.5 m/s, clouds 100 %, tick 18446744073709551615\nAir -40.0 °C\n" +
        "Aurora activity preview + cloud sky requested (shape-only light) + cloud layers + tree cutouts requested + terrain fog requested + cloud interior requested | " +
        "foreground optics admitted (terrain fog coverage may be partial) | ReadyRasterForeground | reason=ForegroundPropOpticalOverlap | " +
        "last observed frame=18446744073709551615 drawFence=18446744073709551615 (not advancing)";

    internal static IEnumerable<(string Name, PerformanceState State)> Examples()
    {
        yield return ("performance-short", new("Engine performance · F1 hide | FPS (observed): 59.9 | GC heap at last collection: 84.1 MiB", new(TimeSpan.FromMicroseconds(84), TimeSpan.FromMicroseconds(310))));
        yield return ("performance-longest", new(Longest, new(TimeSpan.FromMilliseconds(1.25), TimeSpan.FromMilliseconds(12.5))));
    }

    internal static void TheLongestTextIsComplete()
    {
        var state = Examples().Last().State;
        foreach (var (width, height, player) in new[] { (960, 540, 1f), (1920, 1080, 2f), (1920, 1080, 1f), (5120, 2160, 1f) })
        {
            var view = new PerformanceView(new ViewTests.WideMeasure());
            view.Update(state, InterfacePage.Fit(width, height, 1, player));
            var drawn = view.Marks.ToArray().Where(mark => mark.Kind == MarkKind.Text).Select(mark => mark.Text).ToArray();
            Check(string.Join('\n', drawn) == view.Mirror, $"Lines are missing at {width} x {height}: {drawn.Length}");
            Check(string.Join('\n', drawn) == state.FullText.Replace(" | ", "\n", StringComparison.Ordinal), "The text is incomplete");
            Check(drawn[^1] == "Interface 1.25 ms, worst 12.50 ms", drawn[^1]);
        }
        var small = new PerformanceView(new ViewTests.WideMeasure());
        small.Update(Examples().First().State, InterfacePage.Fit(1920, 1080));
        Check(small.Marks[0].Box.Right < 600, "A short text covers the compass");
    }

    internal static void TheCostIsReadableAndHonest()
    {
        var clock = new Clock();
        var meter = new InterfaceCostMeter(clock);
        for (var tick = 1; tick < 10; tick++)
        {
            clock.Ticks = tick * TimeSpan.TicksPerSecond / 10;
            Check(!meter.Add(TimeSpan.FromMilliseconds(tick == 5 ? 9 : 1)) && meter.Last is null, "A part of a second is no value");
        }
        clock.Ticks = TimeSpan.TicksPerSecond;
        Check(meter.Add(TimeSpan.FromMilliseconds(2)) && meter.Last == new InterfaceCost(TimeSpan.FromMilliseconds(1.9), TimeSpan.FromMilliseconds(9)), $"{meter.Last}");
        clock.Ticks = 3 * TimeSpan.TicksPerSecond;
        Check(meter.Add(TimeSpan.FromMilliseconds(1)) && meter.Last == new InterfaceCost(TimeSpan.FromMilliseconds(1), TimeSpan.FromMilliseconds(1)), "An old second counts again");
    }

    private sealed class Clock : TimeProvider
    {
        internal long Ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Ticks;
    }
}
