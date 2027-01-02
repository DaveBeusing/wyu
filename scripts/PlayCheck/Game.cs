namespace WorldsYetUnseen.PlayCheck;

/// <summary>Virtual key codes that the checks use.</summary>
internal enum Key
{
    Backspace = 0x08, Tab = 0x09, Enter = 0x0D, Escape = 0x1B, Space = 0x20, Left = 0x25, Up = 0x26, Right = 0x27, Down = 0x28,
    Digit3 = 0x33, Digit5 = 0x35,
    B = 0x42, C = 0x43, E = 0x45, F = 0x46, I = 0x49, K = 0x4B, M = 0x4D, N = 0x4E, Q = 0x51, S = 0x53, U = 0x55, W = 0x57, X = 0x58,
    F1 = 0x70, F2 = 0x71, F3 = 0x72, F5 = 0x74, F6 = 0x75, F10 = 0x79,
}

/// <summary>One running game: what it shows, and the keys that reach it.</summary>
internal interface IGame : IDisposable
{
    string Sidebar { get; }
    string Performance { get; }
    string Console { get; }
    (int Width, int Height) ClientSize { get; }
    /// <summary>The whole monitor that shows the game.</summary>
    (int Width, int Height) MonitorSize { get; }
    /// <summary>The scale of the display, and whether the game draws physical pixels instead of being enlarged by Windows.</summary>
    (double Scale, bool Physical) Display { get; }
    void Send(Key key, bool down);
    /// <summary>Turns the view with the mouse, by angles in radians: to the right and up.</summary>
    void Turn(double yaw, double pitch);
    Picture Capture();
    /// <summary>Waits and stops the run when a person uses the computer or the game fails.</summary>
    void Wait(int milliseconds);
    /// <summary>Waits until the game ends by itself and returns its exit code, or null after the time limit.</summary>
    int? WaitForExit(int milliseconds);
    void RequestClose();
}

internal sealed class CheckFailedException(string message) : Exception(message);
/// <summary>The build does not contain the feature yet.</summary>
internal sealed class FeatureMissingException(string message) : Exception(message);
internal sealed class ForeignInputException(string message) : Exception(message);

/// <summary>Drives the menus by their texts instead of fixed key counts, so a new menu row does not break a check.</summary>
internal static class GameDriver
{
    private const int PollMilliseconds = 40, MenuSeconds = 4;

    internal static void Press(this IGame game, Key key)
    {
        game.Send(key, true);
        game.Wait(60);
        game.Send(key, false);
        game.Wait(60);
    }

    internal static void Type(this IGame game, string text)
    {
        // The virtual key codes of letters and digits are their upper-case ASCII codes.
        foreach (var character in text)
            game.Press(character == ' ' ? Key.Space : (Key)char.ToUpperInvariant(character));
    }

    internal static void Until(this IGame game, Func<bool> condition, string expected, double seconds = MenuSeconds)
    {
        if (!game.TryUntil(condition, seconds))
            throw new CheckFailedException($"Expected {expected} within {seconds:0.#} s. Panel: \"{OneLine(game.Sidebar)}\"");
    }

    internal static bool TryUntil(this IGame game, Func<bool> condition, double seconds = MenuSeconds)
    {
        for (var waited = 0; waited <= seconds * 1000; waited += PollMilliseconds)
        {
            if (condition())
                return true;
            game.Wait(PollMilliseconds);
        }
        return false;
    }

    internal static void UntilText(this IGame game, string text, double seconds = MenuSeconds) =>
        game.Until(() => game.Sidebar.Contains(text, StringComparison.Ordinal), $"\"{text}\"", seconds);

    /// <summary>Moves the mark to the entry that starts with a text. At the end of a list that does not go around, it turns back.</summary>
    internal static void Select(this IGame game, string entry, Key direction = Key.Down)
    {
        for (var (step, turned) = (0, false); step < 32; step++)
        {
            game.Until(() => MenuText.Selected(game.Sidebar) is not null, "a menu");
            var before = MenuText.Selected(game.Sidebar)!;
            if (before.StartsWith(entry, StringComparison.Ordinal))
                return;
            game.Press(direction);
            if (game.TryUntil(() => MenuText.Selected(game.Sidebar) != before, 1))
                continue;
            if (turned)
                break;
            (direction, turned) = (direction == Key.Down ? Key.Up : Key.Down, true);
        }
        throw new FeatureMissingException($"No menu entry \"{entry}\". Panel: \"{OneLine(game.Sidebar)}\"");
    }

