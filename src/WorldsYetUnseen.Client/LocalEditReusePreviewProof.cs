using System.Diagnostics;
using Groundwork.Core;
using Groundwork.Diagnostics;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.LocalEditReusePreviewProof;

namespace WorldsYetUnseen.Client;

internal static class LocalEditReusePreviewProof
{
    internal static void VerifyOptions()
    {
        var ordinary = VolumeAuroraOptions.Parse([]);
        var preview = VolumeAuroraOptions.Parse(["--preview-local-edit-reuse", "--free-test-world"]);
        Check(!ordinary.PreviewLocalEditReuse && preview.PreviewLocalEditReuse && preview.FreeTestWorld,
            "Local edit reuse must be an explicit test-world opt-in.");
        Check(preview == VolumeAuroraOptions.Parse(["--free-test-world", "--preview-local-edit-reuse"]),
            "Local edit preview ordering changed.");
        preview.RequireHostMode(true);
        var combined = VolumeAuroraOptions.Parse(["--free-test-world", "--preview-tree-cutouts", "--preview-bark-brown", "--preview-local-edit-reuse"]);
        Check(combined.PreviewBarkBrown && combined.PreviewTreeCutouts && combined.PreviewLocalEditReuse,
            "The additive bark option was lost when combining previews.");
        foreach (var args in new string[][]
        {
            ["--preview-local-edit-reuse"], ["--free-test-world", "--preview-local-edit-reuse", "--preview-local-edit-reuse"],
            ["--free-test-world", "--preview-local-edit-reuse", "true"],
        })
        {
            var rejected = false;
            try { _ = VolumeAuroraOptions.Parse(args); } catch (ArgumentException) { rejected = true; }
            Check(rejected, "Malformed or non-test edit reuse preview was admitted.");
        }
        var invalid = false;
        try { new VolumeAuroraOptions(PreviewLocalEditReuse: true).RequireHostMode(false); }
        catch (InvalidOperationException) { invalid = true; }
        Check(invalid, "Programmatic options bypassed the test-world requirement.");
        Check(preview.WalkingPolicy == ordinary.WalkingPolicy && preview.SelectSaveRoot("ordinary", "test") == "test",
            "Edit preview changed walking defaults or save namespace selection.");
    }

    internal static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
}

internal readonly record struct LocalEditReuseMesh(LatticeCoordinate Origin, byte LodMask, int Triangles);
internal readonly record struct LocalEditReuseStep(LocalEditReuseMesh[] Meshes, VolumeRayHit[] Hits,
    VolumeQueryStatus RayStatus, int SharedRanges, ulong Revision);

internal static partial class GameHost
{
    internal static void VerifyLocalEditReusePreview()
    {
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        var ordinary = RunLocalEditReuseArm(false, cancel.Token);
        var preview = RunLocalEditReuseArm(true, cancel.Token);
        Check(ordinary.Length == 2 && preview.Length == 2, "Missing bounded edit observations.");
        for (var index = 0; index < 2; index++)
        {
            Check(ordinary[index].Meshes.SequenceEqual(preview[index].Meshes) &&
                ordinary[index].Hits.SequenceEqual(preview[index].Hits) && ordinary[index].RayStatus == preview[index].RayStatus &&
                ordinary[index].Revision == preview[index].Revision, "CPU edit adapter public outcomes differ.");
            Check(ordinary[index].SharedRanges == 0, "Ordinary edit unexpectedly shared old triangle storage.");
        }
        Check(preview[0].SharedRanges > 0 && preview[1].SharedRanges == 0,
            "Opt-in reuse or reader-pressure full fallback was not witnessed.");
        Console.WriteLine("PASS: public game CPU edit worker reused immutable triangle backing, then rebuilt under reader pressure; atomic revisions and holds preserved. Fake frame acknowledgment only; full GPU upload unchanged/unmeasured, no performance or native qualification.");
    }

