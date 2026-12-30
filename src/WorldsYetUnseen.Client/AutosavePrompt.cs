using Groundwork.Core;
using static WorldsYetUnseen.Client.MenuInput;

namespace WorldsYetUnseen.Client;

internal enum AutosaveChoice { None, Back, Autosave, LastSave, Retry }

/// <summary>Asks which state to continue when a world has an autosave ahead of its last manual save.</summary>
/// <param name="damaged">The manual save cannot be written any more. The autosave then continues in a new world.</param>
internal sealed class AutosavePrompt(AutosaveOffer offer, bool hasLastSave, DateTimeOffset? lastSavedAt, bool damaged = false)
{
    private readonly AutosaveChoice[] _choices =
        [offer.Checkpoint is null ? AutosaveChoice.Retry : AutosaveChoice.Autosave, .. hasLastSave ? [AutosaveChoice.LastSave] : Array.Empty<AutosaveChoice>()];
    private int _selected;

    internal string Menu
    {
        get
        {
            var lines = _choices.Select((choice, index) => (index == _selected ? "> " : "") + choice switch
            {
                AutosaveChoice.Retry => "Read the autosave again",
                AutosaveChoice.Autosave => $"Continue autosave{(damaged ? " in a new world" : "")}{Time(offer.SavedAt)}",
                _ => $"{(damaged ? "Open last save read-only" : "Continue last save")}{Time(lastSavedAt)}",
            });
            var (title, note) = offer.Checkpoint is null
                ? ("Autosave unavailable", "An autosave of this world could not be read.\nIts files stay until it can be read.")
                : damaged ? ("Last save damaged", "The autosave is intact. The damaged files are kept.")
                : ("Autosave found", hasLastSave
                    ? "It holds progress that your last save does not.\nYour last save stays as it is until you save.\n" +
                        "If you continue it, the next autosave replaces this one."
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
