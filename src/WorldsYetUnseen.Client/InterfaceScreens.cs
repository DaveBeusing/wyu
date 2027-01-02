namespace WorldsYetUnseen.Client;

/// <summary>Decides which screen is visible while the game changes between walking and a vehicle.</summary>
internal static class InterfaceScreens
{
    /// <summary>Instruments stay until the next screen is there, and never beside it. Whoever sets them takes the other screens
    /// away, so a display or a text beside them is newer.</summary>
    internal static InterfaceContent Latest(in InterfaceContent content) =>
        content.Instruments == default ? content
        : content.Hud is not null || content.Sidebar is { Length: > 0 } ? content with { Instruments = default }
        // The compass of the first step on foot arrives before its display.
        : content with { Compass = default };
}
