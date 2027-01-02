using System.Globalization;

namespace WorldsYetUnseen.PlayCheck;

/// <summary>GPU times in the last seconds of a game, from the table that WYU_DIAG_GPU writes.</summary>
/// <param name="High">The time that 95 % of the frames stay below or reach.</param>
internal readonly record struct FrameTimes(int Frames, double Median, double High, double PerSecond)
{
    internal const int Seconds = 4, FewestFrames = 60;

    internal static FrameTimes Read(IEnumerable<string> table)
    {
        // The first line names the columns. Older builds append a whole table for every game, and only the last one counts. A frame without a time stamp has a negative time.
        var rows = LastTable(table).Select(static line => line.Split(';'))
            .Select(static cells => (At: double.Parse(cells[0], CultureInfo.InvariantCulture), Gpu: double.Parse(cells[1], CultureInfo.InvariantCulture)))
            .Where(static row => row.Gpu >= 0).ToArray();
        if (rows.Length == 0)
            return default;
        var end = rows.Max(static row => row.At);
        var times = rows.Where(row => row.At > end - Seconds).Select(static row => row.Gpu).Order().ToArray();
        return new(times.Length, At(.5), At(.95), times.Length / (double)Seconds);

        double At(double share) => times[(int)Math.Ceiling(share * times.Length) - 1];
    }

    private static List<string> LastTable(IEnumerable<string> lines)
    {
        var rows = new List<string>();
        foreach (var line in lines)
            if (line.StartsWith("seconds;", StringComparison.Ordinal)) rows.Clear();
            else rows.Add(line);
        return rows;
    }
}
