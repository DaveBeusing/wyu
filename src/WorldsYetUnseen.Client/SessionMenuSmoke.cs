using System.Collections.Immutable;
using System.Numerics;
using Groundwork.Core;
using Groundwork.Persistence;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;
using Groundwork.Rendering.Optics;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

internal static class SessionMenuSmoke
{
    private static readonly Func<string> Controls = static () => "WASD move";

    internal static void Run()
    {
        VerifySession();
        VerifySettings();
        VerifyFullScreen();
        VerifySettingsFailures();
        VerifyControls();
        VerifyKeys();
        VerifySkyEffects();
        VerifyImageEffects();
        VerifySkyEffectsMode();
        VerifyGlobeSky();
        VerifyAutosavePrompt();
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
        var resized = new List<WindowLayout>();
        try
        {
            // The middle size does not fit this display and must be skipped.
            var menu = new SessionMenu(new SettingsTarget(() => live, applied => live = applied, store.Publish,
                static size => size.Width != 1280, layout => { resized.Add(layout); return true; }), Controls);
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
            Select(menu, InputControl.Down, 7);
            RequireCaption(menu, "> Autosave On");
            Expect(menu, SessionMenuAction.None, Keys(InputControl.Right));
            RequireCaption(menu, "> Autosave Off");
            Select(menu, InputControl.Down, 4);
            RequireCaption(menu, "> Apply");
            Expect(menu, SessionMenuAction.None, Keys(InputControl.Enter));
            var expected = new AlphaSettings(2, 125, false, 0.5f, Muted: true, Autosave: false);
            if (live != expected || store.Load() != (expected, null) || !resized.SequenceEqual([new((1600, 900), false)]))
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

    private static void VerifyFullScreen()
    {
        var live = AlphaSettings.Defaults;
        var applied = new List<WindowLayout>();
        var accepts = true;
        var menu = new SessionMenu(new SettingsTarget(() => live, settings => live = settings, null,
            static size => size.Width != 1600, layout => { applied.Add(layout); return accepts; }), Controls);
        OpenSettings(menu);
        // Full screen follows the largest size that fits this display, and the size stays chosen.
        Select(menu, InputControl.Right, 3);
        RequireCaption(menu, "> Window Full screen");
        Expect(menu, SessionMenuAction.None, Keys(InputControl.Left));
        RequireCaption(menu, "> Window 1280x720");
        Expect(menu, SessionMenuAction.None, Keys(InputControl.Right));
        Select(menu, InputControl.Down, 12);
        accepts = false;
        Expect(menu, SessionMenuAction.None, Keys(InputControl.Enter));
        RequireCaption(menu, "Window Full screen", "> Apply", "Full screen rejected; previous settings kept");
        if (live != AlphaSettings.Defaults)
            throw new InvalidOperationException("A rejected full screen must keep the session settings.");
        accepts = true;
        Expect(menu, SessionMenuAction.None, Keys(InputControl.Enter));
        if (live != AlphaSettings.Defaults with { SizeIndex = 1, FullScreen = true } ||
            !applied.SequenceEqual([new((1280, 720), true), new((1280, 720), true)]))
            throw new InvalidOperationException("Full screen must reach the window and the session.");

        // A minimized window refuses full screen while a world opens. The settings then name the window, so Apply works later.
        var saved = live;
        if (!AlphaWindow.TryOpen(ref live, static _ => true) || live != saved)
            throw new InvalidOperationException("Opened full screen changed the settings.");
        if (AlphaWindow.TryOpen(ref live, static _ => false) || live != saved with { FullScreen = false })
            throw new InvalidOperationException("Refused full screen stays in the settings.");
        applied.Clear();
        OpenSettings(menu = new SessionMenu(new SettingsTarget(() => live, settings => live = settings, null,
            static size => size.Width != 1600, layout => { applied.Add(layout); return true; }), Controls));
        Expect(menu, SessionMenuAction.None, Keys(InputControl.Right));
        Select(menu, InputControl.Down, 12);
        Expect(menu, SessionMenuAction.None, Keys(InputControl.Enter));
        if (live != saved || !applied.SequenceEqual([saved.Window]))
            throw new InvalidOperationException("Full screen cannot be chosen again after it was refused.");
    }

    private static void VerifySettingsFailures()
    {
        var live = AlphaSettings.Defaults;
        var resized = new List<WindowLayout>();
        var accepts = true;
        var target = new SettingsTarget(() => live, applied => live = applied, static _ => throw new IOException("denied"),
            static _ => true, layout => { resized.Add(layout); return accepts; });
        var draft = AlphaSettings.Defaults with { SizeIndex = 1, Sensitivity = 200 };
        if (target.TryApply(draft, out var error) || error != "Settings could not be saved" ||
            !resized.SequenceEqual([new((1280, 720), false), new((960, 540), false)]) || live != AlphaSettings.Defaults)
            throw new InvalidOperationException("A failed settings write must restore the window and keep the session settings.");
        accepts = false;
        if (target.TryApply(draft, out error) || error != "Resize rejected; previous settings kept" || live != AlphaSettings.Defaults)
            throw new InvalidOperationException("A rejected window size must keep the session settings.");

        // A rejected Apply keeps the draft open and names the reason.
        var menu = new SessionMenu(target, Controls);
        OpenSettings(menu);
        Select(menu, InputControl.Down, 12);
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

    private static void VerifyKeys()
    {
        var live = AlphaSettings.Defaults;
        var menu = new SessionMenu(new SettingsTarget(() => live, applied => live = applied, null, static _ => true, static _ => true),
            () => $"{live.KeyMap.MoveNames()} move, {live.KeyMap.Name(GameKey.Dig)} dig");
        OpenSettings(menu);
        Select(menu, InputControl.Down, 11);
        RequireCaption(menu, "> Keys Standard");
        Expect(menu, SessionMenuAction.None, Keys(InputControl.Enter));
        RequireCaption(menu, "> Page 1/8: Movement", "Forward: W", "Second function, dive (hold): Shift");
        // The step to the page consumes its frame. A reserved key keeps waiting and Escape keeps the old key.
        Select(menu, InputControl.Down, 1);
        Expect(menu, SessionMenuAction.None, Keys(InputControl.Enter));
        RequireCaption(menu, "Press the new key for \"Forward\"", "Now W");
        Expect(menu, SessionMenuAction.None, Keys(InputControl.Enter));
        RequireCaption(menu, "Press the new key for \"Forward\"", "This key is reserved. Choose another one.");
        Expect(menu, SessionMenuAction.None, FocusLoss(InputControl.K));
        Expect(menu, SessionMenuAction.None, Keys(InputControl.Escape));
        RequireCaption(menu, "> Forward: W");

        // World, Dig: F is already the scanner.
        Select(menu, InputControl.Right, 1);
        Select(menu, InputControl.Down, 1);
        Expect(menu, SessionMenuAction.None, Keys(InputControl.Enter));
        Expect(menu, SessionMenuAction.None, Keys(InputControl.F));
        RequireCaption(menu, "> Dig, mine, interact: F (also Scan)", "Scan: F (also Dig, mine, interact)");
        Expect(menu, SessionMenuAction.None, Keys(InputControl.Escape));
        RequireCaption(menu, "> Keys Changed");
        Select(menu, InputControl.Down, 1);
        Expect(menu, SessionMenuAction.None, Keys(InputControl.Enter));
        RequireCaption(menu, "> Apply", "F is set for \"Dig, mine, interact\" and \"Scan\". Change one under Keys");
        if (live != AlphaSettings.Defaults)
            throw new InvalidOperationException("Keys with a conflict were applied.");

        // The other half of the swap solves it.
        Select(menu, InputControl.Up, 1);
        Expect(menu, SessionMenuAction.None, Keys(InputControl.Enter));
        Select(menu, InputControl.Right, 1);
        Select(menu, InputControl.Down, 5);
        RequireCaption(menu, "> Scan: F (also Dig, mine, interact)");
        Expect(menu, SessionMenuAction.None, Keys(InputControl.Enter));
        Expect(menu, SessionMenuAction.None, Keys(InputControl.E));
        Expect(menu, SessionMenuAction.None, Keys(InputControl.Escape));
        Select(menu, InputControl.Down, 1);
        Expect(menu, SessionMenuAction.None, Keys(InputControl.Enter));
        if (live != AlphaSettings.Defaults with { Keys = KeyBindings.Standard.With(GameKey.Dig, InputControl.F).With(GameKey.Scan, InputControl.E) })
            throw new InvalidOperationException("Swapped keys did not reach the session.");
        var keys = live.KeyMap;
        if (!keys.Pressed(Keys(InputControl.F), GameKey.Dig) || keys.Pressed(Keys(InputControl.E), GameKey.Dig) || !keys.Pressed(Keys(InputControl.E), GameKey.Place) ||
            keys.Pressed(Keys(InputControl.F) with { TransitionLoss = true }, GameKey.Dig) ||
            !keys.Held(new(1, [], [InputControl.RightShift], null, false), GameKey.Second))
            throw new InvalidOperationException("The game does not read the chosen keys.");
        Select(menu, InputControl.Down, 1);
        Expect(menu, SessionMenuAction.None, Keys(InputControl.Enter));
        if (menu.Caption(null) != "Controls | WASD move, F dig | Esc back")
            throw new InvalidOperationException($"Hints do not name the chosen keys: {menu.Caption(null)}");
        var arrows = KeyBindings.Standard.With(GameKey.MoveForward, InputControl.Up);
        if (arrows.MoveNames() != "Up/A/S/D")
            throw new InvalidOperationException($"Long key names run together: {arrows.MoveNames()}");
    }

    private static void VerifySkyEffects()
    {
        var live = AlphaSettings.Defaults;
        var directory = Path.Combine(Path.GetTempPath(), $"wyu-sky-settings-{Guid.NewGuid():N}");
        var store = new AlphaSettingsStore(directory);
        try
        {
            var menu = new SessionMenu(new SettingsTarget(() => live, applied => live = applied, store.Publish,
                static _ => true, static _ => true, static () => "Active now: none"), Controls);
            OpenSettings(menu);
            RequireCaption(menu, "Sky and hills Off");
            Select(menu, InputControl.Down, 9);
            Expect(menu, SessionMenuAction.None, Keys(InputControl.Enter));
            RequireCaption(menu, "> Night sky Off", "Clouds Off", "Ground fog Off", "Distant hills Off", "Tree and rock shadows Off", "Rain Off", "Sea On (Summit Sea, at once)", "Active now: none");
            Expect(menu, SessionMenuAction.None, Keys(InputControl.Down));
            Select(menu, InputControl.Right, 5);
            RequireCaption(menu, "Night sky Stars (shown with other effects)", "> Clouds Layers");
            Expect(menu, SessionMenuAction.None, Keys(InputControl.Left));
            Select(menu, InputControl.Down, 2);
            Expect(menu, SessionMenuAction.None, Keys(InputControl.Right));
            Expect(menu, SessionMenuAction.None, FocusLoss(InputControl.Right));
            RequireCaption(menu, "Clouds High", "> Distant hills On");
            Expect(menu, SessionMenuAction.None, Keys(InputControl.Down));
            Expect(menu, SessionMenuAction.None, Keys(InputControl.Right));
            RequireCaption(menu, "> Tree and rock shadows On");
            Expect(menu, SessionMenuAction.None, Keys(InputControl.Down));
            Expect(menu, SessionMenuAction.None, Keys(InputControl.Right));
            RequireCaption(menu, "> Rain On (needs Clouds Layers)");
            Expect(menu, SessionMenuAction.None, Keys(InputControl.Down));
            Expect(menu, SessionMenuAction.None, Keys(InputControl.Right));
            RequireCaption(menu, "> Sea Off (Summit Sea, at once)");
            // Escape keeps the draft and returns to the settings.
            Expect(menu, SessionMenuAction.None, Keys(InputControl.Escape));
            RequireCaption(menu, "> Sky and hills On");
            if (live != AlphaSettings.Defaults || Directory.Exists(directory))
                throw new InvalidOperationException("Sky effects must wait for Apply.");
            Select(menu, InputControl.Down, 3);
            Expect(menu, SessionMenuAction.None, Keys(InputControl.Enter));
            var expected = AlphaSettings.Defaults with { Sky = new(Clouds: CloudEffect.High, DistantHills: true, Rain: true, PropShadows: true), Sea = false };
            if (live != expected || store.Load() != (expected, null))
                throw new InvalidOperationException("Applied sky effects must reach the session and the settings file.");
            RequireCaption(menu, "Settings saved. Sky and hills change when you next open a Far Horizon or Summit Sea world");

            Expect(menu, SessionMenuAction.None, Keys(InputControl.Enter));
            Select(menu, InputControl.Down, 7);
            var note = ReferenceSceneColor.BrightnessNote is { } reason ? $" ({reason})" : "";
            Select(menu, InputControl.Left, 9);
            RequireCaption(menu, $"> Brightness 50%{note}");
            Select(menu, InputControl.Right, 20);
            RequireCaption(menu, $"> Brightness 200%{note}");
            Select(menu, InputControl.Left, 7);
            Select(menu, InputControl.Down, 5);
            Expect(menu, SessionMenuAction.None, Keys(InputControl.Enter));
            if (live != expected with { Brightness = 130 } || store.Load() != (live, null))
                throw new InvalidOperationException("Applied brightness must reach the session and the settings file.");
            RequireCaption(menu, "Settings saved. Brightness changes when you next open a world");
        }
        finally
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }
    }

    private static void VerifyImageEffects()
    {
        ImageEffects.Verify();
        var live = AlphaSettings.Defaults;
        var directory = Path.Combine(Path.GetTempPath(), $"wyu-image-settings-{Guid.NewGuid():N}");
        var store = new AlphaSettingsStore(directory);
        try
        {
            var menu = new SessionMenu(new SettingsTarget(() => live, applied => live = applied, store.Publish,
                static _ => true, static _ => true), Controls);
            OpenSettings(menu);
            Select(menu, InputControl.Down, 10);
            RequireCaption(menu, "> Image quality Standard");
            Expect(menu, SessionMenuAction.None, Keys(InputControl.Enter));
            string[] rows = ["Shade in corners", "Light on plants", "Shadows on plants", "Cloud shadows", "Cave lamp and rock", "Sea waves",
                "Sunlight on the seabed", "Wet ground", "Detailed clouds", "Ground textures", "Steady fine detail", "Soft detail change", "Stone and bark"];
            // These four reach only a new renderer.
            string Named(int row, string state) => $"{rows[row]} {state}{(row > 8 ? " (next world)" : "")}";
            RequireCaption(menu, ["> Quality Standard", .. Enumerable.Range(0, rows.Length).Select(row => Named(row, "Off"))]);
            // Each row switches one effect. Shadows on plants, sunlight on the seabed, wet ground and detailed clouds do not belong to High.
            for (var row = 0; row < rows.Length; row++)
            {
                Expect(menu, SessionMenuAction.None, Keys(InputControl.Down));
                Expect(menu, SessionMenuAction.None, Keys(InputControl.Right));
                RequireCaption(menu, row is 3 or 8 ? $"> {rows[row]} On (needs Clouds Layers)" : row == 7 ? "> Wet ground On (needs Rain)" : $"> {Named(row, "On")}", "Quality Custom");
            }
            Select(menu, InputControl.Up, 4);
            Expect(menu, SessionMenuAction.None, Keys(InputControl.Left));
            RequireCaption(menu, "> Detailed clouds Off", "Quality Custom");
            Select(menu, InputControl.Up, 1);
            Expect(menu, SessionMenuAction.None, Keys(InputControl.Left));
            RequireCaption(menu, "> Wet ground Off", "Quality Custom");
            Select(menu, InputControl.Up, 1);
            Expect(menu, SessionMenuAction.None, Keys(InputControl.Left));
            RequireCaption(menu, "> Sunlight on the seabed Off", "Quality Custom");
            Select(menu, InputControl.Up, 4);
            Expect(menu, SessionMenuAction.None, Keys(InputControl.Left));
            RequireCaption(menu, "> Shadows on plants Off", "Quality High");
            Select(menu, InputControl.Up, 3);
            Expect(menu, SessionMenuAction.None, Keys(InputControl.Left));
            RequireCaption(menu, "> Quality Standard", "Sea waves Off");
            Expect(menu, SessionMenuAction.None, Keys(InputControl.Right));
            RequireCaption(menu, "> Quality High");
            Expect(menu, SessionMenuAction.None, Keys(InputControl.Escape));
            RequireCaption(menu, "> Image quality High");
            if (live != AlphaSettings.Defaults)
                throw new InvalidOperationException("Image effects must wait for Apply.");
            Select(menu, InputControl.Down, 2);
            Expect(menu, SessionMenuAction.None, Keys(InputControl.Enter));
            if (live != AlphaSettings.Defaults with { Image = ImageEffects.High } || store.Load() != (live, null))
                throw new InvalidOperationException("Applied image effects must reach the session and the settings file.");
            RequireCaption(menu, "Settings saved. Ground and detail change when you next open a world");

            // One effect that shows at once needs no new world.
            Expect(menu, SessionMenuAction.None, Keys(InputControl.Enter));
            Select(menu, InputControl.Down, 10);
            Expect(menu, SessionMenuAction.None, Keys(InputControl.Enter));
            Expect(menu, SessionMenuAction.None, Keys(InputControl.Down));
            Expect(menu, SessionMenuAction.None, Keys(InputControl.Left));
            Expect(menu, SessionMenuAction.None, Keys(InputControl.Escape));
            Select(menu, InputControl.Down, 2);
            Expect(menu, SessionMenuAction.None, Keys(InputControl.Enter));
            if (live.Image != ImageEffects.High with { AmbientShade = false } || store.Load() != (live, null))
                throw new InvalidOperationException("One image effect must be able to leave the others on.");
            if (menu.Caption(null).Contains("next open", StringComparison.Ordinal))
                throw new InvalidOperationException("An effect that shows at once asked for a new world.");
        }
        finally
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }
    }

    private static void VerifyAutosavePrompt()
    {
        var saved = new DateTimeOffset(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);
        var checkpoint = new VolumeCheckpoint(new(Guid.NewGuid(), 0, Guid.NewGuid()), Guid.NewGuid(),
            new ReferencePlanet(Guid.NewGuid(), 42).Descriptor, 1, 1, new byte[8], []);
        var offer = new AutosaveOffer(checkpoint, saved.AddMinutes(5), false, [checkpoint.Operation]);
        var both = new AutosavePrompt(offer, hasLastSave: true, saved);
        RequireMenu(both, "Autosave found", $"\n> Continue autosave · {SaveTime.Format(saved.AddMinutes(5))}\n",
            $"\nContinue last save · {SaveTime.Format(saved)}\n", "Your last save stays as it is");
        Require(both, AutosaveChoice.None, Keys(InputControl.Down, InputControl.Enter));
        RequireMenu(both, "\n> Continue last save");
        Require(both, AutosaveChoice.None, FocusLoss(InputControl.Enter));
        Require(both, AutosaveChoice.LastSave, Keys(InputControl.Enter));
        Require(both, AutosaveChoice.None, Keys(InputControl.Up));
        Require(both, AutosaveChoice.Autosave, Keys(InputControl.NumpadEnter));
        Require(both, AutosaveChoice.Back, Keys(InputControl.Escape, InputControl.Enter));

        var unsaved = new AutosavePrompt(offer, hasLastSave: false, null);
        Require(unsaved, AutosaveChoice.None, Keys(InputControl.Down));
        RequireMenu(unsaved, "> Continue autosave", "never saved by hand");
        Require(unsaved, AutosaveChoice.Autosave, Keys(InputControl.Enter));

        var unreadable = new AutosavePrompt(new(null, null, true, []), hasLastSave: true, null);
        RequireMenu(unreadable, "Autosave unavailable", "> Read the autosave again\nContinue last save\n", "Its files stay");
        Require(unreadable, AutosaveChoice.Retry, Keys(InputControl.Enter));
        Require(unreadable, AutosaveChoice.None, Keys(InputControl.Down));
        Require(unreadable, AutosaveChoice.LastSave, Keys(InputControl.Enter));

        RequireMenu(new AutosavePrompt(offer, hasLastSave: true, null, damaged: true), "Last save damaged",
            "> Continue autosave in a new world", "\nOpen last save read-only\n", "damaged files are kept");

        static void Require(AutosavePrompt prompt, AutosaveChoice expected, InputSnapshot input)
        {
            if (prompt.Handle(input) is var actual && actual != expected)
                throw new InvalidOperationException($"The autosave prompt returned {actual} instead of {expected}.");
        }

        static void RequireMenu(AutosavePrompt prompt, params string[] parts)
        {
            foreach (var part in parts)
                if (!prompt.Menu.Contains(part, StringComparison.Ordinal))
                    throw new InvalidOperationException($"The autosave prompt does not show '{part}'.");
        }
    }

    private static void VerifySkyEffectsMode()
    {
        foreach (var night in Enum.GetValues<NightSkyEffect>())
        foreach (var clouds in Enum.GetValues<CloudEffect>())
        foreach (var fog in new[] { false, true })
        foreach (var hills in new[] { false, true })
        foreach (var rain in new[] { false, true })
        foreach (var shadows in new[] { false, true })
        foreach (var test in new[] { false, true })
        {
            var effects = new SkyEffects(night, clouds, fog, hills, rain, shadows);
            var (options, reason) = SkyEffectsMode.Select(effects, true, false, false, test);
            if (!effects.Any)
            {
                Require(options is null && reason is null, "Without a choice, a world must keep its ordinary renderer.");
                continue;
            }
            options!.RequireHostMode(test);
            // The options must not reach the clock, camera, walking or edits.
            Require(reason is null && SkyEffectsMode.FromOptions(options) == effects.Shown &&
                options with { PreviewActivity = null, PreviewClouds = false, PreviewCloudShapeOnly = false, PreviewCloudLayers = false,
                    PreviewGroundFog = false, PreviewDistantTerrain = false, PreviewRain = false, PreviewPropShadows = false } == new VolumeAuroraOptions(FreeTestWorld: test),
                $"{effects} did not select exactly its own options.");
        }

        var chosen = new SkyEffects(NightSkyEffect.Aurora, CloudEffect.Layers, true, true, true, true);
        Require(SkyEffectsMode.Select(chosen, false, false, false, false) == (null, SkyEffectsMode.OtherWorld) &&
            SkyEffectsMode.Select(chosen, true, true, false, false) == (null, SkyEffectsMode.Import) &&
            SkyEffectsMode.Select(chosen, true, false, true, false) == (null, SkyEffectsMode.TestMode),
            "Worlds without sky effects must open unchanged and name the reason.");

        var all = SkyEffectsMode.ToOptions(chosen, false);
        const string Names = "stars and aurora, cloud layers, ground fog, distant hills, tree and rock shadows, rain";
        Require(Status(null, null) == "Active now: none" && Status(null, null, SkyEffectsMode.OtherWorld) == $"Not active: {SkyEffectsMode.OtherWorld}" &&
            Status(all, D3D12OpticalStatus.ReadyRasterForeground) == $"Active now: {Names}" &&
            Status(all, null) == $"Chosen: {Names}. Waiting for the renderer" &&
            Status(all, D3D12OpticalStatus.ReadyRasterForeground, sceneColor: false).Contains("Cloud layers and rain are not drawn", StringComparison.Ordinal) &&
            Status(all, D3D12OpticalStatus.ReadyRasterForeground, skyEnabled: false).StartsWith("Active now: distant hills, tree and rock shadows.", StringComparison.Ordinal),
            "The menu must name the effects of the running world.");
        foreach (var status in Enum.GetValues<D3D12OpticalStatus>())
            if (status is not (D3D12OpticalStatus.ReadyRasterForeground or D3D12OpticalStatus.ReadyRasterSky or D3D12OpticalStatus.Disabled))
                Require(Status(all, status) == $"Chosen: {Names}. Clouds, aurora and fog are not drawn: Budget",
                    $"The menu must not call {status} active.");
        Require(Status(SkyEffectsMode.ToOptions(new(NightSkyEffect.Stars), false), null) == "Active now: stars",
            "Stars do not wait for the optical pass.");

        static string Status(VolumeAuroraOptions? options, D3D12OpticalStatus? status, string? reason = null,
            bool skyEnabled = true, bool sceneColor = true) =>
            SkyEffectsMode.Describe(options, reason, skyEnabled, sceneColor, status, "Budget");
    }

    private static void VerifyGlobeSky()
    {
        foreach (var night in Enum.GetValues<NightSkyEffect>())
        foreach (var clouds in Enum.GetValues<CloudEffect>())
        foreach (var fog in new[] { false, true })
        {
            var effects = new SkyEffects(night, clouds, fog);
            if (!effects.Any) continue;
            var options = SkyEffectsMode.ToOptions(effects, false);
            var draws = night == NightSkyEffect.Aurora || clouds != CloudEffect.Off || fog;
            Require(options.UsesForegroundOptics == options.RequiresForegroundOptics &&
                (options with { GlobeSky = true }).UsesForegroundOptics == draws,
                $"{effects} must be drawn over the globe in flight exactly when it has clouds, aurora or fog.");
        }

        // The ground keeps the pass for sky pixels. Over the globe aurora alone changes the pass only while it emits.
        var aurora = SkyEffectsMode.ToOptions(new(NightSkyEffect.Aurora), false) with { GlobeSky = true };
        var layer = new CloudProfile(CloudShape.Stratus, 42, 0, 82, 40, 74, Vector3.Zero, 1, new(.2f), Vector3.Zero);
        var (day, dark) = (0, 0);
        foreach (var hour in new ulong[] { 0, 9_000, 18_000, 27_000 })
        {
            var sky = VolumeAuroraProfile.Apply(ReferenceSky.Create(new PlanetVector(16, 4137, 16), Vector3.UnitZ,
                Vector3.UnitY, 1, 42, hour, 0, 0), 42, hour, 0, aurora);
            var active = sky.Aurora!.Value.Activity > 0;
            if (active) dark++; else day++;
            Require(sky.Optical is { VolumeForeground: false, ClearDepthIsSky: false } && Foreground(sky) == active &&
                Foreground(sky with { Clouds = layer }) &&
                VolumeAuroraProfile.OverGlobe(sky, aurora with { GlobeSky = false }) == sky,
                $"Clouds and active aurora must change the pass over the globe only, tick {hour}.");
        }
        Require(day > 0 && dark > 0, "The hours must cover day and night.");

        // The single layer is reduced on the ground only. Cloud layers keep their level, also with ground fog.
        foreach (var clouds in new[] { CloudEffect.Low, CloudEffect.High, CloudEffect.Layers })
        foreach (var fog in new[] { false, true })
        foreach (var globe in new[] { false, true })
        {
            var options = SkyEffectsMode.ToOptions(new(Clouds: clouds, GroundFog: fog), false) with { GlobeSky = globe };
            var sky = VolumeAuroraProfile.Apply(ReferenceSky.Create(new PlanetVector(16, 4137, 16), Vector3.UnitZ,
                Vector3.UnitY, 1, 42, 9_000, 0, 0), 42, 9_000, 0, options);
            var layers = clouds == CloudEffect.Layers;
            Require(sky.Optical!.Value.Quality ==
                    (layers ? RenderOpticalQuality.TemporalCloudLayers : RenderOpticalQuality.ReducedClouds) &&
                VolumeAuroraProfile.OverGlobe(sky, options).Optical!.Value.Quality ==
                    (layers ? RenderOpticalQuality.TemporalCloudLayers : RenderOpticalQuality.FullResolution128),
                $"{clouds} must be reduced on the ground and at full resolution over the globe.");
        }

        bool Foreground(RenderSky sky)
        {
            var optical = VolumeAuroraProfile.OverGlobe(sky, aurora).Optical!.Value;
            Require(optical.VolumeForeground == optical.ClearDepthIsSky, "Over the globe clear depth is sky.");
            return optical.VolumeForeground;
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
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
