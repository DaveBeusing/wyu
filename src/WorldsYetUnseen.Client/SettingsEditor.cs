using Groundwork.Core;
using static WorldsYetUnseen.Client.MenuInput;

namespace WorldsYetUnseen.Client;

/// <summary>
/// Applies edited settings to the window, then the settings file, then the running game.
/// A failed step keeps the previous settings everywhere.
/// </summary>
/// <param name="read">The settings in use now. Other editors, such as the console, may have changed them.</param>
/// <param name="accept">Takes over settings that were applied.</param>
/// <param name="publish">Writes the settings file, or null when the session has none.</param>
internal sealed class SettingsTarget(Func<AlphaSettings> read, Action<AlphaSettings> accept, Action<AlphaSettings>? publish,
    Func<(int Width, int Height), bool>? fits = null, Func<(int Width, int Height), bool>? resize = null)
{
    private readonly Func<(int Width, int Height), bool> _resize = resize ?? AlphaWindowSize.TryApply;

    internal AlphaSettings Current => read();
    internal string AppliedNotice => publish is null ? "Settings applied to this session only" : "Settings saved";
    internal bool Fits((int Width, int Height) size) => (fits ?? AlphaWindowSize.Fits)(size);

    internal bool TryApply(AlphaSettings draft, out string? error)
    {
        var previous = read();
        var resized = draft.SizeIndex != previous.SizeIndex;
        if (resized && !_resize(draft.Size))
        {
            error = "Resize rejected; previous settings kept";
            return false;
        }
        try
        {
            publish?.Invoke(draft);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            error = resized && !_resize(previous.Size)
                ? "Save failed; previous window size could not be restored" : "Settings could not be saved";
            return false;
        }
        accept(draft);
        error = null;
        return true;
    }
}

/// <summary>Edits a draft of the settings by keyboard. Shared by the start menu and the pause menu.</summary>
internal sealed class SettingsEditor(SettingsTarget target)
{
    private const int ApplyRow = 7;
    private const int CancelRow = 8;
    private const int ResetRow = 9;
    private AlphaSettings _draft = target.Current;
    private int _row;
    private string? _error;

    /// <summary>True once the draft was applied. The editor is closed then.</summary>
    internal bool Applied { get; private set; }

    internal string Caption
    {
        get
        {
            var (width, height) = _draft.Size;
            string[] labels =
            [
                $"Window {width}x{height}", $"Mouse {_draft.Sensitivity}%", $"Invert {(_draft.InvertVertical ? "On" : "Off")}",
                $"Master {_draft.MasterVolume:P0}", $"Effects {_draft.EffectsVolume:P0}",
                $"Environment {_draft.EnvironmentVolume:P0}", $"Mute {(_draft.Muted ? "On" : "Off")}",
                "Apply", "Cancel", "Reset"
            ];
            labels[_row] = "> " + labels[_row];
            return $"Settings | {string.Join(" | ", labels)} | {_error ?? "Up/Down select; Left/Right edit; Enter; Esc cancel"}";
        }
    }

    /// <summary>Returns false when the editor closes, after Apply or without changes.</summary>
    internal bool Handle(InputSnapshot input)
    {
        if (Pressed(input, InputControl.Escape))
            return false;
        if (TryNavigate(input, ref _row, ResetRow + 1))
            return true;
        var direction = Pressed(input, InputControl.Left) ? -1 : Pressed(input, InputControl.Right) ? 1 : 0;
        if (direction != 0)
        {
            _draft = _row switch
            {
                0 => SelectSize(_draft, direction),
                1 => _draft with { Sensitivity = Math.Clamp(_draft.Sensitivity + 25 * direction, 25, 300) },
                2 => _draft with { InvertVertical = !_draft.InvertVertical },
                3 => _draft with { MasterVolume = Step(_draft.MasterVolume, direction) },
                4 => _draft with { EffectsVolume = Step(_draft.EffectsVolume, direction) },
                5 => _draft with { EnvironmentVolume = Step(_draft.EnvironmentVolume, direction) },
                6 => _draft with { Muted = !_draft.Muted },
                _ => _draft
            };
            return true;
        }
        if (!ConfirmPressed(input))
            return true;
        switch (_row)
        {
            case ApplyRow:
                Applied = target.TryApply(_draft, out _error);
                return !Applied;
            case CancelRow:
                return false;
            case ResetRow:
                _draft = AlphaSettings.Defaults;
                _error = null;
                return true;
            default:
                return true;
        }
    }

    private static float Step(float volume, int direction) => Math.Clamp(volume + direction * 0.1f, 0, 1);

    private AlphaSettings SelectSize(AlphaSettings settings, int direction)
    {
        for (var index = settings.SizeIndex + direction; index >= 0 && index < AlphaSettings.SizeCount; index += direction)
        {
            var candidate = settings with { SizeIndex = index };
            if (target.Fits(candidate.Size))
                return candidate;
        }
        return settings;
    }
}
