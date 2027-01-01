namespace WorldsYetUnseen.Interface;

/// <summary>One action and its key.</summary>
/// <param name="Id">Name of the action in the settings file.</param>
/// <param name="Label">What the action does.</param>
/// <param name="Key">Name of the key in use.</param>
/// <param name="StandardKey">Name of the key that it has from the start.</param>
public sealed record KeyEntry(string Id, string Label, string Key, string StandardKey)
{
    /// <summary>The other action that would react to the same press, or nothing.</summary>
    public string Conflict { get; init; } = "";
}

/// <param name="Groups">Names of all groups.</param>
/// <param name="Group">The open group.</param>
/// <param name="Entries">The actions of the open group.</param>
public sealed record KeysState(ValueList<string> Groups, int Group, ValueList<KeyEntry> Entries)
{
    /// <summary>The selected action, from <see cref="MenuState.Selected"/>.</summary>
    public string Selected { get; init; } = "";
    /// <summary>The action whose last key was refused, and why.</summary>
    public string Refused { get; init; } = "";
    public string Reason { get; init; } = "";
    /// <summary>True when an action of any group has another key than at the start.</summary>
    public bool Changed { get; init; }
}

/// <summary>The keys of all actions, one group at a time.</summary>
public static class KeysPages
{
    public const string Group = "group", StandardKey = "standard-key", StandardGroup = "standard-group", StandardKeys = "standard-keys";

    public static MenuPage KeysPage(KeysState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var selected = state.Entries.FirstOrDefault(entry => entry.Id == state.Selected);
        return new("keys", "Keys")
        {
            Items =
            [
                new MenuChoice(Group, "Group", state.Groups, state.Group) { Detail = "Left and right show the other groups." },
                .. state.Entries.Select(entry => new MenuKeyField(entry.Id, entry.Label, entry.Key)
                {
                    Error = entry.Id == state.Refused ? state.Reason : entry.Conflict.Length > 0 ? $"{entry.Key} is also set for \"{entry.Conflict}\". Change one of them." : null,
                    Detail = entry.Key == entry.StandardKey ? "This is the standard key." : $"Standard key: {entry.StandardKey}",
                }),
            ],
            Actions =
            [
                new(StandardKey, "Standard key")
                {
                    Unavailable = selected is null ? "Select an action first." : selected.Key == selected.StandardKey ? "It has its standard key." : null,
                },
                new(StandardGroup, "Standard group") { Unavailable = state.Entries.Any(entry => entry.Key != entry.StandardKey) ? null : "This group has its standard keys." },
                new(StandardKeys, "All standard")
                {
                    Unavailable = state.Changed ? null : "All keys are standard.",
                    Question = new("Give every action of all groups its standard key?", "Standard keys", "Keep mine"),
                },
            ],
        };
    }
}
