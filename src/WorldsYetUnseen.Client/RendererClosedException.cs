using Groundwork.Core;

namespace WorldsYetUnseen.Client;

/// <summary>The renderer stopped without a fault. This is a normal exit while the window closes, and an error otherwise.</summary>
internal sealed class RendererClosedException(string message) : InvalidOperationException(message);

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
