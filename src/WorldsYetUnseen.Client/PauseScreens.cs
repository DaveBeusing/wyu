using Groundwork.Core;
using WorldsYetUnseen.Interface;

namespace WorldsYetUnseen.Client;

internal enum SessionMenuAction { None, Resume, Save, SaveAndLeave, Leave, CancelPendingLeave }

/// <summary>
/// The pages of a paused game: pause, leaving, settings and keys. Each round the host passes the input to
/// <see cref="Handle"/> and then shows the result of <see cref="Show"/>. Not thread-safe.
/// </summary>
internal sealed class PauseScreens
{
    private enum Screen { Closed, Pause, Leave, Settings }

    private readonly MenuNotice _notice;
    private readonly SettingsScreens _settings;
    private Menu _menu = new();
    private Screen _screen;
    private MenuState? _shown;
    private PauseState _facts = new();

    internal PauseScreens(ISettingsTarget target, Func<InputControl, string> name)
    {
        _notice = new();
        _settings = new(target, name, _notice);
    }

    internal bool IsOpen => _screen != Screen.Closed;

    /// <summary>The look to draw with.</summary>
    internal InterfaceSettings Look => _settings.Look(_menu.IsSliding);

    internal void Open()
    {
        // A new pause starts at the top again.
        (_menu, _screen, _shown) = (new(), Screen.Pause, null);
        _notice.Say("");
    }

    /// <param name="facts">What the pause page says about the world.</param>
    internal MenuState Show(PauseState facts, in InterfacePage room)
    {
        _facts = facts;
        // A notice ends and a key is selected only after the menu knows its focus, so the page may need another round.
        for (var round = 0; ; round++)
        {
            _shown = _menu.Show(Build(), room);
            if (!(_notice.Settle(_shown) | _settings.Settle(_shown)) || round == 2)
                return _shown;
        }
    }

    /// <returns>What the host has to do with the world. Everything else is already done.</returns>
    internal SessionMenuAction Handle(ReadOnlySpan<MenuEvent> events, bool interrupted = false)
    {
        var action = SessionMenuAction.None;
        foreach (var request in _menu.Handle(events, interrupted))
        {
            _notice.Say("");
            var next = _screen switch
            {
                Screen.Pause => OnPause(request),
                Screen.Leave => OnLeave(request),
                Screen.Settings => OnSettings(request),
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
        _screen = Screen.Settings;
        _settings.Open(tab);
    }

    private SessionMenuAction OnSettings(MenuRequest request)
    {
        _settings.Handle(request);
        if (!_settings.IsOpen)
            _screen = Screen.Pause;
        return SessionMenuAction.None;
    }

    private MenuPage Build() => _screen switch
    {
        Screen.Leave => PausePages.LeavePage(_facts),
        Screen.Settings => _settings.Build(),
        // What the player just did comes before the last news about the world.
        _ => PausePages.PausePage(_notice.Text.Length > 0 ? _facts with { Notice = _notice.Text } : _facts),
    };
}
