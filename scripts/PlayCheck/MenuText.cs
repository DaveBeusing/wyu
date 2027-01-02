using System.Globalization;
using System.Text.RegularExpressions;

namespace WorldsYetUnseen.PlayCheck;

/// <summary>Reads the text that the game publishes for its panels.</summary>
internal static partial class MenuText
{
    /// <summary>The marked entry of a menu, without the mark, or null when no entry is marked.</summary>
    internal static string? Selected(string panel) => Lines(panel)
        .Where(static line => line.StartsWith("> ", StringComparison.Ordinal)).Select(static line => line[2..]).FirstOrDefault();

    /// <summary>The first line, which names a page of the new interface.</summary>
    internal static string Title(string panel) => Lines(panel).First();

    internal static IEnumerable<string> Lines(string panel) =>
        panel.Replace("\r", "", StringComparison.Ordinal).Split(["\n", " | "], StringSplitOptions.TrimEntries);

    /// <summary>The player's position in the F1 diagnostics.</summary>
    internal static (double X, double Y, double Z)? Position(string performance) =>
        PositionLine().Match(performance) is { Success: true } match
            ? (Number(match, 1), Number(match, 2), Number(match, 3)) : null;

    /// <summary>The carried stone after a dig or fill, or in the cave status.</summary>
    internal static int? Stone(string text) =>
        StoneLine().Match(text) is { Success: true } match ? (int)Number(match, match.Groups[1].Success ? 1 : 2) : null;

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

    /// <summary>The number that follows a text in a panel, or null.</summary>
    internal static double? NumberAfter(string panel, string text)
    {
        var start = panel.IndexOf(text, StringComparison.Ordinal);
        if (start < 0)
            return null;
        var match = LeadingNumber().Match(panel[(start + text.Length)..]);
        return match.Success ? Number(match, 0) : null;
    }

    /// <summary>The line below the first line that starts with a text, or an empty string.</summary>
    internal static string LineBelow(string panel, string start) => Lines(panel)
        .SkipWhile(line => !line.StartsWith(start, StringComparison.Ordinal)).Skip(1).FirstOrDefault() ?? "";

    /// <summary>What the panel of a smelter shows: ore, finished metal and percent of the next metal.</summary>
    internal static (double Ore, double Metal, double Progress)? Smelter(string panel) =>
        NumberAfter(panel, "Ore ") is { } ore && NumberAfter(panel, "metal ") is { } metal && NumberAfter(panel, "next ") is { } progress
            ? (ore, metal, progress) : null;

    /// <summary>The most prop draws that the last started game wrote to its log, or null.</summary>
    internal static double? PeakPropDraws(string log) => LastPeak(log, "WP16 most prop draws so far: ");

    /// <summary>The most shadow-casting props of one frame that the last started game wrote to its log, or null.</summary>
    internal static double? PeakPropShadows(string log) => LastPeak(log, "WP16 most prop shadows so far: ");

    private static double? LastPeak(string log, string peak)
    {
        var start = log.LastIndexOf(" start --", StringComparison.Ordinal);
        var last = log.LastIndexOf(peak, StringComparison.Ordinal);
        return last > start ? NumberAfter(log[last..], peak) : null;
    }

    private static double Number(Match match, int group) => double.Parse(match.Groups[group].Value, CultureInfo.InvariantCulture);

    [GeneratedRegex(@"\bX (-?[0-9.]+) Y (-?[0-9.]+) Z (-?[0-9.]+) / origin")]
    private static partial Regex PositionLine();

    [GeneratedRegex(@"^[0-9]+(\.[0-9]+)?")]
    private static partial Regex LeadingNumber();

    [GeneratedRegex(@"Observed FPS: ([0-9.]+)")]
    private static partial Regex FpsLine();

    [GeneratedRegex(@"Stone [+-][0-9]+ \| Inventory ([0-9]+)|\| Stone ([0-9]+)")]
    private static partial Regex StoneLine();
}
