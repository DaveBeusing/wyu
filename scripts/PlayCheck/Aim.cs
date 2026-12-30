namespace WorldsYetUnseen.PlayCheck;

/// <summary>Points the view of a walking player. A world opens with the same view, so angles also work after Continue.</summary>
internal sealed class Aim(IGame game)
{
    // One step is a third of the width of a device at the distance where the checks build.
    private const double Step = .12;
    // The game renews the text for the thing in view five times a second.
    private const int LookMilliseconds = 280;
    private static readonly (int Yaw, int Pitch)[] Nearby = [.. from yaw in Enumerable.Range(-4, 9) from pitch in Enumerable.Range(-3, 7)
        orderby yaw * yaw + pitch * pitch select (yaw, pitch)];

    internal (double Yaw, double Pitch) View { get; private set; } = (0, -.2);

    internal void To((double Yaw, double Pitch) view)
    {
        game.Turn(view.Yaw - View.Yaw, view.Pitch - View.Pitch);
        View = view;
    }

    /// <summary>Looks around a direction until the panel starts with a text, and returns the view that shows it.</summary>
    internal (double Yaw, double Pitch) Find(string text, (double Yaw, double Pitch) around)
    {
        foreach (var (yaw, pitch) in Nearby)
        {
            To((around.Yaw + yaw * Step, around.Pitch + pitch * Step));
            game.Wait(LookMilliseconds);
            if (game.Sidebar.StartsWith(text, StringComparison.Ordinal))
                return View;
        }
        throw new CheckFailedException($"\"{text}\" was not in view. Panel: \"{GameDriver.OneLine(game.Sidebar)}\"");
    }
}
