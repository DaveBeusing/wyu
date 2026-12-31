using System.Diagnostics;
using Groundwork.Core;
using Groundwork.Persistence;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.LocalEditReusePreviewProof;

namespace WorldsYetUnseen.Client;

// Repeats a play routine with the real world authority, movement, terrain worker, streaming limits and prop sampler.
// There is no renderer, so graphics memory and frame times are not covered.
internal static partial class GameHost
{
    internal static void VerifyEditLimit()
    {
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        Console.WriteLine(RunEditProofWorld(world => VolumeExploration.VerifyEditLimit(world, cancel.Token)));
    }

    internal static void VerifyLongSession(int cycles = VolumeExploration.EnduranceCycles)
    {
        using var cancel = new CancellationTokenSource(TimeSpan.FromMinutes(cycles > VolumeExploration.EnduranceCycles ? 60 : 5));
        var storage = Path.Combine(Path.GetTempPath(), "wyu-endurance-" + Guid.NewGuid().ToString("N"));
        try
        {
            // Checkpoint files need Windows storage. Elsewhere the capture runs without the file.
            using var slot = OperatingSystem.IsWindows()
                ? VolumeWorldSlot.Create(Path.Combine(storage, "v2"), 42, VolumeWorldSlot.WorldProfile.Reference) : null;
            Console.WriteLine(RunEditProofWorld(world => VolumeExploration.VerifyLongSession(world, slot, cycles, cancel.Token),
                initialState: static id => new CaveInventory(id,
                    InventoryOperations.Acquire(InventoryOperations.Equip(InventoryState.Starter, 3).State,
                        [new(InventoryItem.Stone, VolumeExploration.EnduranceStone)]).State)));
        }
        finally
        {
            if (Directory.Exists(storage))
                Directory.Delete(storage, recursive: true);
        }
    }
}

internal sealed partial class VolumeExploration
{
    internal const int EnduranceCycles = 24;
    // One full brush in open air, which the following dig returns.
    internal const int EnduranceStone = 27;

