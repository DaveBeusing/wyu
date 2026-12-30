namespace WorldsYetUnseen.Client;

/// <summary>Runs the first world load while the graphics device starts.</summary>
internal static class StartupOverlap
{
    /// <summary>Returns or fails with <paramref name="load"/>, but never before the graphics startup has ended.</summary>
    /// <remarks>The host stops the renderer after a failed load, which must not happen while it still starts.
    /// The load itself waits for the graphics and reports their failure.</remarks>
    internal static async Task<T> RunAsync<T>(Task? graphicsReady, Func<Task<T>> load)
    {
        try
        {
            return await load().ConfigureAwait(false);
        }
        finally
        {
            if (graphicsReady is not null)
                await graphicsReady.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }
}
