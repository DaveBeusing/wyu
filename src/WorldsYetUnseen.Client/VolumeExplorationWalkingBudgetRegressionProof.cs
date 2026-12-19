using Groundwork.Core;
using Groundwork.Diagnostics;
using Groundwork.Persistence;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

internal static partial class GameHost
{
    internal static void VerifyCapturedWalkingBudgetRegression()
    {
        var clock = new AuroraAdmissionClock();
        var timeout = TimeSpan.FromSeconds(2);
        var budget = new ProcessResourceBudget(new ProcessResourceLimits(1, RuntimeQuota));
        using var reservation = budget.TryReserveRuntime(RuntimeQuota)
            ?? throw new InvalidOperationException("Walking regression runtime reservation failed.");
        var runtime = RuntimeSafetyAuthority.Create(clock, new(timeout, timeout, timeout), reservation);
        var settlement = ShutdownSettlement.Pending;
        try
        {
            if (!runtime.TryAllocateWorldId(out var id)) throw new InvalidOperationException("Walking regression world ID.");
            var world = runtime.OpenWorld(id, WorldQuota,
                new BarrierSupervisorPolicy(WorldQuota.Diagnostics.RequiredEvidenceRecords),
                new CaveInventory(id, InventoryState.Starter), new ExplorationJobScope(), completedTick: 1825);
            VolumeExploration.VerifyCapturedWalkingBudgetRegression(world).GetAwaiter().GetResult();
        }
        finally
        {
            var deadline = runtime.StopControl.RequestStop(HostStopReason.ExternalCancellation);
            clock.Advance(timeout); _ = deadline.IsExpired(clock); settlement = runtime.SettleStop();
        }
        if (settlement != ShutdownSettlement.Released) throw new InvalidOperationException("Walking regression owner not released.");
    }
}

