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
/// <param name="skyStatus">The sky effects of the running world. Null outside of worlds that can show them.</param>
internal sealed class SettingsTarget(Func<AlphaSettings> read, Action<AlphaSettings> accept, Action<AlphaSettings>? publish,
    Func<(int Width, int Height), bool>? fits = null, Func<WindowLayout, bool>? resize = null,
    Func<string>? skyStatus = null) : ISettingsTarget
{
    private readonly Func<WindowLayout, bool> _resize = resize ?? AlphaWindow.TryApply;

    public AlphaSettings Current => read();
    private bool _skyChanged;
    private bool _brightnessChanged;

    // The renderer reads these settings at startup, so a running world keeps its own.
    public string AppliedNotice => publish is null ? "Settings applied to this session only" :
        _brightnessChanged ? $"Settings saved. Brightness{(_skyChanged ? ", sky and hills change" : " changes")} when you next open a world" :
        _skyChanged ? "Settings saved. Sky and hills change when you next open a Far Horizon or Summit Sea world" : "Settings saved";
    public string? SkyStatus => skyStatus?.Invoke();
    public string? BrightnessNote => ReferenceSceneColor.BrightnessNote;
    public bool Fits((int Width, int Height) size) => (fits ?? AlphaWindowSize.Fits)(size);

    public bool TryApply(AlphaSettings draft, out string? error)
    {
        var previous = read();
        var resized = draft.Window != previous.Window;
        if (resized && !_resize(draft.Window))
        {
            error = $"{(draft.FullScreen ? "Full screen" : "Resize")} rejected; previous settings kept";
            return false;
        }
        try
        {
            publish?.Invoke(draft);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            error = resized && !_resize(previous.Window)
                ? "Save failed; previous window could not be restored" : "Settings could not be saved";
            return false;
        }
        _skyChanged = draft.Sky != previous.Sky;
        _brightnessChanged = draft.Brightness != previous.Brightness;
        accept(draft);
        error = null;
        return true;
    }
}

/// <summary>Edits a draft of the settings by keyboard. Shared by the start menu and the pause menu.</summary>
internal sealed class SettingsEditor(SettingsTarget target)
{
    private const int SkyRow = 9;
    private const int KeysRow = 10;
    private const int ApplyRow = 11;
    private const int CancelRow = 12;
    private const int ResetRow = 13;
    private const int SkyBackRow = 8;
    private AlphaSettings _draft = target.Current;
    private int _row;
    private bool _skyOpen;
    private int _skySelection;
    private KeyEditor? _keys;
    private string? _error;

    /// <summary>True once the draft was applied. The editor is closed then.</summary>
    internal bool Applied { get; private set; }

    internal string Caption
    {
        get
        {
            if (_keys is { } keys)
                return keys.Caption;
            if (_skyOpen)
                return SkyCaption();
            var (width, height) = _draft.Size;
            string[] labels =
            [
                $"Window {(_draft.FullScreen ? "Full screen" : $"{width}x{height}")}", $"Mouse {_draft.Sensitivity}%", $"Invert {(_draft.InvertVertical ? "On" : "Off")}",
                $"Master {_draft.MasterVolume:P0}", $"Effects {_draft.EffectsVolume:P0}",
                $"Environment {_draft.EnvironmentVolume:P0}", $"Mute {(_draft.Muted ? "On" : "Off")}",
                $"Brightness {_draft.Brightness}%{(ReferenceSceneColor.BrightnessNote is { } note ? $" ({note})" : "")}",
                $"Autosave {(_draft.Autosave ? "On" : "Off")}",
                $"Sky and hills {(_draft.Sky.Any ? "On" : "Off")}",
                $"Keys {(_draft.Keys is null ? "Standard" : "Changed")}",
                "Apply", "Cancel", "Reset"
            ];
            labels[_row] = "> " + labels[_row];
            return $"Settings | {string.Join(" | ", labels)} | {_error ?? "Up/Down select; Left/Right edit; Enter; Esc cancel"}";
        }
    }

