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

    /// <summary>Whether the player sees a screen of the game. Diagnostics, the reticle and the compass alone are none.</summary>
    internal static bool HasScreen(in InterfaceContent content) =>
        content.Hud is not null || content.Instruments != default || content.Sidebar is { Length: > 0 } ||
        content.Menu is not null || content.Loading is not null || content.Console is not null;
}