internal sealed partial class VolumeExploration
{
    internal static async Task VerifyCapturedWalkingBudgetRegression(WorldSafetyPorts world)
    {
        // Actual native-capture-2 receipt SHA256:
        // 5C561B53FEC291C4E3C2AE6C2047E42A7336D17F2BDC8C88792BAA721F83D383.
        // Recreate its revision-1, unedited Reference terrain and exact actor/input.
        // Fresh Core epochs differ from the historical session; they are not collision inputs.
        var worldId = new Guid("fd3cf038-51f0-40b6-81c9-3927ba3aa938");
        var planet = new ReferencePlanet(worldId, 42);
        Require(planet.Descriptor.ParameterSha256 == "b31da48cef059e05f932952229ab9fcc5e932af0fedea1089f4043a0a5b57f5d",
            "Captured Reference recipe changed.");
        var state = new PlanetWalkState(
            new(17.945034271023346, 4104.265179217997, 14.930086432301895),
            new(0.9999904418065667, -0.004372185614363462, -1.698414848181918E-05),
            new(3.414842491340818, 0.000808910886304616, 2.0828607245460775));
        float angle = BitConverter.Int32BitsToSingle(1057761520);
        double forward = Math.Cos(angle), right = Math.Sin(angle);
        Require(Same(forward, 0.8538287533510052) && Same(right, 0.5205539933100777) &&
            Same(Math.Max(1, Math.Sqrt(forward * forward + right * right)), 1), "Captured input transform changed.");
        Require(VolumeQueryLimits.Default.TriangleTests == 2_000_000 && VolumeQueryLimits.Default.Iterations == 64,
            "Walking regression requires unchanged default limits.");
        using var exploration = new VolumeExploration(world, planet, null!, null, null, null, null,
            volumeAurora: new()) { _tick = 1825 };
        var selection = VolumeAuroraProfile.Select(planet.Descriptor, planet.FindSpawnCandidates().First(), East, 8);
        Require(selection.Minimum == new LatticeBrick(-1, 126, -1) && selection.Width == 4 &&
            selection.SupportCells == 8 && selection.Requests.Length == 64 &&
            selection.Requests.ToArray().All(request => request.Stride == 1), "Captured selection changed.");
        var unit = exploration.Charge(selection);
        var baseline = unit.Retained + unit.Retained;
        baseline = baseline with { LeaseSlots = baseline.LeaseSlots + 16, CpuBytes = baseline.CpuBytes + 32L * OverlayLimit };
        var limits = new VolumeStreamingLimits(baseline + unit + unit + unit + unit,
            baseline, unit, unit, unit, unit, 12, 12, 256);
        var checkpoint = new VolumeCheckpoint(new(worldId, 0, worldId), worldId, planet.Descriptor,
            1825, 1, new byte[8], [], player: state);
        using var terrain = checkpoint.RestoreTerrain(world, planet.Field, limits, OverlayLimit,
            static material => material is 1 or 2);
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        Require(PlanetLocalFrame.Create(default).TryRebase(new(16, 4104, 16), out var frame), "Captured frame refused.");
        var view = terrain.ChangeView(frame, 1);
        Require(view.View == 2 && frame.Revision == 2 && frame.Origin == new PlanetVector(16, 4104, 16),
            "Captured view identity changed.");
        Require(terrain.ConfirmMask(view), "Walking regression mask refused.");
        Require(terrain.TryStage(VolumeWorkClass.Movement, selection, 0, 1, exploration.MeshBytes,
            unit, planet.Field, out var work) == VolumeAdmission.Accepted && work is not null,
            "Walking regression terrain admission refused.");
        using (var owned = work!)
        {
            Require(owned.Execute(cancel.Token), "Walking regression generation failed.");
            _ = await exploration.BeginAsync(cancel.Token).ConfigureAwait(false);
            var cut = await exploration.SealAsync(BarrierKind.CommitResults, cancel.Token).ConfigureAwait(false);
            var prepared = terrain.TryPreparePublication(owned.Generation, cut, [])
                ?? throw new InvalidOperationException("Walking regression publication refused.");
            Require(exploration.Finish(cut, prepared).Status == BarrierStatus.Committed, "Walking regression terrain commit failed.");
            using var registration = terrain.TryRegisterFrame(owned.Generation, view, 1)
                ?? throw new InvalidOperationException("Walking regression frame registration refused.");
            Require(terrain.AcknowledgeFrame(registration), "Walking regression frame ack refused.");
            exploration.Drain(terrain);
            var publication = (VolumeWorldRoot)world.Publication.Committed.Read().Root;
            Require(publication.Terrain.PlanIdentity == "f330f61cc586154e2e9ce3655fbe1f284ef93e84c429a63ee3470e3a188785ef" &&
                publication.Terrain.Generation == 1 && publication.Terrain.TerrainRevision == 1 &&
                publication.Terrain.Minimum == selection.Minimum && publication.Terrain.Width == 4 &&
                publication.Terrain.View == view && publication.Player is { } restored && SameState(restored, state),
                "Captured published plan or exact actor was not restored.");
            var begin = await exploration.BeginAsync(cancel.Token).ConfigureAwait(false);
            Require(begin.Tick == 1827 && terrain.BeginTick(begin), "Captured query tick not admitted.");
            var before = world.Publication.Committed.Read();
            var draft = terrain.TryPlanMovement(state, forward, right,
                VolumeWalkingPolicy.CertifiedHorizontalBlock, out var status);
            Require(status == VolumeQueryStatus.Clear && draft is not null,
                $"Captured walking query refused: {status}.");
            Require(draft!.Result.Status == PlanetWalkStatus.Held && SamePosition(draft.Result.State.Position, state.Position),
                "Certified blocker did not preserve the exact captured position.");
            _ = VerifyExactSlideMatrix(terrain, state, forward, right, "captured walking");
            var after = world.Publication.Committed.Read();
            Require(ReferenceEquals(before.Root, after.Root) && before.Stamp == after.Stamp &&
                after.Root is VolumeWorldRoot { Player: { } actor } && SameState(actor, state),
                "Planning changed committed Core authority or actor.");
            // Finish this proof's open tick without publishing the draft.
            cut = await exploration.SealAsync(BarrierKind.CommitResults, cancel.Token).ConfigureAwait(false);
            Require(exploration.Finish(cut).Status == BarrierStatus.Unchanged, "Walking regression empty completion failed.");
            var completed = world.Publication.Committed.Read();
            Require(ReferenceEquals(before.Root, completed.Root) &&
                completed.Root is VolumeWorldRoot { Player: { } finalActor } && SameState(finalActor, state),
                "Empty completion changed committed root or actor custody.");
            exploration.Drain(terrain);
        }
        Console.WriteLine("PASS: exact captured walking query via public package API: Clear draft, Held position, unchanged planning authority (2M/64). Native walking qualification remains open.");
    }

    private static bool Same(double left, double right) => BitConverter.DoubleToInt64Bits(left) == BitConverter.DoubleToInt64Bits(right);
    private static bool SamePosition(PlanetVector left, PlanetVector right) => Same(left.X, right.X) && Same(left.Y, right.Y) && Same(left.Z, right.Z);
    private static bool SameState(PlanetWalkState left, PlanetWalkState right) => SamePosition(left.Position, right.Position) &&
        SamePosition(left.Heading, right.Heading) && SamePosition(left.Velocity, right.Velocity);
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