    /// <summary>Returns false when the editor closes, after Apply or without changes.</summary>
    internal bool Handle(InputSnapshot input)
    {
        if (_keys is { } keys)
        {
            if (!keys.Handle(input))
            {
                _draft = _draft with { Keys = keys.Keys.OrStandard() };
                _keys = null;
                _error = null;
            }
            return true;
        }
        if (_skyOpen)
        {
            HandleSky(input);
            return true;
        }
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
                7 => _draft with { Brightness = Math.Clamp(_draft.Brightness + 10 * direction, AlphaSettings.MinimumBrightness, AlphaSettings.MaximumBrightness) },
                8 => _draft with { Autosave = !_draft.Autosave },
                _ => _draft
            };
            return true;
        }
        if (!ConfirmPressed(input))
            return true;
        switch (_row)
        {
            case SkyRow:
                _skyOpen = true;
                _skySelection = 0;
                return true;
            case KeysRow:
                _keys = new KeyEditor(_draft.KeyMap);
                return true;
            case ApplyRow when _draft.KeyMap.FindConflict() is { } conflict:
                _error = KeyEditor.DescribeConflict(_draft.KeyMap, conflict);
                return true;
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

    // Edits the same draft. Escape and Back return to the settings, where Apply or Cancel decides.
    private void HandleSky(InputSnapshot input)
    {
        if (Pressed(input, InputControl.Escape))
        {
            _skyOpen = false;
            return;
        }
        if (TryNavigate(input, ref _skySelection, SkyBackRow + 1))
            return;
        var direction = Pressed(input, InputControl.Left) ? -1 : Pressed(input, InputControl.Right) ? 1 : 0;
        if (direction != 0)
            _draft = _skySelection switch
            {
                6 => _draft with { Sea = !_draft.Sea },
                7 => _draft with { SeaWaves = !_draft.SeaWaves },
                var row => _draft with { Sky = Change(_draft.Sky, row, direction) },
            };
        else if (_skySelection == SkyBackRow && ConfirmPressed(input))
            _skyOpen = false;
    }

    private static SkyEffects Change(SkyEffects sky, int row, int direction) => row switch
    {
        0 => sky with { NightSky = (NightSkyEffect)Math.Clamp((int)sky.NightSky + direction, 0, (int)NightSkyEffect.Aurora) },
        1 => sky with { Clouds = (CloudEffect)Math.Clamp((int)sky.Clouds + direction, 0, (int)CloudEffect.Layers) },
        2 => sky with { GroundFog = !sky.GroundFog },
        3 => sky with { DistantHills = !sky.DistantHills },
        4 => sky with { PropShadows = !sky.PropShadows },
        5 => sky with { Rain = !sky.Rain },
        _ => sky,
    };

    private string SkyCaption()
    {
        var sky = _draft.Sky;
        var night = sky.NightSky switch
        {
            NightSkyEffect.Off when sky.Any => "Stars (shown with other effects)",
            NightSkyEffect.Aurora => "Stars and aurora",
            var other => other.ToString(),
        };
        string[] labels =
        [
            $"Night sky {night}", $"Clouds {sky.Clouds}", $"Ground fog {(sky.GroundFog ? "On" : "Off")}",
            $"Distant hills {(sky.DistantHills ? "On" : "Off")}",
            $"Tree and rock shadows {(sky.PropShadows ? "On" : "Off")}",
            $"Rain {(!sky.Rain ? "Off" : sky.RainFalls ? "On" : "On (needs Clouds Layers)")}",
            $"Sea {(_draft.Sea ? "On" : "Off")} (Summit Sea, at once)",
            $"Sea waves {(!_draft.SeaWaves ? "Off" : _draft.Sea ? "On" : "On (needs Sea)")}", "Back",
        ];
        labels[_skySelection] = "> " + labels[_skySelection];
        var status = target.SkyStatus is { } text ? $"{text} | " : "";
        return $"Sky and hills (preview) | {string.Join(" | ", labels)} | {status}" +
            "Select Apply in Settings. Changes show when you next open a Far Horizon or Summit Sea world | Up/Down select; Left/Right edit; Esc back";
    }

    private static float Step(float volume, int direction) => Math.Clamp(volume + direction * 0.1f, 0, 1);

    // Full screen follows the largest size that fits. The window size stays chosen for the way back.
    private AlphaSettings SelectSize(AlphaSettings settings, int direction)
    {
        if (settings.FullScreen)
            return direction < 0 ? settings with { FullScreen = false } : settings;
        for (var index = settings.SizeIndex + direction; index >= 0 && index < AlphaSettings.SizeCount; index += direction)
        {
            var candidate = settings with { SizeIndex = index };
            if (target.Fits(candidate.Size))
                return candidate;
        }
        return direction > 0 ? settings with { FullScreen = true } : settings;
    }
}
