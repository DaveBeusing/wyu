using Groundwork.Core;
using Groundwork.Voxels;
using WorldsYetUnseen.Interface;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    private async Task<bool> HandleSessionMenuAsync(ExplorationSessionMenu session, VolumeStreamingCoordinator terrain,
        InputSnapshot input, bool acceptsInput, CancellationToken token)
    {
        var save = session.Save;
        await ReportAutosaveAsync().ConfigureAwait(false);
        if (acceptsInput)
        {
            var action = session.Screens is { } screens ? HandlePauseScreens(screens, session.Input, input)
                : session.Menu.Handle(input, save is not null || HasUnsavedProgress, save is not null, session.LeaveAfterSave);
            switch (action)
            {
                case SessionMenuAction.Resume:
                    session.Status = null;
                    CloseSessionMenu(session);
                    return false;
                case SessionMenuAction.Save:
                case SessionMenuAction.SaveAndLeave:
                    var hold = SessionSaveHoldReason();
                    if (hold != SessionSaveHold.None)
                    {
                        session.Status = SessionSaveHoldNotice(hold);
                        break;
                    }
                    session.LeaveAfterSave = action == SessionMenuAction.SaveAndLeave;
                    session.Command = session.LeaveAfterSave ? "Save and Leave" : "Save";
                    session.Save = RequestManualSaveAsync(terrain, token);
                    break;
                case SessionMenuAction.Leave:
                    if (session.Screens is not null)
                        CloseSessionMenu(session);
                    return true;
                case SessionMenuAction.CancelPendingLeave:
                    session.LeaveAfterSave = false;
                    break;
            }
        }
        else
        {
            // The release of a held button may never arrive.
            session.Screens?.Handle([], interrupted: true);
        }

        if (save is { IsCompleted: true })
        {
            session.Save = null;
            var completion = await save.ConfigureAwait(false);
            // The paused loop reads no terrain events, and a full journal closes the terrain.
            Drain(terrain);
            session.Status = ManualSaveNotice(completion, session.Command, sessionMenu: true);
            var leave = session.LeaveAfterSave && completion.CanLeave;
            session.LeaveAfterSave = false;
            if (leave)
            {
                if (session.Screens is not null)
                    CloseSessionMenu(session);
                return true;
            }
        }
        if (session.Screens is { IsOpen: true } pages)
        {
            ShowPauseScreens(pages, session);
        }
        else if (overlay is not null && session.Menu.IsOpen)
        {
            var status = session.Save is not null
                ? session.LeaveAfterSave
                    ? "Saving… Esc cancels leaving."
                    : "Saving… The session will stay open."
                : session.Status ?? (slot?.ReadOnly == true
                    ? "This recovered world is read-only. You can leave without saving."
                    : slot?.HasPendingWrite == true
                        ? "Previous save is uncertain. Select Save to check the pending write."
                        : AudioSettings.Autosave ? _autosaveStatus : null);
            overlay.Menu = session.Menu.Caption(status);
        }
        return false;
    }

    private bool HasUnsavedProgress => slot?.HasPendingWrite == true || slot?.Checkpoint?.Tick != _tick;

    private static SessionMenuAction HandlePauseScreens(PauseScreens screens, MenuEvents events, InputSnapshot input)
    {
        // The press that opens the menu does nothing else there.
        var read = events.Read(input);
        if (screens.IsOpen)
            return screens.Handle(read, MenuEvents.IsInterrupted(input));
        if (PrototypeMenu.Pressed(input, InputControl.Escape))
            screens.Open();
        return SessionMenuAction.None;
    }

    private void ShowPauseScreens(PauseScreens screens, ExplorationSessionMenu session)
    {
        var drawn = overlay!.Interface!;
        drawn.Look = screens.Look;
        var page = screens.Show(ReadPauseState(session), drawn.Page);
        if (ReferenceEquals(page, session.Shown))
            return;
        session.Shown = page;
        // The text stays readable for scripts, and it is what the player sees if the interface cannot be drawn.
        overlay.Mirror = MenuView.Read(page);
        drawn.SetMenu(page);
        drawn.Publish();
    }

    private void CloseSessionMenu(ExplorationSessionMenu session)
    {
        session.Shown = null;
        if (overlay is null)
            return;
        overlay.Menu = null;
        if (overlay.Interface is not { } drawn)
            return;
        drawn.Look = AudioSettings.Look;
        drawn.SetMenu(null);
        drawn.Publish();
    }

    private PauseState ReadPauseState(ExplorationSessionMenu session)
    {
        var checkpoint = slot?.Checkpoint;
        // The time of a save is read from its file, so it is not asked for in every frame.
        if (checkpoint is not null && session.Saved?.Generation != checkpoint.Generation)
            session.Saved = (checkpoint.Generation, SaveTime.OfVolume(slot!.Root, slot.Id, checkpoint.Generation) is { } time ? SaveTime.Format(time) : "");
        return new()
        {
            LastSave = checkpoint is null ? "Never saved" : session.Saved?.Time ?? "",
            Unsaved = slot?.HasPendingWrite == true ? "the last save is not confirmed" : !HasUnsavedProgress ? ""
                : checkpoint is null || checkpoint.Tick > _tick ? "everything in this world" : PauseScreens.DescribePlay(_tick - checkpoint.Tick),
            Saving = session.Save is null ? PauseSaving.No : session.LeaveAfterSave ? PauseSaving.Leave : PauseSaving.Stay,
            CannotSave = slot is null ? "There is no save slot for this session." : slot.ReadOnly ? "This recovered world is read-only."
                : SessionSaveHoldNotice(SessionSaveHoldReason()),
            Notice = session.Status ?? (slot?.HasPendingWrite == true ? "The last save is uncertain. Save checks it."
                : AudioSettings.Autosave ? _autosaveStatus ?? "" : ""),
        };
    }

    private ExplorationSessionMenu OpenSessionMenu(Func<string> controls, CancellationToken token)
    {
        var target = new SettingsTarget(() => AudioSettings, ApplySettings,
            AudioSettingsStore is { } store ? store.Publish : null, skyStatus: ReadSkyEffectsStatus);
        return new(new SessionMenu(target, controls), overlay?.Interface is { HasFailed: false } ? new PauseScreens(target, KeyInput.Name) : null, token);
    }

    private void ApplySettings(AlphaSettings value)
    {
        ApplyAudioSettings(value);
        if (mouse is not null)
            mouse.Settings = value;
    }

    // Only keys that act in this world and session.
    private string ExplorationControls()
    {
        var dig = cave is null
            ? $"{Keys.Name(GameKey.Dig)} remove terrain · {Keys.Name(GameKey.Fill)} add terrain | {Keys.Name(GameKey.FirstMaterial)}/{Keys.Name(GameKey.SecondMaterial)} fill material"
            : $"{Keys.Name(GameKey.Dig)} mine · {Keys.Name(GameKey.Fill)} fill | {Keys.Name(GameKey.Climb)} climb out of the cave";
        var flight = cave is null || Connected ? $"{Keys.Name(GameKey.Flight)} flight | " : "";
        var test = freeTestWorld ? $"{Keys.Name(GameKey.TestActions)} test actions · " : "";
        var build = ConstructionRenderer is null ? "" : $" · {Keys.Name(GameKey.Build)} build · {Keys.Name(GameKey.UseDevice)} use a device";
        return $"{Keys.MoveNames()} move · Mouse look | {dig}{HoleHint} | {Keys.Name(GameKey.Scan)} scan · {Keys.Name(GameKey.Inventory)} inventory · " +
            $"{Keys.Name(GameKey.Waypoints)} waypoints{build} | {flight}{Keys.Name(GameKey.Save)} save · {Keys.Name(GameKey.SaveAndLeave)} save and leave | " +
            $"{test}{Keys.Name(GameKey.Diagnostics)} diagnostics · {Keys.Name(GameKey.Console)} console";
    }

    private SessionSaveHold SessionSaveHoldReason()
    {
        if (slot is null || slot.ReadOnly)
            return SessionSaveHold.None;
        var inventory = ReadInventory();
        if (_caveExitWaypoint >= 0 && inventory?.Items.Load.MovementHeld != true)
            return SessionSaveHold.CaveClimb;
        if (inventory?.Construction is { } construction && NeedsConstructionPresentation(construction))
            return SessionSaveHold.ConstructionPresentation;
        return SessionSaveHold.None;
    }

    private static string? SessionSaveHoldNotice(SessionSaveHold hold) => hold switch
    {
        SessionSaveHold.CaveClimb => "Resume and finish the cave climb before saving.",
        SessionSaveHold.ConstructionPresentation => "Resume and wait for the construction view to update before saving.",
        _ => null,
    };

    private enum SessionSaveHold { None, CaveClimb, ConstructionPresentation }

    private sealed class ExplorationSessionMenu(SessionMenu menu, PauseScreens? screens, CancellationToken token) : IAsyncDisposable
    {
        internal SessionMenu Menu { get; } = menu;
        /// <summary>The pages of the new interface, or null while the game shows <see cref="Menu"/>.</summary>
        internal PauseScreens? Screens { get; } = screens;
        internal bool IsOpen => Screens?.IsOpen ?? Menu.IsOpen;
        internal MenuEvents Input { get; } = new();
        internal MenuState? Shown { get; set; }
        internal (ulong Generation, string Time)? Saved { get; set; }
        internal Task<ManualSaveCompletion>? Save { get; set; }
        internal bool LeaveAfterSave { get; set; }
        internal string Command { get; set; } = "Save";
        internal string? Status { get; set; }

        public async ValueTask DisposeAsync()
        {
            // Native window close cancels the stage. Drain any admitted write before the host disposes the slot.
            if (Save is not { } writing)
                return;
            try
            {
                await writing.ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
            }
        }
    }
}
