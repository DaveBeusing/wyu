namespace WorldsYetUnseen.Interface;

public enum PauseSaving : byte
{
    No,
    /// <summary>The world stays open afterwards.</summary>
    Stay,
    /// <summary>The world closes when the save is complete.</summary>
    Leave,
}

public sealed record PauseState
{
    /// <summary>The state of the last save, such as "2027-01-01 20:15" or "Never saved".</summary>
    public string LastSave { get; init; } = "";
    /// <summary>What would be lost without saving, or nothing when everything is saved.</summary>
    public string Unsaved { get; init; } = "";
    public PauseSaving Saving { get; init; }
    /// <summary>Why the world cannot be saved now, or null.</summary>
    public string? CannotSave { get; init; }
    public string Notice { get; init; } = "";
}

/// <summary>The pages that stop the game for a moment.</summary>
public static class PausePages
{
    public const string Resume = "resume", Save = "save", Settings = "settings", Controls = "controls", Leave = "leave";
    public const string SaveAndLeave = "save-and-leave", LeaveUnsaved = "leave-unsaved";
    private const string Busy = "The world is being saved.";

    public static MenuPage PausePage(PauseState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var busy = state.Saving != PauseSaving.No ? Busy : null;
        return new("pause", "Paused")
        {
            Items =
            [
                new MenuButton(Resume, "Resume") { Unavailable = busy },
                new MenuButton(Save, "Save")
                {
                    Value = state.Saving != PauseSaving.No ? "Saving…" : state.LastSave, Unavailable = busy ?? state.CannotSave,
                    Detail = state.Unsaved.Length > 0 ? $"Not saved yet: {state.Unsaved}" : "Everything is saved.",
                },
                new MenuButton(Settings, "Settings") { Unavailable = busy },
                new MenuButton(Controls, "Controls") { Unavailable = busy, Detail = "See and change the keys." },
                new MenuButton(Leave, "Leave") { Unavailable = busy, Detail = "Back to the start menu." },
            ],
            Notice = state.Saving switch
            {
                PauseSaving.Leave => "Saving. The world closes when the save is complete.",
                PauseSaving.Stay => "Saving. The world stays open.",
                _ => state.Notice,
            },
            // A running save cannot be stopped. Only the way out after it can.
            Back = state.Saving switch { PauseSaving.No => "Resume", PauseSaving.Leave => "Stay here", _ => "" },
        };
    }

    /// <summary>Shown before leaving with unsaved progress. It starts on the answer that loses nothing.</summary>
    public static MenuPage LeavePage(PauseState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new("leave", "Leave the world?")
        {
            Items =
            [
                .. state.CannotSave is null ? [new MenuButton(SaveAndLeave, "Save and leave") { Detail = "Nothing is lost." }]
                    : new MenuControl[] { new MenuButton(Resume, "Stay") { Detail = state.CannotSave } },
                new MenuButton(LeaveUnsaved, "Leave without saving") { Icon = Icon.Warning, Detail = $"This is lost for good: {state.Unsaved}" },
            ],
            Back = "Stay",
        };
    }
}
