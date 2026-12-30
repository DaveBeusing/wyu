using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;

namespace WorldsYetUnseen.PlayCheck;

internal enum Outcome { Passed, Failed, NotRun }

/// <param name="Limit">What had to hold.</param>
/// <param name="Observed">What was seen instead of, or in addition to, the limit.</param>
internal sealed record CheckResult(string Run, string Name, int Change, Outcome Outcome, string Limit, string Observed);

/// <summary>Collects results and pictures. Everything is on disk after each entry, so an aborted run loses nothing.</summary>
internal sealed class Report(string directory)
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private readonly List<CheckResult> _results = [];
    private readonly List<(string File, string Shows)> _pictures = [];

    internal string Root { get; } = Directory.CreateDirectory(directory).FullName;
    internal IReadOnlyList<CheckResult> Results => _results;
    internal IReadOnlyList<(string File, string Shows)> Pictures => _pictures;

    internal void Add(CheckResult result)
    {
        // A repeated run replaces its earlier result.
        _results.RemoveAll(earlier => (earlier.Run, earlier.Name) == (result.Run, result.Name));
        _results.Add(result);
        Console.WriteLine($"{result.Outcome,-7} #{result.Change} {result.Name}: {result.Observed}");
        Write();
    }

    internal void AddPicture(string name, string shows, Picture picture)
    {
        var file = $"{name}.png";
        using (var stream = File.Create(Path.Combine(Root, file)))
            picture.WritePng(stream);
        _pictures.RemoveAll(earlier => earlier.File == file);
        _pictures.Add((file, shows));
        Write();
    }

    private void Write()
    {
        File.WriteAllText(Path.Combine(Root, "results.json"), JsonSerializer.Serialize(_results.Select(static result => new
        { result.Run, result.Name, result.Change, Outcome = result.Outcome.ToString(), result.Limit, result.Observed }), Json));
        var page = new StringBuilder("<!DOCTYPE html><meta charset=\"utf-8\"><title>WYU play check</title><style>" +
            "body{font:15px system-ui;margin:24px;max-width:1300px}td,th{padding:4px 12px 4px 0;text-align:left;vertical-align:top}" +
            ".Failed{color:#b00020;font-weight:600}.NotRun{color:#777}figure{display:inline-block;margin:0 16px 16px 0;width:600px}" +
            "img{width:100%}</style><h1>WYU play check</h1><table><tr><th>Result<th>Change<th>Check<th>Limit<th>Observed");
        foreach (var result in _results)
            page.Append(CultureInfo.InvariantCulture, $"<tr><td class=\"{result.Outcome}\">{result.Outcome}<td>#{result.Change}<td>{Text(result.Name)}<td>{Text(result.Limit)}<td>{Text(result.Observed)}");
        page.Append("</table>");
        foreach (var (file, shows) in _pictures)
            page.Append(CultureInfo.InvariantCulture, $"<figure><a href=\"{file}\"><img src=\"{file}\"></a><figcaption>{Text(shows)}</figcaption></figure>");
        File.WriteAllText(Path.Combine(Root, "report.html"), page.ToString());
    }

    private static string Text(string value) => WebUtility.HtmlEncode(value);
}
