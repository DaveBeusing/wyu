using Groundwork.Core;
using WorldsYetUnseen.Interface;

namespace WorldsYetUnseen.Client;

/// <summary>Where the settings go. Every failed step keeps the previous settings everywhere.</summary>
internal interface ISettingsTarget
{
    AlphaSettings Current { get; }
    /// <summary>What the last applied settings do now and what waits for the next world.</summary>
    string AppliedNotice { get; }
    /// <summary>Why the brightness does nothing here, or null.</summary>
    string? BrightnessNote { get; }
    string? SkyStatus { get; }
    bool Fits((int Width, int Height) size);
    bool TryApply(AlphaSettings draft, out string? error);
}

/// <summary>The last news of a menu. It ends when the player goes on to another row.</summary>
internal sealed class MenuNotice
{
    private string? _row;

    internal string Text { get; private set; } = "";

    internal void Say(string text) => (Text, _row) = (text, null);

    /// <returns>True when it ended now, and the page must be built again.</returns>
    internal bool Settle(MenuState state)
    {
        if (Text.Length == 0 || state.Focused?.Id is not { } row || (_row ??= row) == row)
            return false;
        Say("");
        return true;
    }
}

/// <summary>The pages for settings and keys with their one draft. The menus before and in a game share them. Not thread-safe.</summary>
/// <param name="name">A key as the keyboard shows it.</param>
internal sealed class SettingsScreens(ISettingsTarget target, Func<InputControl, string> name, MenuNotice notice)
{
    private bool _onKeys;
    private AlphaSettings _draft;
    private InterfaceSettings _look = InterfaceSettings.Standard;
    private (AlphaSettings Settings, string Name)[] _windows = [];
    private string _tab = SettingsPages.Display;
    private int _group;
    private string _selectedKey = "", _refusedKey = "", _refusal = "";

    internal bool IsOpen { get; private set; }

    /// <summary>The look to draw with. Changes on the page show at once, and Cancel takes them back.</summary>
    /// <param name="sliding">True while the mouse holds a slider, which a new size would move away from it.</param>
    internal InterfaceSettings Look(bool sliding)
    {
        var wanted = IsOpen ? _draft.Look : target.Current.Look;
        return _look = sliding ? wanted with { Size = _look.Size } : wanted;
    }

    internal void Open(string tab)
    {
        (IsOpen, _onKeys, _tab, _draft) = (true, false, tab, target.Current);
        var windowed = _draft with { FullScreen = false };
        // The size in use stays in the list, even if another display has become too small for it.
        _windows =
        [
            .. Enumerable.Range(0, AlphaSettings.SizeCount).Select(index => windowed with { SizeIndex = index })
                .Where(candidate => candidate.SizeIndex == _draft.SizeIndex || target.Fits(candidate.Size))
                .Select(static candidate => (candidate, $"{candidate.Size.Width} x {candidate.Size.Height}")),
            (windowed with { FullScreen = true }, "Full screen"),
        ];
    }

    /// <summary>Does what the player wants, and closes after the last step.</summary>
    internal void Handle(MenuRequest request)
    {
        if (_onKeys)
            OnKeys(request);
        else
            OnSettings(request);
    }

    internal MenuPage Build() => _onKeys ? BuildKeys() : BuildSettings();

    /// <returns>True when the page must be built again.</returns>
    internal bool Settle(MenuState state)
    {
        if (!_onKeys || (state.Selected?.Id ?? "") is var selected && selected == _selectedKey)
            return false;
        _selectedKey = selected;
        if (_refusedKey != selected)
            _refusedKey = "";
        return true;
    }

    private void OnSettings(MenuRequest request)
    {
        switch (request)
        {
            case { Kind: MenuRequestKind.Close }:
                IsOpen = false;
                break;
            case { Kind: MenuRequestKind.Change }:
                var before = Values(_draft);
                _draft = Change(_draft, before, SettingsPages.Change(before, request));
                break;
            case { Id: SettingsPages.Apply }:
                if (target.TryApply(_draft, out var error))
                    IsOpen = false;
                notice.Say(error ?? target.AppliedNotice);
                break;
            case { Id: SettingsPages.Undo }:
                _draft = target.Current;
                break;
            case { Id: SettingsPages.Standard }:
                _draft = AlphaSettings.Defaults;
                break;
            case { Id: SettingsPages.Keys }:
                (_onKeys, _group, _refusedKey) = (true, 0, "");
                break;
            default:
                _tab = request.Id;
                break;
        }
    }