    internal static async Task<string> VerifyLongSession(WorldSafetyPorts world, VolumeWorldSlot? slot, int cycles, CancellationToken token)
    {
        // One cycle stands for ten minutes: 36,000 fixed steps, most of them without a new terrain window.
        const int warmup = 6, stepsPerCycle = 36_000, walkingSteps = 600, flightFrames = 600, menuSaves = 3, longMenuSaves = 140;
        const long memoryAllowance = 4 * 1024 * 1024;
        const int handleAllowance = 32;
        Check(cycles > warmup, "Endurance proof needs cycles after its warm-up.");

        var started = Stopwatch.GetTimestamp();
        var planet = slot?.Planet ?? new ReferencePlanet(new Guid("9b0b8cfe-00e1-42e7-b651-709edf108998"), 42);
        using var exploration = new VolumeExploration(world, planet, null!, null, null, slot, null);
        using var terrain = exploration.CreateTerrain(restore: false);
        var position = planet.FindSpawnCandidates().First();
        var begin = await exploration.PublishPropProofTerrain(terrain, planet, position, exploration.SelectTerrain(position, East), 1, token)
            .ConfigureAwait(false);
        Check(planet.TryConfirmSpawn(terrain, position, out var spawn), "Endurance proof spawn failed.");
        PlanetWalkState state = new(spawn.Foot, East, default);
        // Receipts keep a sample of every placement. Ordinary sessions do not record them.
        var props = ReferenceProps.ForProof(planet, receipts: false);

        var noInput = new InputSnapshot(1, [], [], default, false);
        await using var session = exploration.OpenSessionMenu(static () => "", token);

        var angle = 0d;
        long steps = 0, frames = 0;
        int origins = 0, edits = 0, blocks = 0, saves = 0;
        long memory = 0, peakMemory = 0;
        int handles = 0, peakHandles = 0;
        VolumeResources used = default;
        try
        {
            for (var cycle = 0; cycle < cycles; cycle++)
            {
                for (var step = 0; step < walkingSteps; step++)
                    await WalkAsync().ConfigureAwait(false);
                await ChangeTerrainAsync().ConfigureAwait(false);
                await BuildAsync().ConfigureAwait(false);
                for (var save = 0; save < (cycle == 0 ? longMenuSaves : menuSaves); save++)
                    await SaveOnceAsync().ConfigureAwait(false);
                FlyNear();
                for (var step = walkingSteps; step < stepsPerCycle; step++)
                    await StepAsync(null).ConfigureAwait(false);
                await exploration.DropWalkTerrainAsync().ConfigureAwait(false);

                var statistics = terrain.Statistics;
                Check(statistics is { Stopped: false, Readers: 0, Generations: 1 },
                    $"Cycle {cycle + 1} left {statistics.Readers} readers and {statistics.Generations} terrain generations.");
                var (bytes, open) = Measure();
                if (cycle + 1 == warmup)
                    (memory, handles, used) = (bytes, open, statistics.Used);
                if (cycle + 1 <= warmup)
                    continue;
                peakMemory = Math.Max(peakMemory, bytes);
                peakHandles = Math.Max(peakHandles, open);
                Check(statistics.Used == used, $"Cycle {cycle + 1} changed the reserved terrain memory.");
                Check(bytes - memory <= memoryAllowance,
                    $"Managed memory grew from {memory:N0} to {bytes:N0} bytes by cycle {cycle + 1}.");
                Check(open - handles <= handleAllowance, $"Open handles grew from {handles} to {open} by cycle {cycle + 1}.");
            }
            exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
        }
        finally
        {
            await exploration.DropWalkTerrainAsync().ConfigureAwait(false);
            await props.StopAsync().ConfigureAwait(false);
        }
        return FormattableString.Invariant($"PASS: long session of {steps / 216_000d:F1} h in {Stopwatch.GetElapsedTime(started).TotalSeconds:F0} s: ") +
            FormattableString.Invariant($"{steps} steps, {origins} render origins, {edits} terrain edits, {blocks} block changes, ") +
            FormattableString.Invariant($"{saves} {(slot is null ? "checkpoint captures without files" : "saves")}, {frames} near flight frames. ") +
            FormattableString.Invariant($"Managed memory after warm-up {memory >> 10} KiB, peak {peakMemory >> 10} KiB; ") +
            FormattableString.Invariant($"open handles {handles}, peak {peakHandles}. No renderer.");

        async Task WalkAsync()
        {
            var movement = ReferenceWalking.TryPlanMovement(terrain, state, Math.Sin(angle), Math.Cos(angle), out var status,
                    VolumeWalkingPolicy.ExactSlide, null)
                ?? throw new InvalidOperationException($"Endurance movement held at step {steps} ({status}).");
            var previous = state.Position;
            await StepAsync(movement).ConfigureAwait(false);
            state = movement.Result.State;
            // Walk in a wide circle and around steep ground.
            angle += movement.Result.Status == PlanetWalkStatus.Held ? Math.PI / 3 : Math.PI / 600;
            exploration.PrepareWalkTerrain(terrain, previous, state, token);
            if (!terrain.View.Frame.TryRebase(state.Position, out var frame))
                return;
            if (exploration._walkAhead is { } ahead)
                await ahead.Build.ConfigureAwait(false);
            var selection = exploration.SelectTerrain(state.Position, state.Heading);
            using var donor = await exploration.TakeWalkTerrainAsync(selection).ConfigureAwait(false);
            var view = terrain.ChangeView(frame, terrain.View.RendererEpoch);
            Check(terrain.ConfirmMask(view), "Endurance mask refused.");
            var revision = exploration._published.TerrainRevision;
            Check(terrain.TryStage(VolumeWorkClass.Movement, selection, revision, revision, exploration.MeshBytes,
                exploration.Charge(selection), exploration.Field, out var staged) == VolumeAdmission.Accepted && staged is not null,
                "Endurance terrain refused.");
            using var work = staged!;
            Check(await ExecuteTerrainAsync(work, token, prebuilt: donor).ConfigureAwait(false), "Endurance terrain did not build.");
            exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
            begin = await exploration.PublishLocalEditCpuWork(terrain, work, view, token).ConfigureAwait(false);
            props.Refresh(terrain, exploration._published, selection, state.Position, null, token);
            while (props.PlacementActive)
            {
                await Task.Delay(1, token).ConfigureAwait(false);
                props.Pump();
            }
            Check(props.Failed == 0, "An endurance prop placement failed.");
            origins++;
        }

        // One fixed step of the session, with or without movement.
        async Task StepAsync(VolumeMovementDraft? movement)
        {
            var cut = await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false);
            if (movement is null)
                exploration.Finish(cut);
            else
                Check(exploration.Finish(cut, terrain.TryPrepareMovement(movement, cut, [])
                    ?? throw new InvalidOperationException("Endurance movement did not prepare.")).Status == BarrierStatus.Committed,
                    "Endurance movement did not commit.");
            begin = await exploration.BeginAsync(token).ConfigureAwait(false);
            terrain.BeginTick(begin);
            exploration.Drain(terrain);
            steps++;
        }

