using System.Collections.Immutable;
using Groundwork.Core;

namespace WorldsYetUnseen.Client;

internal static class SessionMenuSmoke
{
    private const string Controls = "WASD move";

    internal static void Run()
    {
        VerifySession();
        VerifySettings();
        VerifySettingsFailures();
        VerifyControls();
    }

    private static void VerifySession()
    {
        var menu = new SessionMenu(new SettingsTarget(() => AlphaSettings.Defaults,
            _ => throw new InvalidOperationException("Session navigation must not change settings."), null), Controls);
        Expect(menu, SessionMenuAction.None, Keys(InputControl.Escape, InputControl.Enter));
        if (!menu.IsOpen)
            throw new InvalidOperationException("Escape must open the menu and consume same-frame Enter.");
        Expect(menu, SessionMenuAction.None, Keys(InputControl.Down, InputControl.Enter));
        Expect(menu, SessionMenuAction.Save, Keys(InputControl.Enter));
        Select(menu, InputControl.Down, 3);
        Expect(menu, SessionMenuAction.None, Keys(InputControl.Enter));
        Expect(menu, SessionMenuAction.None, Keys(InputControl.Escape, InputControl.Enter));
        if (!menu.IsOpen)
            throw new InvalidOperationException("Cancelling discard must leave the session paused.");
        Expect(menu, SessionMenuAction.Resume, Keys(InputControl.Escape));
        Expect(menu, SessionMenuAction.None, Keys(InputControl.Escape));
        Expect(menu, SessionMenuAction.None, Keys(InputControl.Up));
        Expect(menu, SessionMenuAction.SaveAndLeave, Keys(InputControl.NumpadEnter));
        Expect(menu, SessionMenuAction.None, Keys(InputControl.Enter), saving: true, leaveAfterSave: true);
        Expect(menu, SessionMenuAction.CancelPendingLeave, Keys(InputControl.Escape), saving: true, leaveAfterSave: true);
        Expect(menu, SessionMenuAction.None, Keys(InputControl.Escape), saving: true);
        Expect(menu, SessionMenuAction.None, Keys(InputControl.Enter) with { TransitionLoss = true });
        Expect(menu, SessionMenuAction.None, FocusLoss(InputControl.Enter));
        Expect(menu, SessionMenuAction.None, Keys(InputControl.Up));
        Expect(menu, SessionMenuAction.Leave, Keys(InputControl.Enter), hasUnsavedProgress: false);
    }