    private static LocalEditReuseStep[] RunLocalEditReuseArm(bool reuse, CancellationToken token)
    {
        var options = VolumeAuroraOptions.Parse(reuse
            ? ["--free-test-world", "--preview-local-edit-reuse"] : ["--free-test-world"]);
        options.RequireHostMode(true);
        return RunEditProofWorld(world => VolumeExploration.VerifyLocalEditReuseArm(world, options, token));
    }

    // One real Core world per arm, settled even when the proof fails.
    private static T RunEditProofWorld<T>(Func<WorldSafetyPorts, Task<T>> verify, ulong completedTick = 0,
        Func<WorldId, CaveInventory>? initialState = null)
    {
        var clock = new AuroraAdmissionClock();
        var timeout = TimeSpan.FromSeconds(2);
        var budget = new ProcessResourceBudget(new ProcessResourceLimits(1, RuntimeQuota));
        using var reservation = budget.TryReserveRuntime(RuntimeQuota)
            ?? throw new InvalidOperationException("Edit preview proof runtime reservation failed.");
        var runtime = RuntimeSafetyAuthority.Create(clock, new(timeout, timeout, timeout), reservation);
        var settlement = ShutdownSettlement.Pending;
        T result;
        try
        {
            Check(runtime.TryAllocateWorldId(out var id), "Edit preview proof world ID.");
            var world = runtime.OpenWorld(id, WorldQuota,
                new BarrierSupervisorPolicy(WorldQuota.Diagnostics.RequiredEvidenceRecords),
                initialState?.Invoke(id) ?? new CaveInventory(id, InventoryState.Starter) { FreeGround = true }, new ExplorationJobScope(), completedTick);
            result = verify(world).GetAwaiter().GetResult();
        }
        finally
        {
            var deadline = runtime.StopControl.RequestStop(HostStopReason.ExternalCancellation);
            clock.Advance(timeout); _ = deadline.IsExpired(clock); settlement = runtime.SettleStop();
        }
        Check(settlement == ShutdownSettlement.Released, "Edit preview proof owner not released.");
        return result;
    }
}

internal sealed partial class VolumeExploration
{
    internal static async Task<LocalEditReuseStep[]> VerifyLocalEditReuseArm(WorldSafetyPorts world,
        VolumeAuroraOptions options, CancellationToken token)
    {
        var planet = new ReferencePlanet(new Guid("87ac32eb-b206-4aa9-8a58-c066e950e678"), 42);
        using var exploration = new VolumeExploration(world, planet, null!, null, null, null, null,
            freeTestWorld: true, volumeAurora: options);
        Check(!exploration.MeasureR09 && exploration.MeshBytes == 32L * 1024 * 1024,
            "CPU edit proof requires the ordinary 32MiB game path, not protected/profiled R09.");
        using var terrain = exploration.CreateTerrain(restore: false);
        var position = planet.FindSpawnCandidates().First();
        var selection = exploration.SelectTerrain(position, East);
        Check(selection.Requests.Length == 64 && selection.Requests.ToArray().All(request => request.Stride == 1),
            "CPU edit proof requires the current 64 fine-brick game selection.");
        var frame = terrain.View.Frame;
        Check(frame.TryRebase(position, out frame), "CPU edit proof frame refused.");
        var view = terrain.ChangeView(frame, 1);
        Check(terrain.ConfirmMask(view), "CPU edit proof baseline mask refused.");
        Check(terrain.TryStage(VolumeWorkClass.Movement, selection, 0, 1, exploration.MeshBytes,
            exploration.Charge(selection), planet.Field, out var baseline) == VolumeAdmission.Accepted && baseline is not null,
            "CPU edit proof baseline admission refused.");
        BarrierStamp begin;
        using (var work = baseline!)
        {
            if (!options.PreviewLocalEditReuse)
            {
                var rejected = false;
                try { _ = await ExecuteTerrainAsync(work, token, reusePublishedRebase: true, reuseCommittedEditBase: true).ConfigureAwait(false); }
                catch (InvalidOperationException) { rejected = true; }
                Check(rejected, "Incompatible terrain reuse modes were not rejected before execution.");
            }
            Check(await ExecuteTerrainAsync(work, token).ConfigureAwait(false), "CPU edit proof baseline failed.");
            begin = await exploration.PublishLocalEditCpuWork(terrain, work, view, token).ConfigureAwait(false);
        }
        var rayStart = new PlanetVector(position.X + 6, position.Y + 8, position.Z + 6);
        var rayEnd = new PlanetVector(position.X + 6, position.Y - 10, position.Z + 6);
        LatticeCoordinate center;
        using (var lease = terrain.TryRead() ?? throw new InvalidOperationException("Edit proof baseline read refused."))
        {
            var hits = new VolumeRayHit[8];
            var ray = lease.Raycast(rayStart, rayEnd, hits);
            Check(ray.Status == VolumeQueryStatus.Contact && ray.Count > 0, "Edit proof needs a real local terrain hit.");
            var hit = hits[0];
            center = planet.Descriptor.SampleAt(new(hit.Position.X + .75 * hit.Normal.X,
                hit.Position.Y + .75 * hit.Normal.Y, hit.Position.Z + .75 * hit.Normal.Z)).Vertex;
        }
        var rows = new LocalEditReuseStep[2];
        for (var step = 0; step < 2; step++)
        {
            (rows[step], begin) = await exploration.ExecuteLocalEditCpuStep(terrain, options, begin, position,
                center, step == 0 ? VolumeBrushOperation.Add : VolumeBrushOperation.Remove,
                options.PreviewLocalEditReuse && step == 1, rayStart, rayEnd, token).ConfigureAwait(false);
            Check(terrain.Statistics.Readers == 0, "CPU edit proof retained a reader after comparison.");
        }
        exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
        terrain.Stop();
        Check(terrain.Statistics.Readers == 0 && terrain.Statistics.Generations == 0 && terrain.Statistics.Used == default,
            "CPU edit proof terrain credits were not released.");
        return rows;
    }