        // Digs and refills the same few places. New places use up the bounded edit overlay, which is a separate limit.
        async Task ChangeTerrainAsync()
        {
            var center = planet.Descriptor.SampleAt(FlightVector.Add(terrain.View.Frame.Origin, FlightVector.Scale(FlightVector.Unit(state.Position), 12))).Vertex;
            foreach (var operation in new[] { VolumeBrushOperation.Add, VolumeBrushOperation.Remove })
            {
                (var changed, begin) = await exploration.EditWithoutRendererAsync(terrain, begin, state.Position, center, operation, token)
                    .ConfigureAwait(false);
                Check(changed, $"Endurance edit {edits + 1} was not built.");
                edits++;
            }
            Check(exploration.ReadInventory()?.Items.Count(InventoryItem.Stone) == EnduranceStone, "Filling and digging one place changed the carried stone.");
        }

        async Task BuildAsync()
        {
            Check(ConstructionAnchor.TryCreate(FlightVector.Add(state.Position, FlightVector.Scale(FlightVector.Unit(state.Position), 3)), out var anchor),
                "Endurance anchor refused.");
            await ChangeBlocksAsync(items => ConstructionOperations.Place(items.Construction, items.Items,
                new(anchor, 0, 0, 0, ConstructionBlockType.StoneCube, default))).ConfigureAwait(false);
            await ChangeBlocksAsync(static items => ConstructionOperations.Remove(items.Construction, items.Items,
                items.Construction.Blocks[^1].Id)).ConfigureAwait(false);
        }

