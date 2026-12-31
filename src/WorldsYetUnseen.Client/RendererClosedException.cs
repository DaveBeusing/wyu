using Groundwork.Core;

namespace WorldsYetUnseen.Client;

/// <summary>The renderer or the world stopped. Without a fault this is a normal exit while the window closes, and an error otherwise.</summary>
internal sealed class RendererClosedException(string message) : InvalidOperationException(message)
{
    /// <summary>Closing the window stops the world at once, but the game loop hears of it up to 20 ms later. Until then a
    /// world step can fail for this reason alone.</summary>
    internal static InvalidOperationException ForWorld(SafetyCondition conditions, string message) =>
        conditions.HasFlag(SafetyCondition.TerminalStop) ? new RendererClosedException(message) : new InvalidOperationException(message);
}

internal static partial class GameHost
{
    /// <summary>Whether the window closes. The renderer can lose its target shortly before the window reports it.</summary>
    internal static async Task<bool> WindowClosesAsync(Func<HostWindowPhase> phase, int attempts = 50)
    {
        for (var attempt = 0; attempt < attempts; attempt++)
        {
            if (phase() is HostWindowPhase.Closing or HostWindowPhase.Closed)
                return true;
            await Task.Delay(20).ConfigureAwait(false);
        }
        return false;
    }
}
