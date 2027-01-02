using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Compression;
using WorldsYetUnseen.PlayCheck;

namespace WorldsYetUnseen.Client.Tests;

// The desktop part of the play check needs a running game. These parts decide its results and when it must stop.
internal static class PlayCheckTests
{
    private static readonly Region Whole = new(0, 0, 1, 1);

    internal static void GuardToleratesOnlyTheJiggler()
    {
        var guard = new InputGuard(100, (500, 500));
        guard.Observe(0, 100, false, (500, 500), false, false);
        guard.Observe(10_000, 200, false, (506, 500), false, false);
        guard.Observe(10_100, 210, false, (500, 500), false, false);
        guard.Observe(76_000, 300, false, (494, 500), false, false);
        Require(guard.Foreign is null, "A jiggler that moves the mouse once a minute must not stop a run.");
        guard.Observe(90_000, 400, false, (495, 500), false, false);
        Require(guard.Foreign == "repeated mouse movement", "A second movement within a minute comes from a person.");

        Require(After(200, false, (509, 500), false, false) == "large mouse movement", "More than 8 pixels come from a person.");
        Require(After(200, false, (900, 700), false, true) is null, "The game centres the cursor itself.");
        Require(After(100, true, (500, 500), false, false) == "key or button", "A held key comes from a person.");
        Require(After(200, true, (900, 500), true, false) is null, "The tool's own click must not stop the run.");

        var drag = new InputGuard(100, (500, 500));
        for (var step = 1; step <= 6; step++)
            drag.Observe(step * 50, (uint)(100 + step), false, (500 + step, 500), false, false);
        Require(drag.Foreign == "long mouse movement", "A slow continuous movement comes from a person.");

        static string? After(uint input, bool key, (int, int) cursor, bool own, bool centred)
        {
            var guard = new InputGuard(100, (500, 500));
            guard.Observe(1000, input, key, cursor, own, centred);
            return guard.Foreign;
        }
    }

