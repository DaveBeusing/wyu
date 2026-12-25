using Groundwork.Core;
using Groundwork.Persistence;
using Groundwork.Platform.Windows;
using static WorldsYetUnseen.Client.PrototypeMenu;

namespace WorldsYetUnseen.Client;

internal sealed class AlphaStartMenu(WindowsHostModule window, Func<int, Task<PrototypeSave>> loadMission, AlphaSettingsStore store,
    AlphaOverlay overlay, AlphaPerformance performance, Func<int, DateTimeOffset?> missionSavedAt)
{
    private static readonly string[] Guidance =
    [
        "Move with WASD. Look and aim with the mouse.",
        "Follow the objective marker. Aim at orange stone and press E to mine.",
        "Follow the build marker. Aim at the marked pad and press E to build and activate.",
        "Esc opens Pause. Select Save to keep progress. Continue resumes it from this menu."
    ];

    private string? _notice;
    internal AlphaSettings Settings { get; private set; } = AlphaSettings.Defaults;
    internal bool FreeTestWorldRequested { get; private set; }
    internal PrototypeSave? MissionSave { get; private set; }
    internal int TestMissionSetup { get; private set; }
    internal bool NewWorldRequested { get; private set; }

    internal async Task<bool> ChooseAsync(CancellationToken cancellationToken)
    {
        (Settings, _notice) = store.Load();
        if (!AlphaWindowSize.TryApply(Settings.Size) && Settings.SizeIndex != 0)
        {
            Settings = Settings with { SizeIndex = 0 };
            _notice = "Saved window size does not fit this display";
            AlphaWindowSize.TryApply(Settings.Size);
        }

        var continueLabel = "Continue" + (missionSavedAt(0) is { } saved ? $" · {SaveTime.Format(saved)}" : "");
        var selected = 0;
        var visible = true;
        while (IsOpen)
        {
            overlay.Menu = visible
                ? $"WYU | {Option(0, "Start test mission", MissionSave is null || CanStart())} | {Option(1, continueLabel, MissionSave is null || MissionSave.Checkpoint is not null)} | " +
                  $"{Option(2, "Settings")} | {Option(3, "Controls")} | {Option(4, "New World")} | {Option(5, "Free Test World")} | {Option(6, "Exit")} | {_notice ?? SlotStatus()} | Arrows / Enter"
                : null;
            var input = await ReadAsync(cancellationToken).ConfigureAwait(false);
            if (Pressed(input, InputControl.Escape))
            {
                visible = !visible;
                continue;
            }
            if (!visible)
                continue;
            selected = Navigate(input, selected, 7);
            if (!Pressed(input, InputControl.Enter))
                continue;

            switch (selected)
            {
                case 0:
                case 1:
                    MissionSave ??= await loadMission(0).ConfigureAwait(false);
                    if (selected == 1 && MissionSave.Checkpoint is not null)
                        return true;
                    if (selected == 0 && CanStart())
                    {
                        await ShowGuidanceAsync(cancellationToken).ConfigureAwait(false);
                        return IsOpen;
                    }
                    _notice = SlotStatus();
                    break;
                case 2:
                    await EditSettingsAsync(cancellationToken).ConfigureAwait(false);
                    break;
                case 3:
                    await ShowGuidanceAsync(cancellationToken).ConfigureAwait(false);
                    break;
                case 4:
                    NewWorldRequested = true;
                    return false;
                case 5:
                    var choice = await ChooseTestModeAsync(cancellationToken).ConfigureAwait(false);
                    if (choice == 0)
                    {
                        FreeTestWorldRequested = true;
                        return false;
                    }
                    if (choice > 0)
                    {
                        MissionSave = await loadMission(choice).ConfigureAwait(false);
                        if (CanStart() || MissionSave.Checkpoint is not null)
                        {
                            TestMissionSetup = choice;
                            return true;
                        }
                        _notice = SlotStatus();
                        MissionSave = null;
                    }
                    break;
                case 6:
                    return false;
            }
        }
        return false;

        string Option(int index, string label, bool enabled = true) =>
            $"{(index == selected ? "> " : "")}{label}{(enabled ? "" : " (unavailable)")}";
        bool CanStart() => MissionSave?.InitialLoad.Status == SaveSlotStatus.Empty;

        string SlotStatus() => MissionSave is not { } save ? "Select a mode" :
            CanStart() ? "Empty slot" : save.Checkpoint is { Progress.BeaconOnline: true }
            ? "Rescue signal sent; Continue to flight"
            : save.Checkpoint is not null
            ? save.InitialLoad.Recovery is { } recovery
                ? $"Recovered checkpoint {save.Generation} ({recovery.FileName})"
                : $"Checkpoint {save.Generation}"
            : $"Cannot load slot: {save.InitialLoad.Status}";
    }

    private async Task<int> ChooseTestModeAsync(CancellationToken token)
    {
        var selected = 0;
        var options = new[] { "Planet worlds", "Open isolated rescue mission", "Rescue setup: three stone", "Rescue setup: built beacon", "Rescue setup: ready for flight" };
        // Entry zero opens the planet worlds, which list their own save times.
        var saves = options.Select((_, setup) => setup == 0 ? null : missionSavedAt(setup)).ToArray();
        while (IsOpen)
        {
            overlay.Menu = $"Free Test World\n> {options[selected]}{(saves[selected] is { } saved ? $"\nSaved {SaveTime.Format(saved)}" : "")}\nUp / Down / Enter | Esc to return";
            var input = await ReadAsync(token).ConfigureAwait(false);
            if (Pressed(input, InputControl.Escape))
                break;
            selected = Navigate(input, selected, options.Length);
            if (Pressed(input, InputControl.Enter))
                return selected;
        }
        return -1;
    }

    private bool IsOpen => window.Read().Phase == HostWindowPhase.Open;

    private async Task<InputSnapshot> ReadAsync(CancellationToken cancellationToken)
    {
        await Task.Delay(16, cancellationToken).ConfigureAwait(false);
        var input = window.Capture();
        performance.Handle(input);
        performance.Update(null);
        return input;
    }

    private async Task ShowGuidanceAsync(CancellationToken cancellationToken)
    {
        for (var page = 0; IsOpen && page < Guidance.Length;)
        {
            overlay.Menu = $"WYU | Controls {page + 1}/{Guidance.Length} | {Guidance[page]} | Enter next / Esc skip";
            var input = await ReadAsync(cancellationToken).ConfigureAwait(false);
            if (Pressed(input, InputControl.Escape))
                return;
            if (Pressed(input, InputControl.Enter))
                page++;
        }
    }

    private async Task EditSettingsAsync(CancellationToken cancellationToken)
    {
        var draft = Settings;
        var row = 0;
        string? error = null;
        while (IsOpen)
        {
            var (width, height) = draft.Size;
            string[] labels =
            [
                $"Window {width}x{height}", $"Mouse {draft.Sensitivity}%", $"Invert {(draft.InvertVertical ? "On" : "Off")}",
                $"Master {draft.MasterVolume:P0}", $"Effects {draft.EffectsVolume:P0}",
                $"Environment {draft.EnvironmentVolume:P0}", $"Mute {(draft.Muted ? "On" : "Off")}",
                "Apply", "Cancel", "Reset"
            ];
            labels[row] = "> " + labels[row];
            // Keep the focused value readable at the smallest supported window.
            overlay.Menu = $"Settings {row + 1}/{labels.Length} | {labels[row]} | {error ?? "Up/Down select; Left/Right edit; Enter; Esc cancel"}";
            var input = await ReadAsync(cancellationToken).ConfigureAwait(false);
            if (Pressed(input, InputControl.Escape))
                return;
            row = Navigate(input, row, labels.Length);
            var direction = Pressed(input, InputControl.Left) ? -1 : Pressed(input, InputControl.Right) ? 1 : 0;
            if (direction != 0)
            {
                draft = row switch
                {
                    0 => SelectSize(draft, direction),
                    1 => draft with { Sensitivity = Math.Clamp(draft.Sensitivity + 25 * direction, 25, 300) },
                    2 => draft with { InvertVertical = !draft.InvertVertical },
                    3 => draft with { MasterVolume = Math.Clamp(draft.MasterVolume + direction * 0.1f, 0, 1) },
                    4 => draft with { EffectsVolume = Math.Clamp(draft.EffectsVolume + direction * 0.1f, 0, 1) },
                    5 => draft with { EnvironmentVolume = Math.Clamp(draft.EnvironmentVolume + direction * 0.1f, 0, 1) },
                    6 => draft with { Muted = !draft.Muted },
                    _ => draft
                };
            }
            if (!Pressed(input, InputControl.Enter))
                continue;
            if (row == 8)
                return;
            if (row == 9)
            {
                draft = AlphaSettings.Defaults;
                error = null;
            }
            if (row == 7 && TryApply(draft, out error))
                return;
        }
    }

    private bool TryApply(AlphaSettings draft, out string? error)
    {
        var resize = draft.SizeIndex != Settings.SizeIndex;
        if (resize && !AlphaWindowSize.TryApply(draft.Size))
        {
            error = "Resize rejected; previous settings kept";
            return false;
        }
        try
        {
            store.Publish(draft);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            error = resize && !AlphaWindowSize.TryApply(Settings.Size)
                ? "Save failed; previous window size could not be restored" : "Settings could not be saved";
            return false;
        }
        Settings = draft;
        _notice = "Settings saved";
        error = null;
        return true;
    }

    private static AlphaSettings SelectSize(AlphaSettings settings, int direction)
    {
        for (var index = settings.SizeIndex + direction; index >= 0 && index < AlphaSettings.SizeCount; index += direction)
        {
            var candidate = settings with { SizeIndex = index };
            if (AlphaWindowSize.Fits(candidate.Size))
                return candidate;
        }
        return settings;
    }

    private static int Navigate(InputSnapshot input, int selected, int count) =>
        Pressed(input, InputControl.Up) ? (selected + count - 1) % count
        : Pressed(input, InputControl.Down) ? (selected + 1) % count : selected;
}
