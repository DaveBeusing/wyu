using System.Globalization;
using WorldsYetUnseen.PlayCheck;

namespace WorldsYetUnseen.Client.Tests;

/// <summary>The judgement of a recorded flight, with made-up recordings.</summary>
internal static class FlightCheckTests
{
    private const int Width = 400, Height = 300;
    private const string Shift = "Same picture to-orbit", Color = "No jump of the mean color";

    internal static void OutlinesAreFollowedButLightIsIgnored()
    {
        var before = Hills(0, 0);
        Require(OutlineShift.Measure(before, before, Width, Height) is { Blocks: > 20, Lost: 0, Largest: 0 }, "Equal pictures moved.");
        var darker = before.Select(static (value, index) => index % 4 == 3 ? value : (byte)(value * .7 + 9)).ToArray();
        Require(OutlineShift.Measure(before, darker, Width, Height) is { Lost: 0, P95: 0 }, "Another brightness counted as movement.");
        var moved = OutlineShift.Measure(before, Hills(3, 4), Width, Height);
        Require(moved is { Lost: 0, Median: 5, P95: 5 }, $"A movement of 5 px was measured as {moved}.");
        Require(OutlineShift.Measure(before, Hills(200, 90), Width, Height).Lost > .8, "Another landscape was found again.");
        Require(OutlineShift.Measure(new byte[before.Length], before, Width, Height).Blocks == 0, "An empty picture has outlines.");
    }

    internal static void FlightsAreJudged()
    {
        var root = Path.Combine(Path.GetTempPath(), $"wyu-flight-check-{Guid.NewGuid():N}");
        try
        {
            Require(Judge("steady", 1, 100).All(static result => result.Outcome == Outcome.Passed), "A steady flight failed.");
            Require(Failed("moved", 3, 100).SequenceEqual([Shift]), "Moved outlines were not found.");
            // 6 of 255 are 2.35 %. The change of view and the mean color both see it.
            Require(Failed("brighter", 0, 106).SequenceEqual([Shift, Color]), "A jump of the color was not found.");
            Require(Judge("night", 0, 100, dark: true).Count(static result => result.Outcome == Outcome.NotRun && result.Name.StartsWith("Same", StringComparison.Ordinal)) == 2,
                "Dark pictures were judged by their outlines.");
            Require(Failed("stopped", 0, 100, landed: false).SequenceEqual(["Flight completed"]), "A stopped flight counted as complete.");
            Require(Failed("held", 0, 100, pictures: false, hold: 130).SequenceEqual(["No held picture to-orbit"]), "A held picture was not found.");

            var (quick, slow) = (Write("quick", 0, 100, pictures: false, frame: 16), Write("slow", 0, 100, pictures: false, frame: 17.5));
            Require(FlightCheck.Run([Path.Combine(root, "same"), quick, quick]) == 0, "A flight is slower than itself.");
            Require(FlightCheck.Run([Path.Combine(root, "slower"), slow, quick]) == 1 && FlightCheck.Run([Path.Combine(root, "faster"), quick, slow]) == 0,
                "Slower frames were not found.");
            Require(FlightCheck.Run([Path.Combine(root, "same"), quick]) == 2, "An existing report was overwritten.");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }

        string[] Failed(string name, int shift, int color, bool landed = true, bool pictures = true, double hold = 40) =>
            [.. Judge(name, shift, color, landed, pictures, hold).Where(static result => result.Outcome == Outcome.Failed).Select(static result => result.Name)];

        IReadOnlyList<CheckResult> Judge(string name, int shift, int color, bool landed = true, bool pictures = true, double hold = 40, bool dark = false)
        {
            var report = new Report(Path.Combine(root, name + "-report"));
            FlightCheck.Judge(report, new(Write(name, shift, color, landed, pictures, hold, dark: dark)));
            return report.Results;
        }

        string Write(string name, int shift, int color, bool landed = true, bool pictures = true, double hold = 40, double frame = 16, bool dark = false)
        {
            var directory = Directory.CreateDirectory(Path.Combine(root, name)).FullName;
            string Row(int index, string view, string change, double time, int mean) => string.Create(CultureInfo.InvariantCulture,
                $"{index},{index * 12},Ascent,{view},{change},10.00,{time},{(pictures ? string.Join(',', Enumerable.Repeat(mean, 9)) : ",,,,,,,,")}");
            File.WriteAllLines(Path.Combine(directory, "frames.csv"), ["index,tick,phase,view,change,height,ms,r0,g0,b0,r1,g1,b1,r2,g2,b2",
                Row(0, "ground", "", 0, 100), Row(1, "ground", "", frame, 100), Row(2, "globe", "to-orbit", hold, color),
                Row(3, "globe", "", frame, color), Row(4, "ground", "to-ground", 40, color), Row(5, "ground", "", frame, color)]);
            if (landed)
                File.WriteAllText(Path.Combine(directory, "flight.json"), """{"Route":"noon","Seed":42,"StartTick":9000}""");
            if (pictures)
                foreach (var (file, offset) in new[] { ("to-orbit-before", 0), ("to-orbit-after", shift), ("to-ground-before", 0), ("to-ground-after", 0), ("tick-00000", 0) })
                    new ClientPicture(Width, Height, dark ? new byte[Width * Height * 4] : Hills(offset, 0)).Save(Path.Combine(directory, file + ".bmp"));
            return directory;
        }
    }

    // Smooth noise over the whole picture, so every block has outlines in both directions.
    private static byte[] Hills(int right, int down)
    {
        var pixels = new byte[Width * Height * 4];
        for (var y = 0; y < Height; y++)
            for (var x = 0; x < Width; x++)
                for (var channel = 0; channel < 3; channel++)
                    pixels[(y * Width + x) * 4 + channel] = (byte)(100 + 50 * Noise((x - right + 1_000) / 9d, (y - down + 1_000) / 9d));
        return pixels;

        static double Noise(double x, double y)
        {
            var (column, row) = ((int)x, (int)y);
            var (u, v) = (Ease(x - column), Ease(y - row));
            return double.Lerp(double.Lerp(Corner(column, row), Corner(column + 1, row), u),
                double.Lerp(Corner(column, row + 1), Corner(column + 1, row + 1), u), v);
        }

        static double Ease(double t) => t * t * (3 - 2 * t);
        static double Corner(int x, int y) => ((uint)HashCodeOf(x, y) >> 16) / 32767.5 - 1;
        static int HashCodeOf(int x, int y) => unchecked((x * 73856093 ^ y * 19349663) * 83492791 ^ (x * 40503 + y * 9973) * 1_000_003);
    }

    /// <summary>The layout that the client writes.</summary>
    private sealed class ClientPicture(int width, int height, byte[] colors)
    {
        internal void Save(string path)
        {
            using var writer = new BinaryWriter(File.Create(path));
            writer.Write((ushort)0x4d42);
            foreach (var value in new[] { 54 + colors.Length, 0, 54, 40, width, -height })
                writer.Write(value);
            writer.Write((ushort)1);
            writer.Write((ushort)32);
            foreach (var value in new[] { 0, colors.Length, 0, 0, 0, 0 })
                writer.Write(value);
            writer.Write(colors);
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
