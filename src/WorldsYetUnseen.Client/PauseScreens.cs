using Groundwork.Core;
using WorldsYetUnseen.Interface;

namespace WorldsYetUnseen.Client;

internal enum SessionMenuAction { None, Resume, Save, SaveAndLeave, Leave, CancelPendingLeave }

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

/// <summary>
/// The pages of a paused game: pause, leaving, settings and keys. Each round the host passes the input to
/// <see cref="Handle"/> and then shows the result of <see cref="Show"/>. Not thread-safe.
/// </summary>
/// <param name="name">A key as the keyboard shows it.</param>
internal sealed class PauseScreens(ISettingsTarget target, Func<InputControl, string> name)
{
    private enum Screen { Closed, Pause, Leave, Settings, Keys }

    private Menu _menu = new();
    private Screen _screen;
    private MenuState? _shown;
    private PauseState _facts = new();
    private AlphaSettings _draft;
    private InterfaceSettings _look = InterfaceSettings.Standard;
    private (AlphaSettings Settings, string Name)[] _windows = [];
    private string _tab = SettingsPages.Display;
    private int _group;
    private string _selectedKey = "", _refusedKey = "", _refusal = "";
    private string _notice = "";
    private string? _noticeRow;

    internal bool IsOpen => _screen != Screen.Closed;

    /// <summary>The look to draw with. Changes on the settings page show at once, and Cancel takes them back.</summary>
    internal InterfaceSettings Look
    {
        get
        {
            var wanted = _screen is Screen.Settings or Screen.Keys ? _draft.Look : target.Current.Look;
            // A new size moves the slider away from the mouse that holds it.
            return _look = _menu.IsSliding ? wanted with { Size = _look.Size } : wanted;
        }
    }

    internal void Open()
    {
        // A new pause starts at the top again.
        (_menu, _screen, _shown) = (new(), Screen.Pause, null);
        Say("");
    }

    /// <param name="facts">What the pause page says about the world.</param>
    internal MenuState Show(PauseState facts, in InterfacePage room)
    {
        _facts = facts;
        // A notice ends and a key is selected only after the menu knows its focus, so the page may need another round.
        for (var round = 0; ; round++)
        {
            _shown = _menu.Show(Build(), room);
            if (!Settle(_shown) || round == 2)
                return _shown;
        }
    }

    /// <returns>What the host has to do with the world. Everything else is already done.</returns>
    internal SessionMenuAction Handle(ReadOnlySpan<MenuEvent> events, bool interrupted = false)
    {
        var action = SessionMenuAction.None;
        foreach (var request in _menu.Handle(events, interrupted))
        {
            Say("");
            var next = _screen switch
            {
                Screen.Pause => OnPause(request),
                Screen.Leave => OnLeave(request),
                Screen.Settings => OnSettings(request),
                Screen.Keys => OnKeys(request),
                _ => SessionMenuAction.None,
            };
            action = next == SessionMenuAction.None ? action : next;
        }
        if (action is SessionMenuAction.Resume or SessionMenuAction.Leave)
            _screen = Screen.Closed;
        return action;
    }

    /// <summary>The length of a play time that would be lost.</summary>
    /// <param name="ticks">Steps of the simulation, 60 in a second.</param>
    internal static string DescribePlay(ulong ticks)
    {
        var minutes = ticks / 3600;
        return minutes switch
        {
            0 => "less than a minute of play",
            1 => "1 minute of play",
            < 120 => $"{minutes} minutes of play",
            _ => $"{minutes / 60} h {minutes % 60} min of play",
        };
    }

    private SessionMenuAction OnPause(MenuRequest request)
    {
        if (request.Kind == MenuRequestKind.Close)
            return _facts.Saving switch
            {
                PauseSaving.No => SessionMenuAction.Resume,
                PauseSaving.Leave => SessionMenuAction.CancelPendingLeave,
                _ => SessionMenuAction.None,
            };
        switch (request.Id)
        {
            case PausePages.Resume: return SessionMenuAction.Resume;
            case PausePages.Save: return SessionMenuAction.Save;
            case PausePages.Settings: OpenSettings(SettingsPages.Display); break;
            case PausePages.Controls: OpenSettings(SettingsPages.Controls); break;
            case PausePages.Leave when _facts.Unsaved.Length == 0: return SessionMenuAction.Leave;
            case PausePages.Leave: _screen = Screen.Leave; break;
        }
        return SessionMenuAction.None;
    }

