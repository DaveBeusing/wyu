using Groundwork.Core;
using Groundwork.Persistence;
using Groundwork.Rendering.D3D12;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using WorldsYetUnseen.Interface;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    private bool _quitAfterSave;
    private ManualSaveAttempt? _lastManualSave;
    private ReferenceTerrainMaterial _material = ReferenceTerrainMaterial.Basalt;
    private readonly HudNotices _notices = new();
    private OrePreview? _oreConfirmation;
    private long _oreConfirmUntil;
    private const string TerrainClosedNotice = "The terrain session is closed. Return to the menu and reopen this world.";
    private const string TerrainClosedSaveNotice =
        "Save unavailable. The terrain session is closed.\nSelect Leave in the session menu to exit without saving.";
    // Proofs close the coordinator at a named point of an otherwise ordinary edit.
    private Action<TerrainEditStage>? _editStageForProof;

    private string? CurrentNotice => _notices.Latest(Environment.TickCount64)?.Text;

    /// <param name="step">What the player can do next, if it is not the last sentence of a warning or an error.</param>
    private void Notice(string message, HudTopic topic = HudTopic.General, HudSeverity severity = HudSeverity.Hint, string? step = null)
    {
        // Repeated holds neither queue another notice nor extend the newest one. Restore it after a loading overlay.
        _notices.Raise(message, topic, severity, Environment.TickCount64, step);
        if (overlay is not null)
            overlay.Menu = message;
    }

    private string ReadSaveStatus()
    {
        var mode = slot switch
        {
            null => "Save unavailable (no slot)",
            { ReadOnly: true } => "Save slot read-only",
            { NeedsInventoryImport: true } => "Save slot needs import",
            _ => "Save slot writable",
        };
        var generation = slot?.Checkpoint?.Generation is { } current
            ? FormattableString.Invariant($"Slot generation {current}") : "No committed generation";
        var pending = slot?.HasPendingWrite == true ? $"Write pending · {Keys.Name(GameKey.Save)}/{Keys.Name(GameKey.SaveAndLeave)} retry" : "No pending write";
        var summary = $"{mode}\n{generation}\n{pending}";
        if (_lastManualSave is not { } last)
            return $"{summary}\nNo manual save attempt yet.";

        var retry = last.Retry ? " retry" : "";
        var result = last.Status switch
        {
            VolumeSlotStatus.Committed or VolumeSlotStatus.AlreadyCommitted when last.Generation is null => "No checkpoint confirmed",
            VolumeSlotStatus.AlreadyCommitted => "Already committed",
            VolumeSlotStatus.Empty => "No save slot",
            VolumeSlotStatus.ReadOnlyRecovery => slot is null ? "No save slot" : "Read-only recovery",
            VolumeSlotStatus.InvalidCheckpoint => "Invalid checkpoint",
            VolumeSlotStatus.StorageError => "Storage error",
            _ => last.Status.ToString(),
        };
        summary += $"\nLast {last.Command}{retry}\nResult: {result}";
        return last.Generation is { } saved
            ? FormattableString.Invariant($"{summary}\nSaved generation {saved}") : summary;
    }

    private async Task<bool> HandleWorldCommandsAsync(VolumeStreamingCoordinator terrain, D3D12Renderer renderer,
        PlanetWalkState state, InputSnapshot input, CancellationToken token)
    {
        if (cave is null && Keys.Pressed(input, GameKey.FirstMaterial))
        {
            _material = ReferenceTerrainMaterial.Basalt;
            Notice("Material: basalt", HudTopic.Terrain);
        }
        if (cave is null && Keys.Pressed(input, GameKey.SecondMaterial))
        {
            _material = ReferenceTerrainMaterial.OchreStone;
            Notice("Material: ochre stone", HudTopic.Terrain);
        }
        if (!_constructionOpen && Keys.Pressed(input, GameKey.Scan))
        {
            var scan = ScanTerrain(terrain, state);
            Notice(scan, HudTopic.Scan, scan == TerrainClosedNotice ? HudSeverity.Error :
                scan.StartsWith("Scanner:", StringComparison.Ordinal) ? HudSeverity.Hint : HudSeverity.Warning);
        }
        if (!_constructionOpen && Keys.Pressed(input, GameKey.HoleSize))
            Notice(SwitchHoleSize(), HudTopic.Terrain, ReadInventory()?.Items.HasDigModule == true ? HudSeverity.Hint : HudSeverity.Warning);
        var saveAndQuit = Keys.Pressed(input, GameKey.SaveAndLeave);
        if (saveAndQuit || Keys.Pressed(input, GameKey.Save))
        {
            var completion = await RequestManualSaveAsync(terrain, token).ConfigureAwait(false);
            _quitAfterSave = saveAndQuit && completion.CanLeave;
            var notice = ManualSaveNotice(completion, Keys.Name(saveAndQuit ? GameKey.SaveAndLeave : GameKey.Save));
            // A failure names the next step in its own line.
            Notice(notice, HudTopic.Save, SaveSeverity(completion), notice.Contains('\n') ? null : HudNotices.NoStep);
            return true;
        }

        var add = Keys.Pressed(input, GameKey.Fill);
        if (!add && !Keys.Pressed(input, GameKey.Dig))
            return false;
        if (slot is null || slot.ReadOnly)
        {
            Notice("This recovered world is read-only.", HudTopic.Terrain, HudSeverity.Warning);
            return true;
        }
        var operation = add ? VolumeBrushOperation.Add : VolumeBrushOperation.Remove;
        var target = AimTerrainEdit(terrain, state, operation);
        if (target.Status != TerrainEditAimStatus.Target)
        {
            Notice(TerrainAimNotice(target), HudTopic.Terrain, target.Status is TerrainEditAimStatus.Closed or TerrainEditAimStatus.InvalidQuery
                ? HudSeverity.Error : HudSeverity.Warning, target.Status == TerrainEditAimStatus.QueryRejected ? HudNotices.NoStep : null);
            return true;
        }
        var center = target.Center;

        if (add && (BuriedHold(center) ?? FillHold(terrain, center)) is { } hold)
        {
            Notice(hold, HudTopic.Terrain, hold == TerrainClosedNotice ? HudSeverity.Error : HudSeverity.Warning);
            return true;
        }

        OrePreview? approval = null;
        if (!add && HasOre && ReadInventory() is { } inventory &&
            // The points of a hole touch one more cell than points on each axis.
            InventoryOperations.Acquire(inventory.Items, new MinedDeposits(EditCells(target.HalfWidth), HasCoal ? EditCells(target.HalfWidth) : 0).Amounts).Status != InventoryChangeStatus.Applied)
        {
            using var lease = terrain.TryRead();
            if (lease is null || lease.Info != _published || !InventoryOrePreview.TryCount(lease, Field, center, out var deposits, target.HalfWidth))
            {
                if (terrain.Statistics.Stopped)
                    Notice(TerrainClosedNotice, HudTopic.Terrain, HudSeverity.Error);
                else
                    Notice("Mining held. Wait for confirmed terrain coverage.", HudTopic.Terrain, HudSeverity.Warning);
                return true;
            }
            if (!deposits.IsEmpty)
            {
                var preview = InventoryOperations.Acquire(inventory.Items, deposits.Amounts);
                if (preview is { Status: InventoryChangeStatus.OverloadConfirmation, ProjectedLoad: { } projected })
                {
                    var confirmation = new OrePreview(center, target.HalfWidth, _published.TerrainRevision, inventory.Items.Revision, deposits);
                    if (_oreConfirmation != confirmation || Environment.TickCount64 >= _oreConfirmUntil)
                    {
                        _oreConfirmation = confirmation;
                        _oreConfirmUntil = Environment.TickCount64 + 4500;
                        Notice($"Mining would overload you\n{InventoryLoadText(projected)}\nE again at this spot to confirm", HudTopic.Terrain, HudSeverity.Warning);
                        return true;
                    }
                    approval = confirmation;
                }
                else if (preview.Status != InventoryChangeStatus.Applied)
                {
                    Notice($"Mining blocked. Terrain retained.\n{PackText.Result(preview, InventoryAction.Transfer)}{SmallHoleAdvice(target.HalfWidth)}", HudTopic.Terrain, HudSeverity.Warning,
                        SmallHoleAdvice(target.HalfWidth).TrimStart());
                    return true;
                }
            }
        }
        _oreConfirmation = null;
        await ApplyTerrainEditAsync(terrain, renderer, state, target, operation, approval, token).ConfigureAwait(false);
        return true;
    }

    private async Task<TerrainPublicationOutcome> ApplyTerrainEditAsync(VolumeStreamingCoordinator terrain,
        D3D12Renderer renderer, PlanetWalkState state, TerrainEditAim target, VolumeBrushOperation operation,
        OrePreview? approval, CancellationToken token)
    {
        var (beforeOre, beforeCoal) = (CaveOre, CarriedCoal);
        var beforeRevision = ReadInventory()?.Items.Revision ?? 0;
        var result = await EditAsync(terrain, renderer, state, Corner(target.Center, -target.HalfWidth), Corner(target.Center, target.HalfWidth), operation,
            cave is null ? (ushort)_material : CavePlanet.ShallowRock, token, approvedOre: approval,
            expectedRevision: target.Revision).ConfigureAwait(false);
        diagnostics?.Write(result == TerrainPublicationOutcome.Presented ? "edit" : "edit-held",
            $"operation={operation} revision={_published.TerrainRevision} outcome={result}");
        ObserveTerrainEditAudio(result, operation, target.Center);
        var acquired = CaveOre - beforeOre;
        Notice(TerrainEditNotice(result, _published.TerrainRevision, acquired, CaveOre) +
            (result == TerrainPublicationOutcome.EditLimit ? SmallHoleAdvice(target.HalfWidth) : "") +
            (CarriedCoal > beforeCoal ? FormattableString.Invariant($"\nCoal +{CarriedCoal - beforeCoal} | Inventory {CarriedCoal}") : "") +
            (result == TerrainPublicationOutcome.Presented && ReadInventory() is { FreeGround: false } moved
                ? GroundNotice(moved.GroundSince(beforeRevision), moved.Items.Count(InventoryItem.Stone)) : ""), HudTopic.Terrain, EditSeverity(result),
            result switch
            {
                TerrainPublicationOutcome.EditLimit => SmallHoleAdvice(target.HalfWidth).TrimStart(),
                TerrainPublicationOutcome.Rejected => HudNotices.NoStep,
                _ => null,
            });
        return result;
    }

    private static HudSeverity EditSeverity(TerrainPublicationOutcome result) => result switch
    {
        TerrainPublicationOutcome.Presented => HudSeverity.Hint,
        TerrainPublicationOutcome.Closed or TerrainPublicationOutcome.WorkRejected or TerrainPublicationOutcome.InvalidRegion => HudSeverity.Error,
        _ => HudSeverity.Warning,
    };

    /// <summary>What a fill would bury, or null. Nobody could open a chest or bundle in the ground.</summary>
    private string? BuriedHold(LatticeCoordinate center)
    {
        if (ReadInventory() is not { } world)
            return null;
        var box = ConstructionCollision.TerrainEditBox(center, Descriptor.CellSizeMeters);
        if (!world.Construction.Blocks.IsEmpty && Collision(world.Construction).Intersects(box))
            return "Terrain fill is blocked by a construction footprint.";
        foreach (var owner in world.Items.Containers)
            if (ConstructionCollision.Intersects(box, InventoryDropSite.ContainerBody(owner.Position)))
                return $"Terrain fill is blocked by a {(owner.Kind == InventoryContainerKind.Chest ? "chest" : "bundle")}.";
        return null;
    }

    /// <summary>The reason why the player cannot pay for a fill, or null.</summary>
    private string? FillHold(VolumeStreamingCoordinator terrain, LatticeCoordinate center)
    {
        if (ReadInventory() is not { FreeGround: false } supply)
            return null;
        using var lease = terrain.TryRead();
        if (lease is null || lease.Info != _published || !TryCountOpenPoints(lease, center, out var needed))
            return terrain.Statistics.Stopped ? TerrainClosedNotice : "Terrain fill held. Wait for confirmed terrain coverage.";
        var stone = supply.Items.Count(InventoryItem.Stone);
        return needed > stone ? $"Filling here needs {needed} stone. You carry {stone}.\nDig the ground to get stone." : null;
    }

    /// <summary>Counts the points that a fill turns solid. The edit itself counts again and is the authority.</summary>
    private bool TryCountOpenPoints(VolumeStreamingLease lease, LatticeCoordinate center, out int points)
    {
        points = 0;
        for (var x = -1; x <= 1; x++)
        for (var y = -1; y <= 1; y++)
        for (var z = -1; z <= 1; z++)
        {
            if (!lease.TryReadDensity(new(Descriptor.WorldId, Descriptor.PlanetId, new(center.X + x, center.Y + y, center.Z + z)),
                    out var density))
                return false;
            if (density >= 0)
                points++;
        }
        return true;
    }

    private static string GroundNotice(GroundMove ground, int inventory)
    {
        if (ground.Points == 0)
            return "";
        var text = FormattableString.Invariant($"\nStone {ground.Stone:+0;-0;+0} | Inventory {inventory}");
        var lost = -ground.Points - ground.Stone;
        return lost > 0 ? $"{text}\n{lost} stone did not fit and {(lost == 1 ? "is" : "are")} lost." : text;
    }

    private static string TerrainAimNotice(TerrainEditAim target) => target.Status switch
    {
        TerrainEditAimStatus.NoTarget => $"Aim at visible terrain {AimRange(target.HalfWidth)} m away.",
        TerrainEditAimStatus.CoveragePending => "Terrain edit held. Wait for coverage or aim closer, then try again.",
        TerrainEditAimStatus.QueryBudgetExceeded => "Terrain target query reached its work limit. Aim at closer terrain.",
        TerrainEditAimStatus.Closed => TerrainClosedNotice,
        TerrainEditAimStatus.InvalidQuery => "Terrain target query is invalid. Reopen the world from its last checkpoint.",
        _ => "Terrain target query was rejected. No edit was requested.",
    };

    private static string TerrainEditNotice(TerrainPublicationOutcome result, ulong revision, int acquired, int inventory) => result switch
    {
        TerrainPublicationOutcome.Presented when acquired > 0 => $"Ore +{acquired} | Inventory {inventory}",
        TerrainPublicationOutcome.Presented => $"Terrain changed (revision {revision})",
        TerrainPublicationOutcome.Busy => "Terrain editing is busy. Wait for terrain work to finish, then try again.",
        TerrainPublicationOutcome.Stale => "The edit is out of date. Aim again before editing.",
        TerrainPublicationOutcome.Closed => TerrainClosedNotice,
        TerrainPublicationOutcome.InvalidRequest => "Terrain edit request is invalid. Aim at nearby terrain before editing.",
        TerrainPublicationOutcome.WorkRejected => "Terrain work did not complete. No edit was confirmed.\nOpen the session menu before continuing.",
        TerrainPublicationOutcome.EditLimit => "This world cannot hold more terrain changes. The terrain was kept.\nPlaces you already changed can still be edited.",
        TerrainPublicationOutcome.InvalidRegion => "Terrain data could not be staged. No edit was confirmed.\nReopen the world from its last checkpoint.",
        // The usual reason is new ground that would touch the player. The world is intact, so nobody needs to reopen it.
        TerrainPublicationOutcome.PublicationRejected => "The terrain was kept. New ground must not touch you.\nStep back and aim again.",
        _ => "Terrain edit rejected. The terrain was kept.",
    };

    private TerrainEditAim AimTerrainEdit(VolumeStreamingCoordinator terrain, PlanetWalkState state, VolumeBrushOperation operation)
    {
        // Filling keeps the small size. It costs one stone for each point.
        var halfWidth = operation == VolumeBrushOperation.Remove ? DigHalfWidth : TerrainDigging.HalfWidth;
        var hit = TraceTerrainAim(terrain, state, out var status, out var revision);
        if (status == VolumeQueryStatus.CoverageUnavailable)
            // A closed coordinator refuses every read. Waiting for coverage cannot help there.
            return new(terrain.Statistics.Stopped ? TerrainEditAimStatus.Closed : TerrainEditAimStatus.CoveragePending, QueryStatus: status);
        if (status == VolumeQueryStatus.Clear)
            return new(TerrainEditAimStatus.NoTarget, QueryStatus: status, HalfWidth: halfWidth);
        if (status == VolumeQueryStatus.BudgetExceeded)
            return new(TerrainEditAimStatus.QueryBudgetExceeded, QueryStatus: status);
        if (status == VolumeQueryStatus.Invalid)
            return new(TerrainEditAimStatus.InvalidQuery, QueryStatus: status);
        if (hit is not { } first)
            return new(TerrainEditAimStatus.QueryRejected, QueryStatus: status);
        if (first.Distance < TerrainDigging.NearestAim(halfWidth))
            return new(TerrainEditAimStatus.NoTarget, QueryStatus: status, HalfWidth: halfWidth);
        var offset = operation == VolumeBrushOperation.Add ? 0.75 : -0.75;
        var center = Descriptor.SampleAt(new PlanetVector(first.Position.X + offset * first.Normal.X,
            first.Position.Y + offset * first.Normal.Y, first.Position.Z + offset * first.Normal.Z)).Vertex;
        return new(TerrainEditAimStatus.Target, center, first.Material, revision, status, halfWidth);
    }

    private VolumeRayHit? TraceTerrainAim(VolumeStreamingCoordinator terrain, PlanetWalkState state,
        out VolumeQueryStatus status, out ulong revision)
    {
        using var lease = terrain.TryRead();
        if (lease is null || lease.Info != _published || terrain.Statistics.MovementHeld)
        {
            status = VolumeQueryStatus.CoverageUnavailable;
            revision = 0;
            return null;
        }

        Span<VolumeRayHit> hits = stackalloc VolumeRayHit[8];
        var hit = RaycastTerrainEdit(lease, Camera(terrain.View, state.Position, state.Heading), hits);
        status = hit.Status;
        revision = lease.Info.TerrainRevision;
        return status == VolumeQueryStatus.Contact && hit.Count > 0 ? hits[0] : null;
    }

    private static VolumeRayResult RaycastTerrainEdit(VolumeStreamingLease lease, VolumeCamera camera, Span<VolumeRayHit> hits)
    {
        var start = camera.Position;
        var end = new PlanetVector(start.X + camera.Forward.X * 10, start.Y + camera.Forward.Y * 10,
            start.Z + camera.Forward.Z * 10);
        return lease.Raycast(start, end, hits);
    }

    private Task<TerrainPublicationOutcome> EditAsync(VolumeStreamingCoordinator terrain, D3D12Renderer renderer, PlanetWalkState state,
        LatticeCoordinate center, VolumeBrushOperation operation, ushort material, CancellationToken token,
        R09EarlyPrebuild? earlyPrebuild = null, OrePreview? approvedOre = null, ulong? expectedRevision = null, long? operationStarted = null) =>
        EditAsync(terrain, renderer, state, Corner(center, -TerrainDigging.HalfWidth), Corner(center, TerrainDigging.HalfWidth),
            operation, material, token, earlyPrebuild, approvedOre, expectedRevision, operationStarted);

    private async Task<TerrainPublicationOutcome> EditAsync(VolumeStreamingCoordinator terrain, D3D12Renderer renderer, PlanetWalkState state,
        LatticeCoordinate minimum, LatticeCoordinate maximum, VolumeBrushOperation operation, ushort material, CancellationToken token,
        R09EarlyPrebuild? earlyPrebuild = null, OrePreview? approvedOre = null, ulong? expectedRevision = null, long? operationStarted = null)
    {
        var started = operationStarted ?? System.Diagnostics.Stopwatch.GetTimestamp();
        var begin = await BeginAsync(token).ConfigureAwait(false);
        terrain.BeginTick(begin);
        var edit = new VolumeBrushIntent(begin.Tick, 1, expectedRevision ?? _published.TerrainRevision,
            minimum, maximum, operation, operation == VolumeBrushOperation.Add ? material : (ushort)0);
        var admission = terrain.SealEditTick(begin.Tick, Descriptor, [edit]);
        var cut = await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false);
        if (approvedOre is { } selected && admission == VolumeAdmission.Accepted)
        {
            if (ReadInventory() is not { } inventory || inventory.Items.Revision != selected.InventoryRevision ||
                edit.ExpectedRevision != selected.TerrainRevision)
            {
                Finish(cut);
                terrain.RejectEdit(edit.Tick, edit.Id);
                return TerrainPublicationOutcome.Stale;
            }
            if (!CommitInventoryRoot(cut, inventory, inventory with { OreApproval = new(edit, selected.InventoryRevision, selected.Deposits) }, token))
            {
                terrain.RejectEdit(edit.Tick, edit.Id);
                token.ThrowIfCancellationRequested();
                return TerrainPublicationOutcome.Rejected;
            }
        }
        else
            Finish(cut);
        if (admission != VolumeAdmission.Accepted)
            return EditAdmissionOutcome(admission);
        _editStageForProof?.Invoke(TerrainEditStage.Sealed);

        var frame = terrain.View.Frame;
        var outcome = await LoadAsync(terrain, renderer, state.Position, state.Heading, frame, token, edit,
                operationStarted: started, earlyPrebuild: earlyPrebuild).ConfigureAwait(false);
        if (outcome == TerrainPublicationOutcome.Presented)
        {
            if (!terrain.TryReadEdit(edit.Tick, edit.Id, out var status, out var receipt) || status != VolumeEditStatus.Committed ||
                receipt is null || _published.TerrainRevision != edit.ExpectedRevision + 1)
                throw new InvalidOperationException("Terrain presented without a committed edit receipt.");
            return outcome;
        }
        outcome = SettleRejectedEdit(terrain, edit, outcome);
        terrain.RejectEdit(edit.Tick, edit.Id);
        // Closed authority cannot admit recovery work. Other failures retain the
        // existing bounded recovery of the previous committed terrain.
        if (outcome != TerrainPublicationOutcome.Closed)
            await LoadAsync(terrain, renderer, state.Position, state.Heading, frame, token, recovery: true).ConfigureAwait(false);
        return outcome == TerrainPublicationOutcome.WorkRejected && IsEditLimitReached(terrain, OverlayLimit, (int)(maximum.X - minimum.X) / 2)
            ? TerrainPublicationOutcome.EditLimit : outcome;
    }

    /// <summary>Whether a new place can no longer be changed because the world already holds too many changed points.</summary>
    private static bool IsEditLimitReached(VolumeStreamingCoordinator terrain, int limit, int halfWidth = TerrainDigging.HalfWidth)
    {
        using var lease = terrain.TryRead();
        return lease is not null && lease.EditOverlayBytes > 8 + 32 * (limit - TerrainDigging.Points(halfWidth) - EditCells(halfWidth));
    }

    /// <summary>Restores the authoritative reason when closure or staleness surfaced as a later, less specific rejection.</summary>
    private static TerrainPublicationOutcome SettleRejectedEdit(VolumeStreamingCoordinator terrain, in VolumeBrushIntent edit,
        TerrainPublicationOutcome outcome)
    {
        if (outcome == TerrainPublicationOutcome.Closed || terrain.Statistics.Stopped)
            return TerrainPublicationOutcome.Closed;
        return terrain.TryReadEdit(edit.Tick, edit.Id, out var settled, out _) && settled == VolumeEditStatus.Stale
            ? TerrainPublicationOutcome.Stale : outcome;
    }

    /// <summary>
    /// Keeps the terminal notice visible instead of submitting frames that a closed coordinator refuses.
    /// Closing the panels lets Escape reach the session menu, which can still leave.
    /// </summary>
    private bool HoldClosedTerrain(VolumeStreamingCoordinator terrain)
    {
        if (!terrain.Statistics.Stopped)
            return false;
        SuspendAudio();
        _testMenu = false;
        CloseConstruction();
        _pack.Close();
        _waypoints.Close();
        _workbench.Close();
        Notice(TerrainClosedNotice, HudTopic.Terrain, HudSeverity.Error);
        return true;
    }

    private static TerrainPublicationOutcome EditAdmissionOutcome(VolumeAdmission admission) => admission switch
    {
        VolumeAdmission.Backpressure => TerrainPublicationOutcome.Busy,
        VolumeAdmission.Stale => TerrainPublicationOutcome.Stale,
        VolumeAdmission.Closed => TerrainPublicationOutcome.Closed,
        VolumeAdmission.Invalid => TerrainPublicationOutcome.InvalidRequest,
        _ => TerrainPublicationOutcome.Rejected,
    };

    private async Task<ManualSaveCompletion> RequestManualSaveAsync(VolumeStreamingCoordinator terrain, CancellationToken token)
    {
        var settling = slot?.HasPendingWrite == true;
        var result = await SaveAsync(terrain, token).ConfigureAwait(false);
        return new(result, settling, TerrainClosed: result.Status == VolumeSlotStatus.Busy && terrain.Statistics.Stopped);
    }

    private string ManualSaveNotice(ManualSaveCompletion completion, string command, bool sessionMenu = false)
    {
        var result = completion.Result;
        var confirmed = completion.Confirmed;
        _lastManualSave = new(result.Status, confirmed?.Generation, command, completion.Settling);
        diagnostics?.Write(confirmed is not null ? "save" : "save-held",
            $"status={result.Status} generation={result.Checkpoint?.Generation ?? 0} revision={_published.TerrainRevision}");
        if (result.Error is { } error)
            diagnostics?.Write("save-error", $"{error.GetType().Name} 0x{error.HResult:X8} {error.Message}");
        if (confirmed is null)
            return completion.TerrainClosed ? TerrainClosedSaveNotice : SaveFailureNotice(result.Status, sessionMenu, Keys.Name(GameKey.Save));
        if (completion.Settling)
        {
            var next = sessionMenu ? "Select Save to save current progress or Save and Leave to leave after saving."
                : $"{Keys.Name(GameKey.Save)} to save current state · {Keys.Name(GameKey.SaveAndLeave)} to save and leave";
            return $"Previous save confirmed (generation {confirmed.Generation}).\n{next}";
        }
        _autosave?.Restart();
        return $"Saved generation {confirmed.Generation}";
    }

    private static HudSeverity SaveSeverity(ManualSaveCompletion completion) => completion switch
    {
        { Confirmed: not null } => HudSeverity.Hint,
        { TerrainClosed: false, Result.Status: VolumeSlotStatus.Empty or VolumeSlotStatus.ReadOnlyRecovery or VolumeSlotStatus.Busy or
            VolumeSlotStatus.Indeterminate or VolumeSlotStatus.Stale or VolumeSlotStatus.Conflict or VolumeSlotStatus.Canceled } => HudSeverity.Warning,
        _ => HudSeverity.Error,
    };

    private static string SaveFailureNotice(VolumeSlotStatus status, bool sessionMenu, string saveKey) => status switch
    {
        VolumeSlotStatus.Empty => "There is no save slot for this session.",
        VolumeSlotStatus.ReadOnlyRecovery => "This recovered world is read-only.\nSelect Leave in the session menu to exit without saving.",
        VolumeSlotStatus.Incompatible => "This save format is incompatible. The existing files were kept.\nChoose a compatible world to save.",
        VolumeSlotStatus.Busy => "Save busy. Wait for terrain work or close any other session using this save.\n" +
            (sessionMenu ? "Select Save to try again." : $"Press {saveKey} to try again."),
        VolumeSlotStatus.StorageError => "Save failed. Check storage access and free space.\n" +
            (sessionMenu ? "Select Save to retry." : $"Press {saveKey} to retry."),
        VolumeSlotStatus.Indeterminate => "Save could not be confirmed. Wait for storage recovery.\n" +
            (sessionMenu ? "Select Save to verify the pending write." : $"Press {saveKey} to check again."),
        VolumeSlotStatus.Stale or VolumeSlotStatus.Conflict => "The save request is out of date or conflicts with this slot.\nReopen the world from its last checkpoint.",
        VolumeSlotStatus.Corrupt => "Save rejected. This slot has damaged checkpoint data.",
        VolumeSlotStatus.Canceled => "Save canceled.",
        VolumeSlotStatus.InvalidCheckpoint => "Save failed. The current world state could not be saved.",
        _ => "Save failed. No new checkpoint was confirmed.",
    };

    private async Task<VolumeSlotResult> SaveAsync(VolumeStreamingCoordinator terrain, CancellationToken token)
    {
        if (slot is null)
            return new(VolumeSlotStatus.Empty);
        if (slot.ReadOnly)
            return new(VolumeSlotStatus.ReadOnlyRecovery);
        if (slot.HasPendingWrite)
            return await Task.Run(() => slot.Execute(token)).ConfigureAwait(false);
        if (_ports.Committed.Read().Root is not VolumeWorldRoot { Player: not null })
            return new(VolumeSlotStatus.InvalidCheckpoint);

        if (await CaptureCheckpointAsync(terrain, token).ConfigureAwait(false) is not { } cut)
            return new(VolumeSlotStatus.Busy);

        var environmentTick = _environmentTick;
        return await Task.Run(() => slot.Save(cut, environmentTick, token)).ConfigureAwait(false);
    }

    private readonly record struct ManualSaveAttempt(VolumeSlotStatus Status, ulong? Generation, string Command, bool Retry);

    private readonly record struct ManualSaveCompletion(VolumeSlotResult Result, bool Settling, bool TerrainClosed = false)
    {
        internal VolumeCheckpoint? Confirmed => Result.Status is VolumeSlotStatus.Committed or VolumeSlotStatus.AlreadyCommitted
            ? Result.Checkpoint : null;
        internal bool CanLeave => Confirmed is not null && !Settling;
    }

    private enum TerrainEditAimStatus { NoTarget, CoveragePending, QueryRejected, Target, QueryBudgetExceeded, InvalidQuery, Closed }

    private enum TerrainEditStage { Sealed, Generating }

    private readonly record struct TerrainEditAim(TerrainEditAimStatus Status, LatticeCoordinate Center = default,
        ushort Material = 0, ulong Revision = 0, VolumeQueryStatus QueryStatus = VolumeQueryStatus.Invalid,
        int HalfWidth = TerrainDigging.HalfWidth);

    // Keep existing diagnostic values stable; retain only reasons the owning API proves.
    private enum TerrainPublicationOutcome
    {
        Rejected, Presented, Busy, Stale, Closed, InvalidRequest, WorkRejected, InvalidRegion, PublicationRejected, EditLimit
    }

    private readonly record struct OrePreview(LatticeCoordinate Center, int HalfWidth, ulong TerrainRevision, ulong InventoryRevision, MinedDeposits Deposits);
}
