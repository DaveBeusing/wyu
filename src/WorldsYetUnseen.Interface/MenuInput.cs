using System.Text;

namespace WorldsYetUnseen.Interface;

/// <summary>The keys with a fixed meaning in every menu. All others are shortcuts.</summary>
public enum MenuKey : byte { Other, Up, Down, Left, Right, Enter, Escape, Next, Previous, PageUp, PageDown, Home, End, Backspace, Delete }

public enum MenuEventKind : byte { Key, Character, PointerMoved, PointerPressed, PointerReleased, Wheel }

/// <summary>One input of the player. Places are in pixels of the window.</summary>
public readonly record struct MenuEvent(MenuEventKind Kind)
{
    public MenuKey Key { get; private init; }
    public int Code { get; private init; }
    public Rune Character { get; private init; }
    public float X { get; private init; }
    public float Y { get; private init; }
    /// <summary>Parts of 120 for one step of the wheel, positive away from the player.</summary>
    public int Turn { get; private init; }

    /// <param name="key">Tab is <see cref="MenuKey.Next"/>, with Shift <see cref="MenuKey.Previous"/>.</param>
    /// <param name="code">The number of the key in the input of the host.</param>
    public static MenuEvent Press(MenuKey key, int code = 0) => new(MenuEventKind.Key) { Key = key, Code = code };
    public static MenuEvent Type(Rune character) => new(MenuEventKind.Character) { Character = character };
    public static MenuEvent Move(float x, float y) => new(MenuEventKind.PointerMoved) { X = x, Y = y };
    /// <summary>True for the second press of a double click.</summary>
    public bool Twice { get; private init; }
    /// <summary>The second press of a double click, instead of <see cref="Down"/>.</summary>
    public static MenuEvent DownTwice(float x, float y) => Down(x, y) with { Twice = true };
    /// <summary>The first mouse button.</summary>
    public static MenuEvent Down(float x, float y) => new(MenuEventKind.PointerPressed) { X = x, Y = y };
    public static MenuEvent Up(float x, float y) => new(MenuEventKind.PointerReleased) { X = x, Y = y };
    public static MenuEvent Wheel(int turn) => new(MenuEventKind.Wheel) { Turn = turn };
}

public enum MenuRequestKind : byte
{
    /// <summary>A button or a tab was used, and its question was answered.</summary>
    Activate,
    /// <summary>A switch (0 or 1), a slider or a choice has the new <see cref="MenuRequest.Value"/>.</summary>
    Change,
    /// <summary>A text field has the new <see cref="MenuRequest.Text"/>.</summary>
    Type,
    /// <summary>A key field got the key with the code <see cref="MenuRequest.Value"/>.</summary>
    Key,
    /// <summary>One step back from the page.</summary>
    Close
}

/// <summary>What the player wants. The host decides and shows the page again with the result.</summary>
public sealed record MenuRequest(MenuRequestKind Kind, string Id)
{
    public int Value { get; init; }
    public string Text { get; init; } = "";
}