    private SessionMenuAction OnLeave(MenuRequest request)
    {
        if (request is { Kind: MenuRequestKind.Activate, Id: PausePages.LeaveUnsaved })
            return SessionMenuAction.Leave;
        _screen = Screen.Pause;
        return request is { Kind: MenuRequestKind.Activate, Id: PausePages.SaveAndLeave } ? SessionMenuAction.SaveAndLeave : SessionMenuAction.None;
    }

    private void OpenSettings(string tab)
    {
        (_screen, _tab, _draft) = (Screen.Settings, tab, target.Current);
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

    private SessionMenuAction OnSettings(MenuRequest request)
    {
        switch (request)
        {
            case { Kind: MenuRequestKind.Close }:
                _screen = Screen.Pause;
                break;
            case { Kind: MenuRequestKind.Change }:
                var before = Values(_draft);
                _draft = Change(_draft, before, SettingsPages.Change(before, request));
                break;
            case { Id: SettingsPages.Apply }:
                if (target.TryApply(_draft, out var error))
                    _screen = Screen.Pause;
                Say(error ?? target.AppliedNotice);
                break;
            case { Id: SettingsPages.Undo }:
                _draft = target.Current;
                break;
            case { Id: SettingsPages.Standard }:
                _draft = AlphaSettings.Defaults;
                break;
            case { Id: SettingsPages.Keys }:
                (_screen, _group, _refusedKey) = (Screen.Keys, 0, "");
                break;
            default:
                _tab = request.Id;
                break;
        }
        return SessionMenuAction.None;
    }

    private SessionMenuAction OnKeys(MenuRequest request)
    {
        _refusedKey = "";
        var keys = _draft.KeyMap;
        switch (request)
        {
            case { Kind: MenuRequestKind.Close }:
                _screen = Screen.Settings;
                return SessionMenuAction.None;
            case { Kind: MenuRequestKind.Change }:
                _group = request.Value;
                return SessionMenuAction.None;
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
        return SessionMenuAction.None;
    }

    private MenuPage Build() => _screen switch
    {
        Screen.Leave => PausePages.LeavePage(_facts),
        Screen.Settings => BuildSettings(),
        Screen.Keys => BuildKeys(),
        // What the player just did comes before the last news about the world.
        _ => PausePages.PausePage(_notice.Length > 0 ? _facts with { Notice = _notice } : _facts),
    };

    private MenuPage BuildSettings()
    {
        var (saved, keys) = (target.Current, _draft.KeyMap);
        return SettingsPages.SettingsPage(new(Values(saved), Values(_draft))
        {
            Tab = _tab, Windows = [.. _windows.Select(static window => window.Name)], BrightnessFixed = target.BrightnessNote,
            StandardKeys = _draft.Keys is null, KeysEdited = !keys.Equals(saved.KeyMap), SkyNow = target.SkyStatus ?? "", HasHud = false, Notice = _notice,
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

    /// <returns>True when the page must be built again.</returns>
    private bool Settle(MenuState state)
    {
        var again = false;
        if (_notice.Length > 0 && state.Focused?.Id is { } row)
        {
            _noticeRow ??= row;
            if (_noticeRow != row)
            {
                Say("");
                again = true;
            }
        }
        if (_screen == Screen.Keys && (state.Selected?.Id ?? "") is var selected && selected != _selectedKey)
        {
            _selectedKey = selected;
            if (_refusedKey != selected)
                _refusedKey = "";
            again = true;
        }
        return again;
    }

    private void Say(string notice) => (_notice, _noticeRow) = (notice, null);

    private SettingsValues Values(AlphaSettings settings) => new()
    {
        Window = Math.Max(0, Array.FindIndex(_windows, window => window.Settings.Window == settings.Window ||
            settings.FullScreen && window.Settings.FullScreen)),
        Brightness = settings.Brightness,
        Size = settings.Look.Size, Hud = settings.Look.Hud, HighContrast = settings.Look.HighContrast, Opacity = settings.Look.Opacity, ReducedMotion = settings.Look.ReducedMotion,
        Master = Percent(settings.MasterVolume), Effects = Percent(settings.EffectsVolume), Environment = Percent(settings.EnvironmentVolume), Muted = settings.Muted,
        Sensitivity = settings.Sensitivity, InvertVertical = settings.InvertVertical, Autosave = settings.Autosave,
        NightSky = (int)settings.Sky.NightSky, Clouds = (int)settings.Sky.Clouds, GroundFog = settings.Sky.GroundFog, DistantHills = settings.Sky.DistantHills,
        PropShadows = settings.Sky.PropShadows, Rain = settings.Sky.Rain, Sea = settings.Sea,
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
            Sea = after.Sea,
        };

        static float Volume(float exact, int before, int after) => before == after ? exact : after / 100f;
    }

    private static int Percent(float volume) => (int)MathF.Round(volume * 100);
}
