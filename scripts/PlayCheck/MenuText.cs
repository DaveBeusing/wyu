using System.Globalization;
using System.Text.RegularExpressions;

namespace WorldsYetUnseen.PlayCheck;

/// <summary>Reads the text that the game publishes for its panels.</summary>
internal static partial class MenuText
{
    /// <summary>The marked entry of a menu, without the mark, or null when no entry is marked.</summary>
    internal static string? Selected(string panel) => Lines(panel)
        .Where(static line => line.StartsWith("> ", StringComparison.Ordinal)).Select(static line => line[2..]).FirstOrDefault();

    internal static IEnumerable<string> Lines(string panel) =>
        panel.Replace("\r", "", StringComparison.Ordinal).Split(["\n", " | "], StringSplitOptions.TrimEntries);

    /// <summary>The player's position in the F1 diagnostics.</summary>
    internal static (double X, double Y, double Z)? Position(string performance) =>
        PositionLine().Match(performance) is { Success: true } match
            ? (Number(match, 1), Number(match, 2), Number(match, 3)) : null;

    internal static double Distance((double X, double Y, double Z) a, (double X, double Y, double Z) b) =>
        Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y) + (a.Z - b.Z) * (a.Z - b.Z));

    /// <summary>How far a place lies beside the line through two others. Height does not count.</summary>
    internal static double Aside((double X, double Y, double Z) from, (double X, double Y, double Z) towards, (double X, double Y, double Z) place)
    {
        var (line, way) = (Difference(towards, from), Difference(place, from));
        var side = Cross(from, line);
        return Math.Abs(Dot(way, side)) / Math.Sqrt(Dot(side, side));

        static (double X, double Y, double Z) Difference((double X, double Y, double Z) a, (double X, double Y, double Z) b) =>
            (a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        static double Dot((double X, double Y, double Z) a, (double X, double Y, double Z) b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
        static (double X, double Y, double Z) Cross((double X, double Y, double Z) a, (double X, double Y, double Z) b) =>
            (a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
    }

    /// <summary>The result of the console command "profile", or null while it still runs.</summary>
    internal static double? ObservedFps(string console) =>
        FpsLine().Match(console) is { Success: true } match ? Number(match, 1) : null;

    private static double Number(Match match, int group) => double.Parse(match.Groups[group].Value, CultureInfo.InvariantCulture);

    [GeneratedRegex(@"\bX (-?[0-9.]+) Y (-?[0-9.]+) Z (-?[0-9.]+) / origin")]
    private static partial Regex PositionLine();

    [GeneratedRegex(@"Observed FPS: ([0-9.]+)")]
    private static partial Regex FpsLine();
}