    internal static void PicturesAreMeasuredAndWritten()
    {
        // The left half is black, the right half has the blue, green and red values 10, 20 and 30.
        var pixels = new byte[4 * 2 * 4];
        for (var pixel = 0; pixel < 8; pixel++)
            if (pixel % 4 >= 2)
                (pixels[pixel * 4], pixels[pixel * 4 + 1], pixels[pixel * 4 + 2]) = (10, 20, 30);
        var picture = new Picture(4, 2, pixels);
        var black = new Picture(4, 2, new byte[32]);
        var luminance = .0722 * 10 + .7152 * 20 + .2126 * 30;
        var right = picture.Brightness(new(.5, 0, 1, 1));
        Require(Math.Abs(right.Mean - luminance) < 1e-9 && right.Deviation < 1e-6, "One color must have its own brightness and no contrast.");
        Require(Math.Abs(picture.Brightness(Whole).Deviation - luminance / 2) < 1e-9, "Two halves must differ by half their distance.");
        Require(picture.Difference(black, Whole) == 10 && picture.Difference(picture, Whole) == 0, "The difference must be the mean of all channels.");
        // Only the lowest of 20 rows changes, which is half of one band.
        var row20 = new byte[2 * 20 * 4];
        row20.AsSpan(19 * 8).Fill(40);
        Require(new Picture(2, 20, row20).LargestBandDifference(new Picture(2, 20, new byte[160]), 0, 1) == 20,
            "The strongest band must decide.");

        Require(black.Darkened(picture, Whole, 15) == .5 && picture.Darkened(black, Whole, 15) == -.5 && black.Darkened(picture, Whole, 25) == 0,
            "Only darker pixels count as shadow, and brighter ones against it.");

        using var stream = new MemoryStream();
        picture.WritePng(stream);
        var file = stream.ToArray();
        Require(file.AsSpan(1, 3).SequenceEqual("PNG"u8) && BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(16)) == 4 &&
            BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(20)) == 2, "The file must have the picture size.");
        // The end chunk is constant, so it checks the checksum.
        Require(file.AsSpan(^12).SequenceEqual((byte[])[0, 0, 0, 0, 73, 69, 78, 68, 0xAE, 0x42, 0x60, 0x82]), "The chunk checksum is wrong.");
        var start = file.AsSpan().IndexOf("IDAT"u8);
        using var rows = new ZLibStream(new MemoryStream(file, start + 4, BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(start - 4))), CompressionMode.Decompress);
        var row = new byte[13];
        rows.ReadExactly(row);
        Require(row.AsSpan().SequenceEqual((byte[])[0, 0, 0, 0, 0, 0, 0, 30, 20, 10, 30, 20, 10]), "Rows must store red, green and blue.");
    }

    internal static void InterfaceTimesAreWrittenAndRead()
    {
        var file = Path.GetTempFileName();
        try
        {
            var times = new InterfaceTimes(file);
            var started = Stopwatch.GetTimestamp();
            times.Add(started, 400, true);
            times.Add(started + 1, 40, false);
            times.Write();
            var table = new InterfaceTable(File.ReadLines(file));
            Require(table.Column("timestamp").SequenceEqual([started, started + 1]), "The time stamps must survive.");
            Require(table.Column("quads").SequenceEqual([400, 40]) && table.Column("screen").SequenceEqual([1, 0]), "A picture without a screen must be visible in the table.");
            Require(table.Column("cpu_ms").All(static time => time is >= 0 and < 10_000), "The times must be milliseconds.");
            try { table.Column("gpu_ms"); }
            catch (CheckFailedException) { table = null; }
            Require(table is null, "A missing column must fail the check.");
        }
        finally { File.Delete(file); }
        double[] values = [.. Enumerable.Range(1, 200).Select(static value => (double)value)];
        Require(InterfaceTable.Percentile(values, .99) == 198 && InterfaceTable.Percentile(values, .5) == 100 && InterfaceTable.Percentile([7], .99) == 7,
            "The percentile must be a measured value.");
    }

    internal static void PanelTextsAreRead()
    {
        Require(MenuText.Selected("Settings | Window 960x540 | > Mouse 100% | Apply") == "Mouse 100%", "A row between separators must be found.");
        Require(MenuText.Selected("WYU\r\n> New World\r\nUp / Down") == "New World", "A row on its own line must be found.");
        Require(MenuText.Selected("WYU paused | Resume") is null, "A panel without a mark has no selection.");
        Require(MenuText.Position("Frame 16.6 ms / Clear\nX -12.5 Y 4148.0 Z 3.0 / origin 7") == (-12.5, 4148, 3), "The position must be read.");
        Require(MenuText.Position("Aurora status") is null, "Other diagnostics have no position.");
        Require(Math.Abs(MenuText.Aside((0, 4148, 0), (6, 4149, 0), (20, 4147, -1.5)) - 1.5) < 1e-9, "Only the way beside the line must count.");
        Require(MenuText.ObservedFps("Profile 5.0 s | Observed FPS: 59.8 | Max poll gap") == 59.8, "The frame rate must be read.");
        Require(MenuText.Stone("Terrain changed (revision 3)\nStone -9 | Inventory 45") == 45, "The stone after an edit must be read.");
        Require(MenuText.Stone("Ember | Ore 2 | Stone 54\nTarget: Slate") == 54, "The stone in the cave status must be read.");
        Require(MenuText.Stone("Ore +2 | Inventory 7") is null, "Ore is not stone.");
        Require(MenuText.NumberAfter("Scanner: Ember ore 1.5 m\nBearing", "Ember ore ") == 1.5 && MenuText.NumberAfter("Home beacon out of range", "Home beacon ") is null,
            "Only a number right after the text counts.");
        const string Ways = "Home beacon 70 m\nBearing 0° ahead\n\nWaypoint 1 70 m\nBearing -90° left";
        Require(MenuText.LineBelow(Ways, "Waypoint 1 ") == "Bearing -90° left" && MenuText.LineBelow(Ways, "Home beacon ") == "Bearing 0° ahead" &&
            MenuText.LineBelow(Ways, "Waypoint 2 ").Length == 0, "Each place must have its own direction.");
        Require(MenuText.Smelter("Smelter\nUses 1.0 of 1.0 kW\nOre 8/40 · metal 0/40 · next 12 %\n\nU add ore · Shift+U take metal or ore") == (8, 0, 12) &&
            MenuText.Smelter("Coal generator\nCoal 3/40 · 16.0 kWh left") is null, "The content of a smelter must be read.");
        const string Log = "12:00:00 start --scene-view a\n12:00:01.000 WP16 most prop draws so far: 9 for 20 props, landing=False.\n" +
            "12:00:02.000 WP16 most prop draws so far: 310 for 900 props, landing=False.\n12:00:09.000 bye\n";
        Require(MenuText.PeakPropDraws(Log) == 310 && MenuText.PeakPropDraws(Log + "12:01:00 start --scene-view b\n") is null,
            "Only the last value of the last game counts.");
        Require(MenuText.PeakPropShadows(Log) is null && MenuText.PeakPropShadows(Log + "12:00:10.000 WP16 most prop shadows so far: 412 in 6 draws.\n") == 412,
            "Prop shadows must be read beside the draws.");
    }

    internal static void AimFindsAThingBesideTheFirstView()
    {
        using var game = new ViewGame();
        var aim = new Aim(game);
        aim.To((1, -.5));
        Require(Math.Abs(game.Yaw - 1) < 1e-9 && Math.Abs(game.Pitch + .5) < 1e-9, "The mouse must turn by the difference to the last view.");
        var found = aim.Find("Smelter", (.4, -.2));
        Require(found == aim.View && game.Sidebar == "Smelter" && Math.Abs(found.Yaw - game.Yaw) < 1e-9, "The view that shows the thing must be returned.");
        try { aim.Find("Smelter", (-2, 0)); }
        catch (CheckFailedException) { return; }
        throw new InvalidOperationException("A thing out of view must not be found.");
    }

    internal static void CopiedWorldsKeepEmptyFolders()
    {
        var root = Directory.CreateTempSubdirectory("wyu-play-check-").FullName;
        try
        {
            var source = Path.Combine(root, "source");
            Directory.CreateDirectory(Path.Combine(source, "v2", "slot", "staging"));
            File.WriteAllText(Path.Combine(source, "v2", "slot", "volume.a"), "world");
            var target = Path.Combine(root, "copy", "worlds");
            WorldFolder.Copy(source, target);
            Require(Directory.Exists(Path.Combine(target, "v2", "slot", "staging")), "The copy lacks the empty staging folder.");
            Require(File.ReadAllText(Path.Combine(target, "v2", "slot", "volume.a")) == "world", "The copy lacks the saved world.");
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    // Shows one thing a little to the right and above of the direction (0.4, -0.2).
    private sealed class ViewGame : IGame
    {
        internal double Yaw { get; private set; }
        internal double Pitch { get; private set; } = -.2;
        public string Sidebar => Math.Abs(Yaw - .6) < .1 && Math.Abs(Pitch + .05) < .1 ? "Smelter" : "";
        public string Performance => "";
        public string Console => "";
        public (int Width, int Height) ClientSize => (960, 540);
        public (int Width, int Height) MonitorSize => (1920, 1080);
        public (double Scale, bool Physical) Display => (1, true);
        public void Turn(double yaw, double pitch) => (Yaw, Pitch) = (Yaw + yaw, Pitch + pitch);
        public void Send(Key key, bool down) => throw new NotSupportedException();
        public Picture Capture() => throw new NotSupportedException();
        public void Wait(int milliseconds) { }
        public int? WaitForExit(int milliseconds) => throw new NotSupportedException();
        public void RequestClose() => throw new NotSupportedException();
        public void Dispose() { }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
