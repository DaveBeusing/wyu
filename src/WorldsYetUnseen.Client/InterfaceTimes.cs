using System.Diagnostics;
using System.Globalization;

namespace WorldsYetUnseen.Client;

/// <summary>WYU_DIAG_INTERFACE=&lt;file&gt; writes the CPU time of every new picture of the interface to a table when the game ends.
/// The table holds the first 65,536 pictures, and its first line counts those left out. One thread at a time may use it.</summary>
internal sealed class InterfaceTimes(string file)
{
    private const int Capacity = 65_536;
    private readonly List<(long At, long Ticks, int Quads, bool Screen)> _rows = new(Capacity);
    private int _dropped;

    internal static InterfaceTimes? Requested { get; } =
        Environment.GetEnvironmentVariable("WYU_DIAG_INTERFACE") is { Length: > 0 } file ? new(file) : null;

    /// <param name="started">Time stamp before the work.</param>
    /// <param name="quads">Size of the picture.</param>
    /// <param name="screen">Whether it holds a screen and not only diagnostics.</param>
    internal void Add(long started, int quads, bool screen)
    {
        if (_rows.Count < Capacity)
            _rows.Add((started, Stopwatch.GetTimestamp() - started, quads, screen));
        else
            _dropped++;
    }

    /// <summary>A file that cannot be written is reported. It must not disturb the end of the game.</summary>
    internal void Write()
    {
        try { WriteTable(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"The times of the interface were not written. {error.Message}");
        }
    }

    private void WriteTable()
    {
        using var output = new StreamWriter(file, append: false);
        // The time stamps of all processes on a computer have the same origin.
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"timestamp;cpu_ms;quads;screen;dropped={_dropped}"));
        foreach (var (at, ticks, quads, screen) in _rows)
            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{at};{ticks * 1000d / Stopwatch.Frequency:F4};{quads};{(screen ? 1 : 0)}"));
    }
}