    private static void VerifySettings()
    {
        var live = new AlphaSettings(0, 100, false, 0.5f);
        var directory = Path.Combine(Path.GetTempPath(), $"wyu-session-settings-{Guid.NewGuid():N}");
        var store = new AlphaSettingsStore(directory);
        var resized = new List<(int Width, int Height)>();
        try
        {
            // The middle size does not fit this display and must be skipped.
            var menu = new SessionMenu(new SettingsTarget(() => live, applied => live = applied, store.Publish,
                static size => size.Width != 1280, size => { resized.Add(size); return true; }), Controls);
            OpenSettings(menu);
            RequireCaption(menu, "> Window 960x540", "Mouse 100%", "Invert Off");
            Expect(menu, SessionMenuAction.None, Keys(InputControl.Right));
            RequireCaption(menu, "> Window 1600x900");
            Expect(menu, SessionMenuAction.None, Keys(InputControl.Down));
            Expect(menu, SessionMenuAction.None, Keys(InputControl.Right));
            Expect(menu, SessionMenuAction.None, FocusLoss(InputControl.Right));
            Expect(menu, SessionMenuAction.None, Keys(InputControl.Down));
            Expect(menu, SessionMenuAction.None, Keys(InputControl.Left));
            RequireCaption(menu, "Mouse 125%", "> Invert On");
            // Escape discards the draft and stays in the pause menu.
            Expect(menu, SessionMenuAction.None, Keys(InputControl.Escape));
            if (!menu.IsOpen || live != new AlphaSettings(0, 100, false, 0.5f) || resized.Count != 0 || Directory.Exists(directory))
                throw new InvalidOperationException("Cancelled settings changed the session.");
            RequireCaption(menu, "WYU paused", "> Settings");

            // Another editor may change the live settings between visits; the draft starts from them.
            live = live with { Muted = true };
            Expect(menu, SessionMenuAction.None, Keys(InputControl.Enter));
            Expect(menu, SessionMenuAction.None, Keys(InputControl.Right));
            Expect(menu, SessionMenuAction.None, Keys(InputControl.Down));
            Expect(menu, SessionMenuAction.None, Keys(InputControl.Right));
            Select(menu, InputControl.Down, 6);
            RequireCaption(menu, "> Apply");
            Expect(menu, SessionMenuAction.None, Keys(InputControl.Enter));
            var expected = new AlphaSettings(2, 125, false, 0.5f, Muted: true);
            if (live != expected || store.Load() != (expected, null) || !resized.SequenceEqual([(1600, 900)]))
                throw new InvalidOperationException("Applied settings must reach the window, the file and the session once.");
            RequireCaption(menu, "> Settings", "Settings saved");
            Expect(menu, SessionMenuAction.Resume, Keys(InputControl.Escape));
        }
        finally
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }
    }

    private static void VerifySettingsFailures()
    {
        var live = AlphaSettings.Defaults;
        var resized = new List<(int Width, int Height)>();
        var accepts = true;
        var target = new SettingsTarget(() => live, applied => live = applied, static _ => throw new IOException("denied"),
            static _ => true, size => { resized.Add(size); return accepts; });
        var draft = AlphaSettings.Defaults with { SizeIndex = 1, Sensitivity = 200 };
        if (target.TryApply(draft, out var error) || error != "Settings could not be saved" ||
            !resized.SequenceEqual([(1280, 720), (960, 540)]) || live != AlphaSettings.Defaults)
            throw new InvalidOperationException("A failed settings write must restore the window and keep the session settings.");
        accepts = false;
        if (target.TryApply(draft, out error) || error != "Resize rejected; previous settings kept" || live != AlphaSettings.Defaults)
            throw new InvalidOperationException("A rejected window size must keep the session settings.");

        // A rejected Apply keeps the draft open and names the reason.
        var menu = new SessionMenu(target, Controls);
        OpenSettings(menu);
        Select(menu, InputControl.Down, 7);
        Expect(menu, SessionMenuAction.None, Keys(InputControl.Enter));
        RequireCaption(menu, "> Apply", "Settings could not be saved");

        // Sessions without a settings file still accept changes and say that they are temporary.
        var temporary = new SettingsTarget(() => live, applied => live = applied, null, static _ => true, static _ => true);
        if (!temporary.TryApply(draft, out _) || live != draft || temporary.AppliedNotice != "Settings applied to this session only")
            throw new InvalidOperationException("A session without a settings file must apply settings and report their scope.");
    }

    private static void VerifyControls()
    {
        var menu = new SessionMenu(new SettingsTarget(() => AlphaSettings.Defaults, static _ => { }, null), Controls);
        Expect(menu, SessionMenuAction.None, Keys(InputControl.Escape));
        Select(menu, InputControl.Down, 3);
        Expect(menu, SessionMenuAction.None, Keys(InputControl.Enter));
        if (menu.Caption("ignored") != "Controls | WASD move | Esc back")
            throw new InvalidOperationException("Controls must show the keys of this session.");
        Expect(menu, SessionMenuAction.None, Keys(InputControl.Escape));
        if (!menu.IsOpen)
            throw new InvalidOperationException("Closing Controls must return to the pause menu.");
        RequireCaption(menu, "> Controls");
    }

    private static void OpenSettings(SessionMenu menu)
    {
        Expect(menu, SessionMenuAction.None, Keys(InputControl.Escape));
        Select(menu, InputControl.Down, 2);
        Expect(menu, SessionMenuAction.None, Keys(InputControl.Enter));
    }

    private static void Select(SessionMenu menu, InputControl direction, int count)
    {
        for (var step = 0; step < count; step++)
            Expect(menu, SessionMenuAction.None, Keys(direction));
    }

    private static void RequireCaption(SessionMenu menu, params string[] lines)
    {
        var shown = menu.Caption(null).Split(" | ");
        foreach (var line in lines)
            if (!shown.Contains(line, StringComparer.Ordinal))
                throw new InvalidOperationException($"Session menu must show '{line}': {menu.Caption(null)}");
    }

    private static InputSnapshot FocusLoss(InputControl control) => Keys(control) with
    {
        Events = [new(InputEventKind.FocusCleared, InputDevice.Keyboard, InputControl.Escape, 2, 0, default, 0),
            .. Keys(control).Events]
    };

    private static InputSnapshot Keys(params InputControl[] controls) => new(1,
        controls.Select((control, index) => new InputEvent(InputEventKind.Pressed, InputDevice.Keyboard, control,
            (ulong)index + 1, 0, default, 0)).ToImmutableArray(), controls.ToImmutableArray(), null, false);

    private static void Expect(SessionMenu menu, SessionMenuAction expected, InputSnapshot input,
        bool hasUnsavedProgress = true, bool saving = false, bool leaveAfterSave = false)
    {
        var observed = menu.Handle(input, hasUnsavedProgress, saving, leaveAfterSave);
        if (observed != expected)
            throw new InvalidOperationException($"Session menu expected {expected} but returned {observed}.");
    }
}
