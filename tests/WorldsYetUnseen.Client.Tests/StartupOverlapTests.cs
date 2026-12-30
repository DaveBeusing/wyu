namespace WorldsYetUnseen.Client.Tests;

internal static class StartupOverlapTests
{
    internal static void LoadStartsBeforeTheGraphicsAreReady()
    {
        var graphics = new TaskCompletionSource();
        var started = false;
        var world = StartupOverlap.RunAsync(graphics.Task, async () =>
        {
            started = true;
            await graphics.Task.ConfigureAwait(false);
            return 7;
        });
        Require(started && !world.IsCompleted, "The load must start at once and wait for the graphics.");
        graphics.SetResult();
        Require(world.GetAwaiter().GetResult() == 7, "The load result was lost.");
        Require(StartupOverlap.RunAsync(null, () => Task.FromResult(3)).GetAwaiter().GetResult() == 3,
            "A load without an overlapping startup must work.");
    }

    internal static void FailedLoadWaitsForTheGraphics()
    {
        var graphics = new TaskCompletionSource();
        var world = StartupOverlap.RunAsync<int>(graphics.Task, () => throw new InvalidDataException("terrain"));
        Require(!world.IsCompleted, "A failed load must not end while the graphics still start.");
        graphics.SetException(new InvalidOperationException("graphics"));
        try
        {
            _ = world.GetAwaiter().GetResult();
        }
        catch (InvalidDataException error) when (error.Message == "terrain")
        {
            return;
        }
        throw new InvalidOperationException("The failure of the load must be reported.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
