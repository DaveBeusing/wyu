using System.Diagnostics;
using System.Text;
using WorldsYetUnseen.PlayCheck;

const int QuietSeconds = 60, QuietLimitSeconds = 600, BusyLimitSeconds = 900;
if (args is ["--flight", ..])
    return FlightCheck.Run(args[1..]);
var gameInterface = args.Contains(Checks.InterfaceOption, StringComparer.Ordinal);
args = [.. args.Where(static value => value != Checks.InterfaceOption)];
if (args is not ([_, _] or [_, _, "--only", _]))
{
    Console.Error.WriteLine("Usage: PlayCheck <WorldsYetUnseen.Client.exe> <new output directory> [--only run,run] [--game-interface]");
    Console.Error.WriteLine(FlightCheck.Usage);
    foreach (var run in Checks.All)
        Console.Error.WriteLine($"  {run.Name,-14} about {run.Seconds} s{(run.OnRequest ? ", only with --only" : "")}");
    Console.Error.WriteLine($"  all other runs: about {Checks.All.Where(static run => !run.OnRequest).Sum(static run => run.Seconds) / 60d:0.0} min in the foreground");
    return 2;
}
if (!OperatingSystem.IsWindows())
{
    Console.Error.WriteLine("The play check needs a Windows desktop.");
    return 2;
}
var client = Path.GetFullPath(args[0]);
var output = Path.GetFullPath(args[1]);
var names = args.Length == 4 ? args[3].Split(',') : [.. Checks.All.Where(static run => !run.OnRequest).Select(static run => run.Name)];
if (!File.Exists(client) || Directory.Exists(output) || names.Except(Checks.All.Select(static run => run.Name)).Any())
{
    Console.Error.WriteLine("The client must exist, the output directory must be new and every run must be known.");
    return 2;
}

Native.SetProcessDpiAwarenessContext(-4);
var report = new Report(output);
var log = Path.Combine(output, "client.log");
using var watch = new InputWatch();
var contains = BuildContains(client);
if (gameInterface && !contains(Checks.InterfaceOption))
{
    Console.Error.WriteLine("This build does not draw its interface in the game.");
    return 2;
}
var checks = new Checks(report, Path.Combine(output, "data"), contains, gameInterface,
    (arguments, environment) => new GameWindow(client, arguments, environment, watch, log));
var foreground = new Stopwatch();
var interrupted = false;
foreach (var run in Checks.All.Where(run => names.Contains(run.Name)))
{
    while (true)
    {
        if (!WaitUntilFree())
            return Finish("another game kept running", 3);
        // Once at the start and after an interruption. The runs then follow each other directly.
        if ((!foreground.IsRunning && foreground.ElapsedMilliseconds == 0 || interrupted) && !watch.WaitForQuiet(QuietSeconds, QuietLimitSeconds))
            return Finish("the computer stayed in use", 3);
        Console.WriteLine($"{DateTime.Now:HH:mm:ss} {run.Name}");
        foreground.Start();
        try
        {
            checks.Run(run);
            break;
        }
        catch (ForeignInputException input)
        {
            Console.WriteLine($"{DateTime.Now:HH:mm:ss} stopped: {input.Message}");
            if (interrupted)
                return Finish("the computer was used twice", 3);
            interrupted = true;
        }
        catch (Exception failure) when (failure is CheckFailedException or FeatureMissingException)
        {
            report.Add(new(run.Name, "Run completed", 0, Outcome.Failed, "every step of the run is reached", failure.Message));
            break;
        }
        finally { foreground.Stop(); }
    }
}
return Finish(null, report.Results.Any(static result => result.Outcome == Outcome.Failed) ? 1 : 0);

int Finish(string? stopped, int code)
{
    Console.WriteLine($"{(stopped is null ? "All runs done" : $"STOPPED: {stopped}")}. " +
        $"{report.Results.Count(static result => result.Outcome == Outcome.Passed)} passed, " +
        $"{report.Results.Count(static result => result.Outcome == Outcome.Failed)} failed, " +
        $"{report.Results.Count(static result => result.Outcome == Outcome.NotRun)} not run, " +
        $"{foreground.Elapsed.TotalSeconds:0} s in the foreground. {Path.Combine(output, "report.html")}");
    return code;
}

// Names of members are stored as UTF-8 in the assembly, texts as UTF-16.
static Func<string, bool> BuildContains(string client)
{
    var assembly = Path.ChangeExtension(client, ".dll");
    var bytes = File.ReadAllBytes(File.Exists(assembly) ? assembly : client);
    return name => bytes.AsSpan().IndexOf(Encoding.UTF8.GetBytes(name)) >= 0 || bytes.AsSpan().IndexOf(Encoding.Unicode.GetBytes(name)) >= 0;
}

// Other games would share the graphics card and the focus. They are never closed from here.
static bool WaitUntilFree()
{
    var clock = Stopwatch.StartNew();
    while (Process.GetProcesses().Any(static process => process.ProcessName.StartsWith("ForgeLine", StringComparison.OrdinalIgnoreCase) ||
        process.ProcessName.StartsWith("WorldsYetUnseen", StringComparison.OrdinalIgnoreCase)))
    {
        if (clock.Elapsed.TotalSeconds > BusyLimitSeconds)
            return false;
        Thread.Sleep(1000);
    }
    return true;
}
