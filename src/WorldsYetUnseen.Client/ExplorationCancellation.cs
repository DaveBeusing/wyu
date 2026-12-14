using System.Threading;

namespace WorldsYetUnseen.Client;

// Failure-only token states, not first-cause attribution when sources race.
internal static class ExplorationCancellation
{
    internal static string Describe(double allowanceMilliseconds, double elapsedMilliseconds,
        CancellationToken guard, CancellationToken console, CancellationToken observed) =>
        FormattableString.Invariant(
            $"EXPLORATION CANCELLATION guardRequested={guard.IsCancellationRequested} consoleRequested={console.IsCancellationRequested} observedRequested={observed.IsCancellationRequested} allowanceMs={allowanceMilliseconds:F3} elapsedMs={elapsedMilliseconds:F3}; token states at catch, not first-cause attribution");
}