        async Task ChangeBlocksAsync(Func<CaveInventory, ConstructionChange> plan)
        {
            var current = exploration.ReadInventory() ?? throw new InvalidOperationException("Endurance inventory missing.");
            var change = plan(current);
            Check(change.Status == ConstructionStatus.Applied, $"Endurance block change was refused ({change.Status}).");
            var cut = await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false);
            Check(exploration.CommitInventoryRoot(cut, current,
                current with { Items = change.Inventory, Construction = change.Construction, OreApproval = null }, token),
                "Endurance block change did not commit.");
            begin = await exploration.BeginAsync(token).ConfigureAwait(false);
            terrain.BeginTick(begin);
            blocks++;
        }

        // Saves from the session menu of the game. Its loop is paused, so nothing else reads the terrain events.
        async Task SaveOnceAsync()
        {
            exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
            var save = slot is not null ? exploration.RequestManualSaveAsync(terrain, token) : CaptureOnlyAsync();
            var status = (await save.ConfigureAwait(false)).Result.Status;
            Check(status == (slot is null ? VolumeSlotStatus.Empty : VolumeSlotStatus.Committed), $"Endurance save {saves + 1} failed ({status}).");
            session.Save = save;
            Check(!await exploration.HandleSessionMenuAsync(session, terrain, noInput, false, token).ConfigureAwait(false) && session.Save is null,
                "The session menu did not finish a save.");
            begin = await exploration.BeginAsync(token).ConfigureAwait(false);
            terrain.BeginTick(begin);
            saves++;
        }

        async Task<ManualSaveCompletion> CaptureOnlyAsync()
        {
            using var cut = await exploration.CaptureCheckpointAsync(terrain, token).ConfigureAwait(false);
            return new(new(cut is null ? VolumeSlotStatus.Busy : VolumeSlotStatus.Empty), false);
        }

        void FlyNear()
        {
            using var installed = terrain.TryRegisterFrame(exploration._published.Generation, terrain.View, ++exploration._sequence)
                ?? throw new InvalidOperationException("Endurance flight frame registration refused.");
            Check(terrain.AcknowledgeFrame(installed), "Endurance flight frame acknowledgment refused.");
            for (var frame = 0; frame < flightFrames; frame++)
            {
                exploration.Drain(terrain);
                Check(terrain.IsCurrentFrame(installed) && terrain.AuthorizeCameraFrame(installed, ++exploration._sequence),
                    $"Endurance flight frame {frame + 1} was refused.");
                frames++;
            }
            exploration.Drain(terrain);
        }

        static (long Bytes, int Handles) Measure()
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            var bytes = GC.GetTotalMemory(forceFullCollection: true);
            using var process = Process.GetCurrentProcess();
            return (bytes, OperatingSystem.IsWindows() ? process.HandleCount : Directory.GetFiles("/proc/self/fd").Length);
        }
    }

    internal static async Task<string> VerifyEditLimit(WorldSafetyPorts world, CancellationToken token)
    {
        // The real limit takes hundreds of edits to reach. The terrain owner applies any limit the same way.
        const int limit = 200;
        var planet = new ReferencePlanet(new Guid("9b0b8cfe-00e1-42e7-b651-709edf108998"), 42);
        using var exploration = new VolumeExploration(world, planet, null!, null, null, null, null);
        var position = planet.FindSpawnCandidates().First();
        var unit = exploration.Charge(exploration.SelectTerrain(position, East));
        var baseline = unit.Retained + unit.Retained;
        baseline = baseline with { LeaseSlots = baseline.LeaseSlots + 16, CpuBytes = baseline.CpuBytes + 32L * OverlayLimit };
        using var terrain = new VolumeStreamingCoordinator(world, planet.Field,
            new(baseline + unit + unit + unit + unit, baseline, unit, unit, unit, unit, 12, 12, 256), limit);
        var begin = await exploration.PublishPropProofTerrain(terrain, planet, position, exploration.SelectTerrain(position, East), 1, token)
            .ConfigureAwait(false);
        var first = planet.Descriptor.SampleAt(FlightVector.Add(position, FlightVector.Scale(FlightVector.Unit(position), 12))).Vertex;
        var edits = 0;
        while (true)
        {
            Check(edits < limit / 27, "Edits beyond the limit were accepted.");
            (var changed, begin) = await exploration.EditWithoutRendererAsync(terrain, begin, position,
                first with { X = first.X + 5 * edits }, VolumeBrushOperation.Add, token).ConfigureAwait(false);
            if (!changed)
                break;
            edits++;
        }
        Check(edits > 0 && IsEditLimitReached(terrain, limit) && !IsEditLimitReached(terrain, OverlayLimit),
            "A refused edit at the limit was not recognized.");
        Check(!terrain.Statistics.Stopped && exploration._published.TerrainRevision == (ulong)edits + 1, "A refused edit changed the terrain.");
        // A mesh over its budget makes the engine throw. The edit is refused and the next one works again.
        (var oversized, begin) = await exploration.EditWithoutRendererAsync(terrain, begin, position, first, VolumeBrushOperation.Remove, token,
            meshBytes: 1024).ConfigureAwait(false);
        Check(!oversized && !terrain.Statistics.Stopped && exploration._published.TerrainRevision == (ulong)edits + 1,
            "An edit over the mesh budget changed or closed the terrain.");
        (var again, _) = await exploration.EditWithoutRendererAsync(terrain, begin, position, first, VolumeBrushOperation.Remove, token)
            .ConfigureAwait(false);
        Check(again, "A place that was already changed could not be edited at the limit.");
        exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
        return FormattableString.Invariant(
            $"PASS: edit limit of {limit} points refused new places after {edits} fills, survived a mesh over its budget and still allowed changed places. No renderer.");
    }

    private VolumeStreamingSelection? _editSelectionForProof;

    // The edit steps of the game without its frames. A refused edit rebuilds the previous terrain, like the game does.
    private async Task<(bool Changed, BarrierStamp Begin)> EditWithoutRendererAsync(VolumeStreamingCoordinator terrain, BarrierStamp begin,
        PlanetVector position, LatticeCoordinate center, VolumeBrushOperation operation, CancellationToken token, long? meshBytes = null,
        int halfWidth = TerrainDigging.HalfWidth, PlanetVector? heading = null, ushort material = 2)
    {
        var old = _published;
        var brush = new VolumeBrushIntent(begin.Tick, 1, old.TerrainRevision, Corner(center, -halfWidth), Corner(center, halfWidth),
            operation, operation == VolumeBrushOperation.Add ? material : (ushort)0);
        Check(terrain.SealEditTick(begin.Tick, Descriptor, [brush]) == VolumeAdmission.Accepted, "Edit without a renderer was not sealed.");
        Finish(await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
        var changed = await LoadWithoutRendererAsync(VolumeWorkClass.FirstEdit, brush).ConfigureAwait(false);
        if (changed is { } next)
            return (true, next);
        terrain.RejectEdit(brush.Tick, brush.Id);
        return (false, await LoadWithoutRendererAsync(VolumeWorkClass.Movement, null).ConfigureAwait(false)
            ?? throw new InvalidOperationException("The terrain did not recover from a refused edit."));

        async Task<BarrierStamp?> LoadWithoutRendererAsync(VolumeWorkClass priority, VolumeBrushIntent? edit)
        {
            var view = terrain.ChangeView(old.View.Frame, old.View.RendererEpoch);
            Check(terrain.ConfirmMask(view), "Edit mask without a renderer was refused.");
            var selection = SelectTerrain(position, heading ?? East, edit);
            VolumeStreamingWork? work;
            VolumeAdmission admission;
            if (edit is { } change && meshBytes is { } budget)
                admission = terrain.TryStageEdit(change.Tick, change.Id, selection, budget, Charge(selection), out work);
            else
                (work, admission) = await AdmitTerrainAsync(terrain, new(priority, view, old.TerrainRevision,
                    old.TerrainRevision + (edit is null ? 0UL : 1UL), selection, edit), Stopwatch.GetTimestamp(), token).ConfigureAwait(false);
            Check(admission == VolumeAdmission.Accepted && work is not null, $"Edit without a renderer was not admitted ({admission}).");
            using var owned = work!;
            // Like in the game, an edit builds only the regions that it changes.
            var generated = ExecuteTerrainAsync(owned, token, reuseCommittedEditBase: edit is not null);
            _editSelectionForProof = selection;
            return await (edit is null ? generated : CompletesTerrainAsync(generated)).ConfigureAwait(false)
                ? await PublishLocalEditCpuWork(terrain, owned, view, token).ConfigureAwait(false) : null;
        }
    }
}