    private void OnKeys(MenuRequest request)
    {
        _refusedKey = "";
        var keys = _draft.KeyMap;
        switch (request)
        {
            case { Kind: MenuRequestKind.Close }:
                _onKeys = false;
                return;
            case { Kind: MenuRequestKind.Change }:
                _group = request.Value;
                return;
            case { Kind: MenuRequestKind.Key } when Enum.TryParse<GameKey>(request.Id, out var key):
                if (KeyBindings.Refuse(key, (InputControl)request.Value) is { } reason)
                    (_refusedKey, _refusal) = (request.Id, reason);
                else
                    keys = keys.With(key, (InputControl)request.Value);
                break;
            case { Id: KeysPages.StandardKey } when Enum.TryParse<GameKey>(_selectedKey, out var key):
                keys = keys.WithStandard(key);
                break;
            case { Id: KeysPages.StandardGroup }:
                keys = keys.WithStandard(KeyBindings.Pages[_group]);
                break;
            case { Id: KeysPages.StandardKeys }:
                keys = KeyBindings.Standard;
                break;
        }
        _draft = _draft with { Keys = keys.OrStandard() };
    }

    private MenuPage BuildSettings()
    {
        var (saved, keys) = (target.Current, _draft.KeyMap);
        return SettingsPages.SettingsPage(new(Values(saved), Values(_draft))
        {
            Tab = _tab, Windows = [.. _windows.Select(static window => window.Name)], BrightnessFixed = target.BrightnessNote,
            StandardKeys = _draft.Keys is null, KeysEdited = !keys.Equals(saved.KeyMap), SkyNow = target.SkyStatus ?? "", Notice = notice.Text,
            KeyConflict = keys.FindConflict() is { } both
                ? $"{name(keys[both.First])} is set for \"{KeyBindings.Label(both.First)}\" and \"{KeyBindings.Label(both.Second)}\". Change one under Keys." : null,
        });
    }

    private MenuPage BuildKeys()
    {
        var keys = _draft.KeyMap;
        return KeysPages.KeysPage(new([.. KeyBindings.Pages], _group,
        [
            .. KeyBindings.OnPage(KeyBindings.Pages[_group]).Select(key => new KeyEntry(key.ToString(), KeyBindings.Label(key), name(keys[key]), name(KeyBindings.Standard[key]))
            {
                Conflict = keys.FindConflict(key) is { } other ? KeyBindings.Label(other) : "",
            }),
        ]) { Selected = _selectedKey, Refused = _refusedKey, Reason = _refusal, Changed = _draft.Keys is not null });
    }

    private SettingsValues Values(AlphaSettings settings) => new()
    {
        Window = Math.Max(0, Array.FindIndex(_windows, window => window.Settings.Window == settings.Window ||
            settings.FullScreen && window.Settings.FullScreen)),
        Brightness = settings.Brightness,
        Size = settings.Look.Size, Hud = settings.Look.Hud, HighContrast = settings.Look.HighContrast, Opacity = settings.Look.Opacity, ReducedMotion = settings.Look.ReducedMotion,
        Master = Percent(settings.MasterVolume), Effects = Percent(settings.EffectsVolume), Environment = Percent(settings.EnvironmentVolume), Muted = settings.Muted,
        Sensitivity = settings.Sensitivity, InvertVertical = settings.InvertVertical, Autosave = settings.Autosave,
        NightSky = (int)settings.Sky.NightSky, Clouds = (int)settings.Sky.Clouds, GroundFog = settings.Sky.GroundFog, DistantHills = settings.Sky.DistantHills,
        PropShadows = settings.Sky.PropShadows, Rain = settings.Sky.Rain, Sea = settings.Sea, SeaWaves = settings.SeaWaves,
    };

    // Volumes and window sizes are finer or more than the page can show. What nobody touched keeps its exact value.
    private AlphaSettings Change(AlphaSettings draft, SettingsValues before, SettingsValues after)
    {
        if (after.Window != before.Window)
        {
            var window = _windows[after.Window].Settings;
            // Full screen keeps the chosen size for the way back.
            draft = window.FullScreen ? draft with { FullScreen = true } : draft with { FullScreen = false, SizeIndex = window.SizeIndex };
        }
        return draft with
        {
            Brightness = after.Brightness,
            Interface = new InterfaceSettings(after.Size, after.Hud, after.HighContrast, after.Opacity, after.ReducedMotion).OrStandard(),
            MasterVolume = Volume(draft.MasterVolume, before.Master, after.Master),
            EffectsVolume = Volume(draft.EffectsVolume, before.Effects, after.Effects),
            EnvironmentVolume = Volume(draft.EnvironmentVolume, before.Environment, after.Environment),
            Muted = after.Muted,
            Sensitivity = after.Sensitivity, InvertVertical = after.InvertVertical, Autosave = after.Autosave,
            Sky = new((NightSkyEffect)after.NightSky, (CloudEffect)after.Clouds, after.GroundFog, after.DistantHills, after.Rain, after.PropShadows),
            Sea = after.Sea, SeaWaves = after.SeaWaves,
        };

        static float Volume(float exact, int before, int after) => before == after ? exact : after / 100f;
    }

    private static int Percent(float volume) => (int)MathF.Round(volume * 100);
}
