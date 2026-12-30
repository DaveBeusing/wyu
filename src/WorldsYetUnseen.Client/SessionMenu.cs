using Groundwork.Core;
using static WorldsYetUnseen.Client.MenuInput;

namespace WorldsYetUnseen.Client;

internal enum SessionMenuAction { None, Resume, Save, SaveAndLeave, Leave, CancelPendingLeave }

/// <param name="settings">Receives settings changed during the session.</param>
/// <param name="controls">The keys that work in this session, shown under Controls.</param>
internal sealed class SessionMenu(SettingsTarget settings, Func<string> controls)
{
    private const int OptionCount = 6;
    private int _selection;
    private bool _confirmDiscard;
    private bool _showControls;
    private SettingsEditor? _editor;
    private string? _notice;

    internal bool IsOpen { get; private set; }

    internal string Caption(string? status)
    {
        if (_editor is { } editor)
            return editor.Caption;
        if (_showControls)
            return $"Controls | {controls()} | Esc back";
        if (_confirmDiscard)
            return "WYU paused | Leave without saving? Enter leaves | Esc cancels";
        var options = $"WYU paused | {Option(0, "Resume")} | {Option(1, "Save")} | {Option(2, "Settings")} | " +
            $"{Option(3, "Controls")} | {Option(4, "Leave")} | {Option(5, "Save and Leave")}";
        return (_notice ?? status) is { } line ? $"{options} | {line}" : options;
    }

    internal SessionMenuAction Handle(InputSnapshot input, bool hasUnsavedProgress, bool saving, bool leaveAfterSave)
    {
        if (input.TransitionLoss || input.Events.Any(static e => e.Kind == InputEventKind.FocusCleared))
            return SessionMenuAction.None;

        // These pages open only between saves and consume the snapshot that closes them.
        if (_editor is { } editor)
        {
            if (!editor.Handle(input))
            {
                _editor = null;
                _notice = editor.Applied ? settings.AppliedNotice : null;
            }
            return SessionMenuAction.None;
        }
        if (_showControls)
        {
            _showControls = !Pressed(input, InputControl.Escape) && !ConfirmPressed(input);
            return SessionMenuAction.None;
        }

        if (Pressed(input, InputControl.Escape))
        {
            if (_confirmDiscard)
            {
                _confirmDiscard = false;
                return SessionMenuAction.None;
            }
            if (IsOpen && saving)
                return leaveAfterSave ? SessionMenuAction.CancelPendingLeave : SessionMenuAction.None;
            if (IsOpen)
                return Resume();

            IsOpen = true;
            _selection = 0;
            return SessionMenuAction.None;
        }

        if (!IsOpen || saving)
            return SessionMenuAction.None;
        if (_confirmDiscard)
            return ConfirmPressed(input) ? SessionMenuAction.Leave : SessionMenuAction.None;

        // Navigation renders before a later confirmation can act on it.
        if (TryNavigate(input, ref _selection, OptionCount) || !ConfirmPressed(input))
            return SessionMenuAction.None;

        _notice = null;
        switch (_selection)
        {
            case 0: return Resume();
            case 1: return SessionMenuAction.Save;
            case 2:
                _editor = new SettingsEditor(settings);
                return SessionMenuAction.None;
            case 3:
                _showControls = true;
                return SessionMenuAction.None;
            case 4 when hasUnsavedProgress:
                _confirmDiscard = true;
                return SessionMenuAction.None;
            case 4: return SessionMenuAction.Leave;
            default: return SessionMenuAction.SaveAndLeave;
        }
    }

    private SessionMenuAction Resume()
    {
        IsOpen = false;
        _notice = null;
        return SessionMenuAction.Resume;
    }

    private string Option(int index, string text) => _selection == index ? $"> {text}" : text;
}
