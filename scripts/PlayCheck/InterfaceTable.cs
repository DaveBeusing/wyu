using System.Globalization;

namespace WorldsYetUnseen.PlayCheck;

/// <summary>A table of times that the game writes when it ends, with the names of its columns in the first line.</summary>
internal sealed class InterfaceTable
{
    private readonly string[] _names;
    private readonly string[][] _rows;

    internal InterfaceTable(IEnumerable<string> lines)
    {
        var cells = lines.Select(static line => line.Split(';')).ToArray();
        _names = cells.Length == 0 ? [] : cells[0];
        _rows = cells.Length == 0 ? [] : cells[1..];
    }

    internal double[] Column(string name)
    {
        var index = Array.IndexOf(_names, name);
        return index < 0 ? throw new CheckFailedException($"The table of the game has no column \"{name}\".")
            : [.. _rows.Select(row => double.Parse(row[index], CultureInfo.InvariantCulture))];
    }

    /// <summary>The value that a share of all values stays below or reaches.</summary>
    internal static double Percentile(IEnumerable<double> values, double share)
    {
        double[] sorted = [.. values.Order()];
        return sorted.Length == 0 ? throw new CheckFailedException("The game measured nothing.") : sorted[(int)Math.Ceiling(share * sorted.Length) - 1];
    }
}
