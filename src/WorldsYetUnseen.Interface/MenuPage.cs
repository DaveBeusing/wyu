using System.Text;

namespace WorldsYetUnseen.Interface;

/// <summary>A key of the player. The host names it, so a changed key shows up everywhere.</summary>
/// <param name="Code">The number of the key in the input of the host.</param>
/// <param name="Name">What the keyboard shows.</param>
public readonly record struct MenuShortcut(int Code, string Name);

/// <summary>A question before something that cannot be undone. It starts on the safe answer.</summary>
public sealed record MenuQuestion(string Text, string Confirm, string Cancel = "Cancel");

/// <summary>One thing that can have the focus.</summary>
/// <param name="Id">Unique on its page and the same for as long as the thing exists.</param>
/// <param name="Label">Short text.</param>
public abstract record MenuControl(string Id, string Label)
{
    public Icon Icon { get; init; }
    /// <summary>Explanation that shows while the control has the focus.</summary>
    public string Detail { get; init; } = "";
    /// <summary>Why it cannot be used now, or null. It stays visible and can have the focus, so the reason can be read.</summary>
    public string? Unavailable { get; init; }
    /// <summary>What was wrong with the last value, or null.</summary>
    public string? Error { get; init; }
    /// <summary>Works from every place on the page, except while a text, a key or an answer is asked for.</summary>
    public MenuShortcut? Shortcut { get; init; }
}

/// <summary>A row that opens something, or an action.</summary>
public sealed record MenuButton(string Id, string Label) : MenuControl(Id, Label)
{
    /// <summary>Text on the right, such as an amount.</summary>
    public string Value { get; init; } = "";
    public MenuQuestion? Question { get; init; }
    /// <summary>The first click only selects the row, so the mouse can choose what the actions of the page work on. Another click opens it.</summary>
    public bool SelectsFirst { get; init; }
}

public sealed record MenuTab(string Id, string Label) : MenuControl(Id, Label);

public sealed record MenuSwitch(string Id, string Label, bool On) : MenuControl(Id, Label);

public sealed record MenuSlider(string Id, string Label, int Value, int Minimum, int Maximum, int Step) : MenuControl(Id, Label)
{
    /// <summary>The value with its unit.</summary>
    public string Text { get; init; } = "";
}

public sealed record MenuChoice(string Id, string Label, ValueList<string> Options, int Index) : MenuControl(Id, Label);

public sealed record MenuTextField(string Id, string Label, string Text, int MaximumLength) : MenuControl(Id, Label)
{
    /// <summary>Shown while the text is empty, such as what happens then.</summary>
    public string Placeholder { get; init; } = "";
    /// <summary>Refuses characters while typing. Pass a static method, so that equal fields stay equal.</summary>
    public Func<Rune, bool>? Accepts { get; init; }
}

/// <summary>Asks for a key. The host decides if the key is allowed and answers with <see cref="MenuControl.Error"/>.</summary>
public sealed record MenuKeyField(string Id, string Label, string Key) : MenuControl(Id, Label);

/// <summary>Everything on one page of a menu. The host builds it from its own state.</summary>
/// <param name="Id">The focus returns to its old place when a page with the same id shows again.</param>
/// <param name="Title">Heading.</param>
public sealed record MenuPage(string Id, string Title)
{
    /// <summary>More do not fit next to the details in the smallest window.</summary>
    public const int MaximumActions = 8;

    public ValueList<MenuTab> Tabs { get; init; } = [];
    public string ActiveTab { get; init; } = "";
    public ValueList<MenuControl> Items { get; init; } = [];
    /// <summary>At most <see cref="MaximumActions"/>.</summary>
    public ValueList<MenuButton> Actions { get; init; } = [];
    /// <summary>Shown when there are no items.</summary>
    public string Empty { get; init; } = "";
    /// <summary>What just happened, such as the result of an action, or nothing. It shows in place of the details.</summary>
    public string Notice { get; init; } = "";
    /// <summary>What Escape does. Empty on the first page, which has no way back.</summary>
    public string Back { get; init; } = "Back";
}
