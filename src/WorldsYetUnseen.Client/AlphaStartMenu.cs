using Groundwork.Core;
using Groundwork.Persistence;
using Groundwork.Platform.Windows;
using static WorldsYetUnseen.Client.MenuInput;

namespace WorldsYetUnseen.Client;

internal sealed class AlphaStartMenu(WindowsHostModule window, Func<int, Task<PrototypeSave>> loadMission, AlphaSettingsStore store,
    AlphaOverlay overlay, AlphaPerformance performance, Func<int, DateTimeOffset?> missionSavedAt)
{
    private string[] Guidance =>
    [
        $"Move with {Settings.KeyMap.MoveNames()}. Look and aim with the mouse.",
        $"Follow the objective marker. Aim at orange stone and press {Settings.KeyMap.Name(GameKey.Dig)} to mine.",
        $"Follow the build marker. Aim at the marked pad and press {Settings.KeyMap.Name(GameKey.Dig)} to build and activate.",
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
        var settings = Settings;
        var opened = AlphaWindow.TryOpen(ref settings);
        if (settings != Settings)
            _notice = "Full screen is not available; using a window";
        Settings = settings;
        if (!opened && Settings.SizeIndex != 0)
        {
            Settings = Settings with { SizeIndex = 0 };
            _notice = "Saved window size does not fit this display";
            AlphaWindow.TryApply(Settings.Window);
        }

        overlay.Look = Settings.Look;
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
            if (TryNavigate(input, ref selected, 7))
                continue;
            if (!ConfirmPressed(input))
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
            if (TryNavigate(input, ref selected, options.Length))
                continue;
            if (ConfirmPressed(input))
                return selected;
        }
        return -1;
    }

    private bool IsOpen => window.Read().Phase == HostWindowPhase.Open;

    private async Task<InputSnapshot> ReadAsync(CancellationToken cancellationToken)
    {
        await Task.Delay(16, cancellationToken).ConfigureAwait(false);
        var input = window.Capture();
        performance.Handle(input, Settings.KeyMap);
        performance.Update(null);
        return input;
    }

    private async Task ShowGuidanceAsync(CancellationToken cancellationToken)
    {
        var guidance = Guidance;
        for (var page = 0; IsOpen && page < guidance.Length;)
        {
            overlay.Menu = $"WYU | Controls {page + 1}/{guidance.Length} | {guidance[page]} | Enter next / Esc skip";
            var input = await ReadAsync(cancellationToken).ConfigureAwait(false);
            if (Pressed(input, InputControl.Escape))
                return;
            if (ConfirmPressed(input))
                page++;
        }
    }

    private async Task EditSettingsAsync(CancellationToken cancellationToken)
    {
        var target = new SettingsTarget(() => Settings, applied =>
        {
            Settings = applied;
            overlay.Look = applied.Look;
        }, store.Publish);
        var editor = new SettingsEditor(target);
        do
        {
            if (!IsOpen)
                return;
            overlay.Menu = editor.Caption;
        } while (editor.Handle(await ReadAsync(cancellationToken).ConfigureAwait(false)));
        if (editor.Applied)
            _notice = target.AppliedNotice;
    }
}