    /// <summary>Changes the marked entry until it shows a value.</summary>
    internal static void Adjust(this IGame game, string entry, string value, Key direction = Key.Right)
    {
        game.Select(entry);
        for (var step = 0; step < 24; step++)
        {
            var before = MenuText.Selected(game.Sidebar) ?? "";
            if (before.EndsWith(value, StringComparison.Ordinal))
                return;
            game.Press(direction);
            if (!game.TryUntil(() => MenuText.Selected(game.Sidebar) != before, 1))
                break;
        }
        throw new CheckFailedException($"\"{entry}\" did not reach \"{value}\". Panel: \"{OneLine(game.Sidebar)}\"");
    }

    /// <summary>Waits for the start notice of a world and switches the F1 diagnostics on.</summary>
    internal static void EnterWorld(this IGame game)
    {
        game.UntilText("F3 console", 60);
        game.Press(Key.F1);
        game.Until(() => MenuText.Position(game.Performance) is not null, "the F1 position", 5);
    }

    internal static (double X, double Y, double Z) Position(this IGame game) =>
        MenuText.Position(game.Performance) ?? throw new CheckFailedException("The F1 diagnostics show no position.");

    /// <summary>Holds a key and repeats it like a keyboard does.</summary>
    internal static void Hold(this IGame game, Key key, double seconds) => game.HoldUntil(key, static () => false, seconds);

    /// <summary>Holds a key until a condition is met or the time is over.</summary>
    internal static bool HoldUntil(this IGame game, Key key, Func<bool> condition, double seconds)
    {
        var met = false;
        try
        {
            for (var waited = 0; waited < seconds * 1000 && !(met = condition()); waited += PollMilliseconds)
            {
                game.Send(key, true);
                game.Wait(PollMilliseconds);
            }
        }
        finally { game.Send(key, false); }
        game.Wait(200);
        return met;
    }

    /// <summary>Runs one command of the F3 console and waits for its result.</summary>
    internal static void Command(this IGame game, string command, string expected, double seconds = MenuSeconds)
    {
        game.Press(Key.F3);
        game.Until(() => game.Console.Length != 0, "the console");
        game.Type(command);
        game.Press(Key.Enter);
        var done = game.TryUntil(() => game.Console.Contains(expected, StringComparison.Ordinal), seconds);
        var seen = OneLine(game.Console);
        game.Press(Key.F3);
        game.Until(() => game.Console.Length == 0, "the closed console");
        if (!done)
            throw new CheckFailedException($"\"{command}\" did not answer \"{expected}\". Console: \"{seen}\"");
    }

    /// <summary>Switches the F1 diagnostics off, waits until the start notice is gone and takes a picture.
    /// Scene views keep a short status text on the left.</summary>
    internal static Picture CaptureView(this IGame game)
    {
        if (MenuText.Position(game.Performance) is not null)
            game.Press(Key.F1);
        game.TryUntil(() => game.Sidebar.Length == 0 && MenuText.Position(game.Performance) is null, 6);
        game.Wait(100);
        return game.Capture();
    }

    internal static void ExpectExit(this IGame game, double seconds = 20)
    {
        var code = game.WaitForExit((int)(seconds * 1000));
        if (code != 0)
            throw new CheckFailedException(code is null
                ? $"The game did not close within {seconds:0} s. Panel: \"{OneLine(game.Sidebar)}\"" : $"The game closed with code {code}.");
    }

    internal static void Close(this IGame game)
    {
        game.RequestClose();
        game.ExpectExit();
    }

    internal static string OneLine(string text) => string.Join(" / ", MenuText.Lines(text).Where(static line => line.Length != 0));
}
