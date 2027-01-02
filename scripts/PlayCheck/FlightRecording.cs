using System.Buffers.Binary;
using System.Globalization;
using System.Text.Json;

namespace WorldsYetUnseen.PlayCheck;

/// <param name="Colors">Mean red, green and blue of the upper, middle and lower third, or empty in a timed recording.</param>
internal sealed record FlightFrame(int Index, int Tick, string Phase, string View, string Change, double Milliseconds, double[] Colors);

/// <summary>A directory that the client wrote with --flight-recording.</summary>
internal sealed class FlightRecording
{
    private const string Header = "index,tick,phase,view,change,height,ms,r0,g0,b0,r1,g1,b1,r2,g2,b2";
    private readonly string _directory;

    internal FlightRecording(string directory)
    {
        _directory = directory;
        var lines = File.ReadAllLines(Path.Combine(directory, "frames.csv"));
        if (lines is not [Header, ..])
            throw new InvalidDataException($"{directory} has frames of another version.");
        // A crash can cut the last line short.
        Frames = [.. lines.Skip(1).Select(static line => line.Split(',')).Where(static cells => cells.Length == 16).Select(static cells =>
            new FlightFrame((int)Number(cells[0]), (int)Number(cells[1]), cells[2], cells[3], cells[4], Number(cells[6]),
                cells[7].Length == 0 ? [] : [.. cells[7..].Select(Number)]))];
        var error = Path.Combine(directory, "error.txt");
        var summary = Path.Combine(directory, "flight.json");
        if (File.Exists(summary))
        {
            using var json = JsonDocument.Parse(File.ReadAllText(summary));
            var root = json.RootElement;
            Name = FormattableString.Invariant($"{root.GetProperty("Route").GetString()}, seed {root.GetProperty("Seed").GetUInt64()}, start {root.GetProperty("StartTick").GetUInt64()}");
        }
        else
            Problem = File.Exists(error) ? File.ReadLines(error).FirstOrDefault() ?? "unknown error" : "the game ended without a landing or an error";

        static double Number(string cell) => double.Parse(cell, CultureInfo.InvariantCulture);
    }

    internal IReadOnlyList<FlightFrame> Frames { get; }
    internal string? Name { get; }
    /// <summary>Why the flight did not reach the ground again, or null.</summary>
    internal string? Problem { get; }
    internal bool HasPictures => Frames.Count != 0 && Frames[0].Colors.Length != 0;

    internal IEnumerable<int> PictureTicks => Directory.EnumerateFiles(_directory, "tick-*.bmp")
        .Select(static file => int.Parse(Path.GetFileNameWithoutExtension(file).AsSpan(5), CultureInfo.InvariantCulture)).Order();

    internal (int Width, int Height, byte[] Pixels)? ReadTick(int tick) => Read(FormattableString.Invariant($"tick-{tick:D5}"));

    /// <summary>Reads the uncompressed pictures with 32 bits per pixel, top row first, that the client writes.</summary>
    internal (int Width, int Height, byte[] Pixels)? Read(string name)
    {
        var file = Path.Combine(_directory, name + ".bmp");
        if (!File.Exists(file))
            return null;
        var bytes = File.ReadAllBytes(file);
        if (bytes.Length < 54 || bytes[0] != 'B' || bytes[1] != 'M')
            throw new InvalidDataException($"{file} is no picture of a flight.");
        var (width, height) = (BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(18)), -BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(22)));
        if (width <= 0 || height <= 0 || BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(28)) != 32 || bytes.Length != 54 + (long)width * height * 4)
            throw new InvalidDataException($"{file} is no picture of a flight.");
        return (width, height, bytes[54..]);
    }
}
