namespace WorldsYetUnseen.Interface;

public enum Icon : byte
{
    None, Health, Warmth, Air, Hunger, Radiation, Injury, Load, Home, Waypoint, Bundle, Warning, Error, Hint, Done, Locked, Tool,
    Backpack, Coat, Weapon, Module, Ore, Coal, Stone, Metal, Chest,
    Block, LongBlock, Generator, Battery, Smelter, Junction, Workbench, Heater, Bed, WallLamp, FloorLamp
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
        Icon.Backpack => "M6 20 V9 A6 5 0 0 1 18 9 V20 Z M9 15 H15 M10 4 V3 H14 V4",
        Icon.Coat => "M9 4 L4 7 L2 12 L6 13 V20 H18 V13 L22 12 L20 7 L15 4 A3 3 0 0 1 9 4 Z",
        Icon.Weapon => "M3 8 H21 V12 H12 L10 15 H8 L6 20 H3 L5 12 H3 Z",
        Icon.Module => "M7 7 H17 V17 H7 Z M10 10 H14 V14 H10 Z M9 7 V4 M15 7 V4 M9 20 V17 M15 20 V17 M7 9 H4 M7 15 H4 M20 9 H17 M20 15 H17",
        Icon.Ore => "M8 4 L17 5 L21 12 L16 20 L7 19 L3 11 Z M8 4 L11 12 L21 12 M11 12 L7 19",
        Icon.Coal => "M4 12 L8 6 H16 L20 11 L17 18 H7 Z M4 12 L11 11 L16 6 M11 11 L13 18",
        Icon.Stone => "M3 17 L6 10 L12 6 L18 9 L21 17 Z",
        Icon.Metal => "M7 8 H17 L21 17 H3 Z M7 8 L8 13 H16 L17 8",
        Icon.Chest => "M4 11 V8 A3 3 0 0 1 7 5 H17 A3 3 0 0 1 20 8 V11 M3 11 H21 V19 H3 Z M10 11 V14 H14 V11",
        Icon.Block => "M12 4 L19 8 V16 L12 20 L5 16 V8 Z M5 8 L12 12 L19 8 M12 12 V20",
        Icon.LongBlock => "M7 7 L22 7 V13 L17 18 H2 V12 Z M2 12 H17 L22 7 M17 12 V18",
        Icon.Generator => "M3 9 H21 V19 H3 Z M6 9 V4 H10 V9 M13 11 L10 14.5 H14 L11 17.5",
        Icon.Battery => "M6 6 H18 V21 H6 Z M10 6 V3 H14 V6 M12 10 V16 M9 13 H15",
        Icon.Smelter => "M5 21 V9 L9 3 H15 L19 9 V21 Z M9 21 V16 A3 3 0 0 1 15 16 V21 M9 9 H15",
        Icon.Junction => "M8 8 H16 V16 H8 Z M12 8 V3 M12 21 V16 M3 12 H8 M16 12 H21",
        Icon.Workbench => "M3 10 H21 V13 H3 Z M5 13 V21 M19 13 V21 M8 10 V5 H14 M14 3 V7 M5 17 H19",
        Icon.Heater => "M4 10 H20 V19 H4 Z M8 13 V16 M12 13 V16 M16 13 V16 M8 7 C7 5 9 5 8 3 M12 7 C11 5 13 5 12 3 M16 7 C15 5 17 5 16 3",
        Icon.Bed => "M3 6 V19 M3 16 H21 V19 M21 16 V13 A3 3 0 0 0 18 10 H10 V16 M6 10 V13",
        Icon.WallLamp => "M4 4 V20 M4 12 H8 M8 7 L14 9 V15 L8 17 Z M17 12 H21 M17 8 L20 6 M17 16 L20 18",
        Icon.FloorLamp => "M8 3 H16 L18 10 H6 Z M12 10 V21 M8 21 H16",
        _ => throw new ArgumentOutOfRangeException(nameof(icon)),
    };
}
