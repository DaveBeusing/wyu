using Groundwork.Core;
using Groundwork.Voxels;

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
            var hasUnsavedProgress = save is not null || slot?.HasPendingWrite == true ||
                slot?.Checkpoint?.Tick != _tick;
            var action = session.Menu.Handle(input, hasUnsavedProgress, save is not null, session.LeaveAfterSave);
            switch (action)
            {
                case SessionMenuAction.Resume:
                    session.Status = null;
                    if (overlay is not null)
                        overlay.Menu = null;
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
                    return true;
                case SessionMenuAction.CancelPendingLeave:
                    session.LeaveAfterSave = false;
                    break;
            }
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
                return true;
        }
        if (overlay is not null && session.Menu.IsOpen)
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

    private ExplorationSessionMenu OpenSessionMenu(Func<string> controls, CancellationToken token) =>
        new(new SessionMenu(new SettingsTarget(() => AudioSettings, ApplySettings,
            AudioSettingsStore is { } store ? store.Publish : null, skyStatus: ReadSkyEffectsStatus), controls), token);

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

    private sealed class ExplorationSessionMenu(SessionMenu menu, CancellationToken token) : IAsyncDisposable
    {
        internal SessionMenu Menu { get; } = menu;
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
