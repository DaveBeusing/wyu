using Groundwork.Core;
using static WorldsYetUnseen.Client.MenuInput;

namespace WorldsYetUnseen.Client;

internal enum AutosaveChoice { None, Back, Autosave, LastSave }

/// <summary>Asks which state to continue when a world has an autosave that is newer than its last manual save.</summary>
internal sealed class AutosavePrompt(AutosaveOffer offer, bool hasLastSave, DateTimeOffset? lastSavedAt)
{
    private readonly AutosaveChoice[] _choices = (offer.Checkpoint is not null, hasLastSave) switch
    {
        (true, true) => [AutosaveChoice.Autosave, AutosaveChoice.LastSave],
        (true, false) => [AutosaveChoice.Autosave],
        _ => [AutosaveChoice.LastSave],
    };
    private int _selected;

    internal string Menu
    {
        get
        {
            var lines = _choices.Select((choice, index) => (index == _selected ? "> " : "") + (choice == AutosaveChoice.Autosave
                ? $"Continue autosave{Time(offer.SavedAt)}" : $"Continue last save{Time(lastSavedAt)}"));
            var (title, note) = offer.Checkpoint is null
                ? ("Autosave unavailable", "An autosave of this world could not be read.\nThe next autosave replaces it.")
                : ("Newer autosave found", hasLastSave
                    ? "Your last save stays as it is until you save.\nIf you continue it, the next autosave replaces this one."
                    : "This world was never saved by hand.");
            return $"{title}\n\n{string.Join('\n', lines)}\n\n{note}\n\nUp / Down to choose · Enter to continue\nEsc to go back";
        }
    }

    internal AutosaveChoice Handle(InputSnapshot input)
    {
        if (!WorldCatalogueSelection.AcceptsInput(input))
            return AutosaveChoice.None;
        if (Pressed(input, InputControl.Escape))
            return AutosaveChoice.Back;
        return TryNavigate(input, ref _selected, _choices.Length) || !ConfirmPressed(input) ? AutosaveChoice.None : _choices[_selected];
    }

    private static string Time(DateTimeOffset? time) => time is { } known ? $" · {SaveTime.Format(known)}" : "";
}
