namespace WorldsYetUnseen.Interface;

public enum Icon : byte
{
    None, Health, Warmth, Air, Hunger, Radiation, Injury, Load, Home, Waypoint, Bundle, Warning, Error, Hint, Done, Locked, Tool
}

/// <summary>Icons as SVG path data. Single lines of two units in a field of 24 x 24, with round ends.</summary>
public static class Icons
{
    public const float Field = 24, Stroke = 2;

    public static IReadOnlyList<Icon> All { get; } = [.. Enum.GetValues<Icon>().Where(icon => icon != Icon.None)];

    public static string Path(Icon icon) => icon switch
    {
        Icon.Health => "M12 20 C5 15 3 12 3 8.5 A4.5 4.5 0 0 1 12 7 A4.5 4.5 0 0 1 21 8.5 C21 12 19 15 12 20 Z",
        Icon.Warmth => "M9 14 V5 A3 3 0 0 1 15 5 V14 A4.5 4.5 0 1 1 9 14 Z M12 9 V17",
        Icon.Air => "M3 9 H14 A3 3 0 1 0 11 6 M3 13 H18 A3 3 0 1 1 15 16 M3 17 H10",
        Icon.Hunger => "M7 3 V21 M4 3 V8 A3 3 0 0 0 10 8 V3 M17 21 V3 C14 5 14 10 14 13 H17",
        Icon.Radiation => "M15.5 11.9 L21 11.7 A9 9 0 0 0 16.8 4.4 L13.9 9 Z M10.1 9 L7.2 4.4 A9 9 0 0 0 3 11.7 L8.5 11.9 Z M10.4 15.1 L7.8 19.9 A9 9 0 0 0 16.2 19.9 L13.6 15.1 Z M12 12 V12.1",
        Icon.Injury => "M9 3 H15 V9 H21 V15 H15 V21 H9 V15 H3 V9 H9 Z",
        Icon.Load => "M6 9 H18 L20 20 H4 Z M9 9 V7 A3 3 0 0 1 15 7 V9",
        Icon.Home => "M3 12 L12 4 L21 12 M6 10 V20 H18 V10",
        Icon.Waypoint => "M12 21 C7 15 5 12 5 9 A7 7 0 0 1 19 9 C19 12 17 15 12 21 Z M12 7 A2 2 0 1 1 12 11 A2 2 0 1 1 12 7",
        Icon.Bundle => "M4 8 L12 4 L20 8 V16 L12 20 L4 16 Z M4 8 L12 12 L20 8 M12 12 V20",
        Icon.Warning => "M12 4 L21 20 H3 Z M12 10 V14 M12 17 V17.1",
        Icon.Error => "M8 3 H16 L21 8 V16 L16 21 H8 L3 16 V8 Z M9 9 L15 15 M15 9 L9 15",
        Icon.Hint => "M12 3 A9 9 0 1 1 12 21 A9 9 0 1 1 12 3 M12 11 V16 M12 8 V8.1",
        Icon.Done => "M4 13 L9 18 L20 6",
        Icon.Locked => "M5 11 H19 V21 H5 Z M8 11 V8 A4 4 0 0 1 16 8 V11",
        Icon.Tool => "M4 20 L13 11 M5 7 C10 3 16 5 20 12 M13 11 L16 8",
        _ => throw new ArgumentOutOfRangeException(nameof(icon)),
    };
}