    private async Task<(LocalEditReuseStep Row, BarrierStamp Begin)> ExecuteLocalEditCpuStep(
        VolumeStreamingCoordinator terrain, VolumeAuroraOptions options, BarrierStamp begin, PlanetVector position,
        LatticeCoordinate center, VolumeBrushOperation operation, bool pressureFallback,
        PlanetVector rayStart, PlanetVector rayEnd, CancellationToken token)
    {
        using var source = terrain.TryRead() ?? throw new InvalidOperationException("Edit proof source read refused.");
        var old = _published;
        var brush = new VolumeBrushIntent(begin.Tick, 1, old.TerrainRevision, new(center.X - 1, center.Y - 1, center.Z - 1),
            new(center.X + 1, center.Y + 1, center.Z + 1), operation, operation == VolumeBrushOperation.Add ? (ushort)1 : (ushort)0);
        Check(terrain.SealEditTick(begin.Tick, Descriptor, [brush]) == VolumeAdmission.Accepted, "Edit proof seal refused.");
        Check(Finish(await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false)).Status == BarrierStatus.Unchanged,
            "Edit proof seal changed committed terrain.");
        var view = terrain.ChangeView(old.View.Frame, old.View.RendererEpoch);
        Check(terrain.ConfirmMask(view) && terrain.Statistics.MovementHeld, "Edit proof mask/hold refused.");
        var selection = SelectTerrain(position, East, brush);
        var (work, admission) = await AdmitTerrainAsync(terrain, new(VolumeWorkClass.FirstEdit, view,
            old.TerrainRevision, old.TerrainRevision + 1, selection, brush), Stopwatch.GetTimestamp(), token).ConfigureAwait(false);
        Check(admission == VolumeAdmission.Accepted && work is not null, "Actual game edit admission refused.");
        using var owned = work!;
        var pressure = new VolumeStreamingLease?[12];
        try
        {
            if (pressureFallback)
            {
                var refused = false;
                for (var index = 0; index < pressure.Length; index++)
                {
                    pressure[index] = terrain.TryRead();
                    if (pressure[index] is null) { refused = true; break; }
                }
                Check(refused && terrain.Statistics.Readers == 12, "Existing reader cap was not saturated.");
            }
            var readers = terrain.Statistics.Readers;
            var before = _ports.Committed.Read();
            Check(await ExecuteTerrainAsync(owned, token, reuseCommittedEditBase: options.PreviewLocalEditReuse).ConfigureAwait(false),
                "Actual game edit worker failed.");
            var after = _ports.Committed.Read();
            Check(ReferenceEquals(before.Root, after.Root) && before.Stamp == after.Stamp && terrain.Statistics.Readers == readers &&
                terrain.Statistics.MovementHeld, "CPU generation changed authority, leaked its reader or reopened movement.");
        }
        finally { foreach (var lease in pressure) lease?.Dispose(); }
        var next = await PublishLocalEditCpuWork(terrain, owned, view, token).ConfigureAwait(false);
        Check(terrain.TryReadEdit(brush.Tick, brush.Id, out var status, out var receipt) &&
            status == VolumeEditStatus.Committed && receipt is not null && _published.TerrainRevision == old.TerrainRevision + 1,
            "CPU edit proof lost atomic edit revision/receipt.");
        using var published = terrain.TryRead() ?? throw new InvalidOperationException("Edit proof published read refused.");
        var shared = SharedLocalEditTriangleRanges(source, published);
        var meshes = new LocalEditReuseMesh[published.Meshes.Length];
        for (var index = 0; index < meshes.Length; index++)
        {
            var mesh = published.Meshes[index]; meshes[index] = new(mesh.Origin, mesh.LodMask, mesh.Triangles.Length);
        }
        var hits = new VolumeRayHit[8]; var ray = published.Raycast(rayStart, rayEnd, hits);
        Check(ray.Status == VolumeQueryStatus.Contact && ray.Count > 0, "Edit proof lost its relevant local collision witness.");
        return (new(meshes, hits.AsSpan(0, ray.Count).ToArray(), ray.Status, shared, _published.TerrainRevision), next);
    }

    private async Task<BarrierStamp> PublishLocalEditCpuWork(VolumeStreamingCoordinator terrain,
        VolumeStreamingWork work, VolumeViewIdentity view, CancellationToken token)
    {
        _ = await BeginAsync(token).ConfigureAwait(false);
        var cut = await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false);
        var prepared = terrain.TryPreparePublication(work.Generation, cut, [])
            ?? throw new InvalidOperationException("CPU edit proof publication refused.");
        Check(Finish(cut, prepared).Status == BarrierStatus.Committed, "CPU edit proof Core commit failed.");
        using var registration = terrain.TryRegisterFrame(work.Generation, view, ++_sequence)
            ?? throw new InvalidOperationException("CPU edit proof fake frame registration refused.");
        Check(terrain.AcknowledgeFrame(registration), "CPU edit proof fake frame acknowledgment refused.");
        Check(terrain.Statistics.MovementHeld, "CPU edit proof movement reopened before next BeginTick.");
        Drain(terrain);
        _published = ((VolumeWorldRoot)_ports.Committed.Read().Root).Terrain;
        var next = await BeginAsync(token).ConfigureAwait(false);
        Check(terrain.BeginTick(next) && !terrain.Statistics.MovementHeld, "CPU edit proof next BeginTick did not reopen movement.");
        return next;
    }

    private static int SharedLocalEditTriangleRanges(VolumeStreamingLease before, VolumeStreamingLease after)
    {
        Check(before.Meshes.Length == after.Meshes.Length, "Edit proof mesh layout changed.");
        var shared = 0;
        for (var index = 0; index < before.Meshes.Length; index++)
        {
            var first = before.Meshes[index]; var second = after.Meshes[index];
            if (first.Origin == second.Origin && first.LodMask == second.LodMask && first.Triangles.Length > 0 &&
                first.Triangles.Length == second.Triangles.Length && first.Triangles.Overlaps(second.Triangles)) shared++;
        }
        return shared;
    }
}
