using System.Security.Cryptography;
using Groundwork.Core;
using Groundwork.Persistence;
using Groundwork.Rendering;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    // Closing the window stops the renderer without a fault. Only that may end the game without an error.
    private static void VerifyRendererClose()
    {
        var running = new RendererSnapshot(RendererLifecycle.Running, RenderSurfaceState.Drawable, 1, 1, 0, 0, 0, 0, null, null, false);
        var fault = new RenderFaultSummary();
        _ = RequireHealthyRenderer(running);
        foreach (var lifecycle in Enum.GetValues<RendererLifecycle>())
        {
            var closed = lifecycle is RendererLifecycle.Stopping or RendererLifecycle.Stopped;
            if (lifecycle != RendererLifecycle.Running && Closes(running with { Lifecycle = lifecycle }) != closed ||
                Closes(running with { Lifecycle = lifecycle, FirstFault = fault }) ||
                closed && Closes(running with { Lifecycle = lifecycle, FirstCleanupFault = fault }))
                throw new InvalidOperationException($"Renderer state {lifecycle} has the wrong reason.");
        }

        var reads = 0;
        if (!GameHost.WindowClosesAsync(() => ++reads < 3 ? HostWindowPhase.Open : HostWindowPhase.Closing).GetAwaiter().GetResult() || reads != 3 ||
            GameHost.WindowClosesAsync(static () => HostWindowPhase.Open, attempts: 2).GetAwaiter().GetResult())
            throw new InvalidOperationException("A closing window was not recognized.");
        foreach (var conditions in Enum.GetValues<SafetyCondition>())
            if (RendererClosedException.ForWorld(conditions, "") is RendererClosedException != conditions.HasFlag(SafetyCondition.TerminalStop))
                throw new InvalidOperationException($"World condition {conditions} has the wrong reason.");
        Console.WriteLine("PASS: a renderer or world that stops with its window ends the game normally; faults and an open window stay errors.");

        static bool Closes(RendererSnapshot state)
        {
            try { _ = RequireHealthyRenderer(state); }
            catch (RendererClosedException) { return true; }
            catch (InvalidOperationException) { return false; }
            throw new InvalidOperationException($"Renderer state {state} was accepted.");
        }
    }

    // These are presentation-contract checks, not synthetic checkpoint authority.
    // The native feedback phase below supplies the real committed checkpoint cases.
    internal static int VerifyActionFeedbackContract()
    {
        VerifyRendererClose();
        var cases = 0;
        foreach (var status in Enum.GetValues<VolumeSlotStatus>().Append((VolumeSlotStatus)int.MaxValue))
        foreach (var settling in new[] { false, true })
        foreach (var sessionMenu in new[] { false, true })
        {
            var completion = new ManualSaveCompletion(new(status), settling);
            if (completion.Confirmed is not null || completion.CanLeave)
                throw new InvalidOperationException($"Unconfirmed {status} allowed save success or leaving.");
            var notice = SaveFailureNotice(status, sessionMenu, "F5");
            if (notice.StartsWith("Saved generation", StringComparison.Ordinal) ||
                notice.StartsWith("Previous save confirmed", StringComparison.Ordinal))
                throw new InvalidOperationException($"Unconfirmed {status} displayed success.");
            var offersRetry = notice.Contains("try again", StringComparison.Ordinal) ||
                notice.Contains("retry", StringComparison.Ordinal) ||
                notice.Contains("check again", StringComparison.Ordinal) ||
                notice.Contains("verify the pending write", StringComparison.Ordinal);
            var retryable = status is VolumeSlotStatus.Busy or VolumeSlotStatus.StorageError or VolumeSlotStatus.Indeterminate;
            if (offersRetry != retryable || notice.Length > 256)
                throw new InvalidOperationException($"Incorrect or unbounded retry guidance for {status}.");
            if (retryable && !(sessionMenu ? notice.Contains("Select Save", StringComparison.Ordinal) :
                notice.Contains("Press F5", StringComparison.Ordinal)))
                throw new InvalidOperationException($"Incorrect command guidance for {status}.");
            cases++;
        }
        if (SaveFailureNotice(VolumeSlotStatus.ReadOnlyRecovery, false, "F5") == SaveFailureNotice(VolumeSlotStatus.Incompatible, false, "F5") ||
            SaveFailureNotice(VolumeSlotStatus.Busy, false, "F5") == SaveFailureNotice(VolumeSlotStatus.Indeterminate, false, "F5") ||
            SaveFailureNotice(VolumeSlotStatus.Stale, false, "F5") == SaveFailureNotice(VolumeSlotStatus.Canceled, false, "F5") ||
            SessionSaveHoldNotice(SessionSaveHold.None) is not null ||
            SessionSaveHoldNotice(SessionSaveHold.CaveClimb) != "Resume and finish the cave climb before saving." ||
            SessionSaveHoldNotice(SessionSaveHold.ConstructionPresentation) != "Resume and wait for the construction view to update before saving.")
            throw new InvalidOperationException("Distinct save reasons lost their presentation contract.");
        (VolumeAdmission Admission, TerrainPublicationOutcome Expected)[] admissionCases =
        [
            (VolumeAdmission.Accepted, TerrainPublicationOutcome.Rejected),
            (VolumeAdmission.Backpressure, TerrainPublicationOutcome.Busy),
            (VolumeAdmission.Stale, TerrainPublicationOutcome.Stale),
            (VolumeAdmission.Closed, TerrainPublicationOutcome.Closed),
            (VolumeAdmission.Invalid, TerrainPublicationOutcome.InvalidRequest),
        ];
        foreach (var (admission, expected) in admissionCases)
            if (EditAdmissionOutcome(admission) != expected)
                throw new InvalidOperationException($"Edit admission {admission} lost its authoritative reason.");
        foreach (var outcome in Enum.GetValues<TerrainPublicationOutcome>())
        {
            var notice = TerrainEditNotice(outcome, 17, 3, 9);
            if (outcome != TerrainPublicationOutcome.Presented &&
                (notice.StartsWith("Terrain changed", StringComparison.Ordinal) || notice.StartsWith("Ore +", StringComparison.Ordinal)))
                throw new InvalidOperationException($"Unconfirmed edit {outcome} displayed success or ore acquisition.");
            if (notice.Length > 256)
                throw new InvalidOperationException($"Edit feedback {outcome} exceeded the bounded notice contract.");
            var retrySameRequest = notice.Contains("try again", StringComparison.Ordinal) || notice.Contains("retry", StringComparison.Ordinal);
            if (retrySameRequest != (outcome == TerrainPublicationOutcome.Busy))
                throw new InvalidOperationException($"Edit feedback {outcome} invented retry guidance.");
            if (outcome == TerrainPublicationOutcome.PublicationRejected &&
                (notice.Contains("Reopen", StringComparison.Ordinal) || !notice.Contains("Step back", StringComparison.Ordinal)))
                throw new InvalidOperationException("A rejected edit must tell the player to step back, not to reopen the world.");
        }
        var budget = new TerrainEditAim(TerrainEditAimStatus.QueryBudgetExceeded, QueryStatus: VolumeQueryStatus.BudgetExceeded);
        var invalid = new TerrainEditAim(TerrainEditAimStatus.InvalidQuery, QueryStatus: VolumeQueryStatus.Invalid);
        if (budget.QueryStatus != VolumeQueryStatus.BudgetExceeded || invalid.QueryStatus != VolumeQueryStatus.Invalid ||
            TerrainAimNotice(budget) != "Terrain target query reached its work limit. Aim at closer terrain." ||
            TerrainAimNotice(invalid) != "Terrain target query is invalid. Reopen the world from its last checkpoint.")
            throw new InvalidOperationException("Target feedback lost its query reason or supplied incorrect recovery guidance.");
        SessionMenuSmoke.Run();
        GameHost.VerifyClosedTerrainFeedback();
        GameHost.VerifyOreScanner();
        GameHost.VerifyWaypointList();
        PowerProof.VerifySaves();
        GameHost.VerifyPowerSupply();
        GameHost.VerifyDeathAndReturn();
        GameHost.VerifyBed();
        GameHost.VerifyOutposts();
        VerifyOutpostWalk();
        GameHost.VerifyHud();
        Console.WriteLine($"PASS: {cases} typed save feedback cases; null checkpoints never confirm or leave; retry guidance is bounded and status-specific.");
        Console.WriteLine("PASS: authoritative edit admission/query reasons and nonconfirming outcomes never report edit success or ore acquisition.");
        Console.WriteLine("PASS: session settings reach window, file and running game together or not at all; Controls lists the session keys.");
        Console.WriteLine("PASS: typed session holds, repeated-input suppression, focus-loss rejection and Escape cancellation of pending leave.");
        return 0;
    }

    private async Task<VolumeSlotResult> VerifyManualSaveFeedbackAsync(VolumeStreamingCoordinator terrain,
        ulong generation, CancellationToken token)
    {
        var completion = await RequestManualSaveAsync(terrain, token).ConfigureAwait(false);
        VerifyConfirmedSaveFeedback(completion, generation, settling: false, "F5");
        return completion.Result;
    }

    private void VerifyConfirmedSaveFeedback(ManualSaveCompletion completion, ulong generation, bool settling, string command)
    {
        if (completion.Confirmed is not { } checkpoint || !ReferenceEquals(checkpoint, slot?.Checkpoint) ||
            checkpoint.Generation != generation || completion.Settling != settling || completion.CanLeave == settling)
            throw new InvalidOperationException("Manual save completion did not match the actual slot checkpoint and leave policy.");
        var notice = ManualSaveNotice(completion, command);
        var expectedPrefix = settling ? $"Previous save confirmed (generation {generation})." : $"Saved generation {generation}";
        if (!notice.StartsWith(expectedPrefix, StringComparison.Ordinal) ||
            _lastManualSave != new ManualSaveAttempt(completion.Result.Status, generation, command, settling))
            throw new InvalidOperationException("Manual save feedback lost its confirmed generation or typed result.");
        Console.WriteLine(FormattableString.Invariant(
            $"PASS: manual save feedback status={completion.Result.Status} generation={generation} tick={checkpoint.Tick} settling={settling} canLeave={completion.CanLeave} operation={checkpoint.Operation.Nonce:N}"));
    }

    private async Task VerifyManualSaveRecoveryFeedbackAsync(VolumeStreamingCoordinator terrain,
        string? fixtureDirectory, CancellationToken token)
    {
        if (fixtureDirectory is null ||
            !File.Exists(Path.Combine(fixtureDirectory, "wyu-volume-smoke.fixture")) ||
            slot is not { ReadOnly: false, HasPendingWrite: false, Checkpoint: { Generation: 2 } original })
            throw new InvalidOperationException("Save feedback needs the isolated, writable generation-two volume fixture.");
        var directory = Path.Combine(Path.GetFullPath(fixtureDirectory), "v2", original.Operation.SlotId.ToString("N"));
        var first = Path.Combine(directory, "volume.a");
        var second = Path.Combine(directory, "volume.b");
        var firstHash = HashMember(first);
        var secondHash = HashMember(second);
        var revision = _published.TerrainRevision;
        var ore = CaveOre;
        ulong pendingTick;

        // The odd next generation targets volume.a. Deny rename, while leaving its
        // bytes readable, exactly as the existing interrupted-save fixture does.
        using (File.Open(first, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            var pending = await RequestManualSaveAsync(terrain, token).ConfigureAwait(false);
            pendingTick = _tick;
            var notice = ManualSaveNotice(pending, "F10");
            if (pending.Result is not { Status: VolumeSlotStatus.Indeterminate, Member: "volume.a" } ||
                pending.Settling || pending.Confirmed is not null || pending.CanLeave || !slot.HasPendingWrite ||
                !ReferenceEquals(slot.Checkpoint, original) || _published.TerrainRevision != revision || CaveOre != ore ||
                HashMember(first) != firstHash || HashMember(second) != secondHash ||
                !notice.StartsWith("Save could not be confirmed.", StringComparison.Ordinal) ||
                _lastManualSave is not { Status: VolumeSlotStatus.Indeterminate, Generation: null })
                throw new InvalidOperationException("An unconfirmed manual save claimed success or changed committed data.", pending.Result.Error);
            Console.WriteLine("PASS: real NTFS manual save is Indeterminate; both committed members, terrain, ore and prior checkpoint retained; CanLeave=false.");
        }

        var settled = await RequestManualSaveAsync(terrain, token).ConfigureAwait(false);
        VerifyConfirmedSaveFeedback(settled, 3, settling: true, "F10");
        var previous = settled.Confirmed!;
        if (slot.HasPendingWrite || previous.Operation.BaseGeneration != original.Generation ||
            previous.Operation.SlotId != original.Operation.SlotId || previous.Tick != pendingTick ||
            previous.Operation.Nonce == original.Operation.Nonce || _published.TerrainRevision != revision || CaveOre != ore)
            throw new InvalidOperationException("Settlement did not confirm the retained manual save operation.");

        var fresh = await RequestManualSaveAsync(terrain, token).ConfigureAwait(false);
        VerifyConfirmedSaveFeedback(fresh, 4, settling: false, "F10");
        if (fresh.Confirmed!.Tick <= previous.Tick || fresh.Confirmed.Operation.BaseGeneration != previous.Generation ||
            fresh.Confirmed.Operation.Nonce == previous.Operation.Nonce || slot.HasPendingWrite)
            throw new InvalidOperationException("The later explicit save did not capture a fresh, separately confirmed request.");

        // The live single-slot notice path must coalesce an identical active reason
        // without extending its display expiry or creating deferred notifications.
        Notice("Save feedback proof notice.");
        var expiry = _notices.Latest(Environment.TickCount64)?.Until;
        Notice(string.Concat("Save feedback proof ", "notice."));
        if (_notices.Latest(Environment.TickCount64)?.Until != expiry || CurrentNotice != "Save feedback proof notice.")
            throw new InvalidOperationException("Repeated identical notices extended the active notice lifetime.");
        Console.WriteLine("PASS: old pending save confirmation cannot leave; later fresh save can leave; repeated notices keep one original expiry.");
    }

    private static string HashMember(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }
}
