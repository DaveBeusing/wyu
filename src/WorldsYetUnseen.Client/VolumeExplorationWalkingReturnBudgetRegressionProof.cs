using Groundwork.Core;
using Groundwork.Diagnostics;
using Groundwork.Persistence;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

internal static partial class GameHost
{
    internal static void VerifyCapturedReturnWalkingBudgetRegression()
    {
        var clock = new AuroraAdmissionClock();
        var timeout = TimeSpan.FromSeconds(2);
        var budget = new ProcessResourceBudget(new ProcessResourceLimits(1, RuntimeQuota));
        using var reservation = budget.TryReserveRuntime(RuntimeQuota)
            ?? throw new InvalidOperationException("Return walking regression runtime reservation failed.");
        var runtime = RuntimeSafetyAuthority.Create(clock, new(timeout, timeout, timeout), reservation);
        var settlement = ShutdownSettlement.Pending;
        try
        {
            if (!runtime.TryAllocateWorldId(out var id)) throw new InvalidOperationException("Return walking regression world ID.");
            var world = runtime.OpenWorld(id, WorldQuota,
                new BarrierSupervisorPolicy(WorldQuota.Diagnostics.RequiredEvidenceRecords),
                new CaveInventory(id, InventoryState.Starter), new ExplorationJobScope(), completedTick: 6078);
            VolumeExploration.VerifyCapturedReturnWalkingBudgetRegression(world).GetAwaiter().GetResult();
        }
        finally
        {
            var deadline = runtime.StopControl.RequestStop(HostStopReason.ExternalCancellation);
            clock.Advance(timeout); _ = deadline.IsExpired(clock); settlement = runtime.SettleStop();
        }
        if (settlement != ShutdownSettlement.Released) throw new InvalidOperationException("Return walking regression owner not released.");
    }
}

internal sealed partial class VolumeExploration
{
    internal static async Task VerifyCapturedReturnWalkingBudgetRegression(WorldSafetyPorts world)
    {
        // Actual receipt SHA256: 9908DE0927836634770B89094F582D291A68934EB055A46E47A72914A2D645F3.
        // This is a static query control, not a reconstruction of historical flight or Core epochs.
        // Historical Camera was not captured: canonical (0,4128,0) recreates the exact ordered fine
        // requests and plan. Fresh generation1 replaces historical3; revision1/empty overlay and
        // the Reference recipe are explicit. No local artifact or saved-world files are read.
        var worldId = new Guid("9b0b8cfe-00e1-42e7-b651-709edf108998");
        var planet = new ReferencePlanet(worldId, 42);
        var descriptor = planet.Descriptor;
        Require(descriptor.PlanetId == new Guid("144ad5db-7b9f-48fc-b316-beb39905c48e") &&
            descriptor.GeneratorVersion == 1 && descriptor.TerrainSchemaVersion == 1 && descriptor.MaterialCatalogVersion == 1 &&
            descriptor.ParameterSha256 == "b31da48cef059e05f932952229ab9fcc5e932af0fedea1089f4043a0a5b57f5d" &&
            Same(descriptor.RadiusMeters, 4096) && Same(descriptor.CellSizeMeters, 1), "Captured return Reference recipe changed.");
        var state = new PlanetWalkState(
            new(21.96248733495731, 4104.255272848767, 16.793995254626463),
            new(0.9999856831414856, -0.005350987255220742, -2.115303367944377E-05),
            new(1.351784391236387, 0.16338453337447822, -3.757907343377558));
        const int rawForward = 1, rawRight = -1;
        const double speed = 1;
        float yaw = BitConverter.Int32BitsToSingle(-1092532296), angle = BitConverter.Int32BitsToSingle(-1092532296);
        double x = Math.Cos(angle) * rawForward - Math.Sin(angle) * rawRight;
        double z = Math.Sin(angle) * rawForward + Math.Cos(angle) * rawRight;
        double divisor = Math.Max(1, Math.Sqrt(x * x + z * z));
        double forward = speed * x / divisor, right = speed * z / divisor;
        Require(BitConverter.SingleToInt32Bits(yaw) == BitConverter.SingleToInt32Bits(angle) &&
            Same(x, 0.4788118047496977) && Same(z, -1.3306912698414826) && Same(divisor, 1.4142135623730951) &&
            Same(forward, 0.3385710740506804) && Same(right, -0.9409408205706502), "Captured return input transform changed.");
        Require(VolumeQueryLimits.Default.TriangleTests == 2_000_000 && VolumeQueryLimits.Default.Iterations == 64,
            "Return walking regression requires unchanged default limits.");
        using var exploration = new VolumeExploration(world, planet, null!, null, null, null, null,
            volumeAurora: new()) { _tick = 6078 };
        var selection = VolumeStreamingSelection.Select(descriptor, new(0, 4128, 0), East, 4, 32).WithFineMeshes();
        Require(selection.Minimum == new LatticeBrick(-2, 127, -2) && selection.Width == 4 &&
            selection.Camera == new LatticeCoordinate(0, 4128, 0) && selection.SupportCells == 32 &&
            selection.Requests.Length == 64 && !selection.RequiresFineCoverage, "Captured return selection changed.");
        for (var ordinal = 0; ordinal < 64; ordinal++)
        {
            var expected = new LatticeBrick(-2 + ordinal % 4, 127 + ordinal / 4 % 4, -2 + ordinal / 16);
            Require(selection.Requests[ordinal].Brick == expected && selection.Requests[ordinal].Stride == 1,
                "Captured return ordered fine request changed.");
        }
        var unit = exploration.Charge(selection);
        var baseline = unit.Retained + unit.Retained;
        baseline = baseline with { LeaseSlots = baseline.LeaseSlots + 16, CpuBytes = baseline.CpuBytes + 32L * OverlayLimit };
        var limits = new VolumeStreamingLimits(baseline + unit + unit + unit + unit,
            baseline, unit, unit, unit, unit, 12, 12, 256);
        var checkpoint = new VolumeCheckpoint(new(worldId, 0, worldId), worldId, descriptor,
            6078, 1, new byte[8], [], player: state);
        using var terrain = checkpoint.RestoreTerrain(world, planet.Field, limits, OverlayLimit,
            static material => material is 1 or 2);
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        Require(PlanetLocalFrame.Create(default).TryRebase(new(16, 4104, 16), out var frame), "Captured return frame refused.");
        var view = terrain.View;
        for (var step = 0; step < 4; step++) view = terrain.ChangeView(frame, 2);
        Require(view.RendererEpoch == 2 && view.View == 5 && view.Frame.Revision == 2 &&
            view.Frame.Origin == new PlanetVector(16, 4104, 16), "Captured return view identity changed.");
        Require(terrain.ConfirmMask(view), "Return walking regression mask refused.");
        Require(terrain.TryStage(VolumeWorkClass.Movement, selection, 0, 1, exploration.MeshBytes,
            unit, planet.Field, out var work) == VolumeAdmission.Accepted && work is not null,
            "Return walking regression terrain admission refused.");
        using (var owned = work!)
        {
            Require(owned.Execute(cancel.Token), "Return walking regression generation failed.");
            _ = await exploration.BeginAsync(cancel.Token).ConfigureAwait(false);
            var cut = await exploration.SealAsync(BarrierKind.CommitResults, cancel.Token).ConfigureAwait(false);
            var prepared = terrain.TryPreparePublication(owned.Generation, cut, [])
                ?? throw new InvalidOperationException("Return walking regression publication refused.");
            Require(exploration.Finish(cut, prepared).Status == BarrierStatus.Committed, "Return walking regression terrain commit failed.");
            using var registration = terrain.TryRegisterFrame(owned.Generation, view, 1)
                ?? throw new InvalidOperationException("Return walking regression frame registration refused.");
            Require(terrain.AcknowledgeFrame(registration), "Return walking regression frame ack refused.");
            exploration.Drain(terrain);
            var publication = (VolumeWorldRoot)world.Publication.Committed.Read().Root;
            Require(publication.Terrain.PlanIdentity == "82094a5aad61cf229e1cf85a90cf25599d8348ca36d435a8588dec06e2137615" &&
                publication.Terrain.Generation == 1 && publication.Terrain.TerrainRevision == 1 &&
                publication.Terrain.Minimum == selection.Minimum && publication.Terrain.Width == 4 &&
                publication.Terrain.View == view && publication.Player is { } restored && SameState(restored, state),
                "Captured return published plan or exact actor was not restored.");
            var begin = await exploration.BeginAsync(cancel.Token).ConfigureAwait(false);
            Require(begin.Tick == 6080 && terrain.BeginTick(begin) && !terrain.Statistics.MovementHeld,
                "Captured return query tick not admitted.");
            var before = world.Publication.Committed.Read();
            var draft = terrain.TryPlanMovement(state, forward, right,
                VolumeWalkingPolicy.CertifiedHorizontalBlock, out var status);
            Require(status == VolumeQueryStatus.Clear && draft is not null,
                $"Captured return walking query refused: {status}.");
            // This case's positive-zero velocity was observed in source full-Step receipt
            // 56C22C190AD5C2050260C8933975C45BC18F3EFA7136060A8DA63FB1D42E31F1; not a general block policy.
            Require(draft!.Result.Status == PlanetWalkStatus.Held && draft.Result.Grounded &&
                SamePosition(draft.Result.State.Position, state.Position) && SamePosition(draft.Result.State.Velocity, default),
                "Captured return blocker did not preserve the grounded position with zero velocity.");
            _ = VerifyExactSlideMatrix(terrain, state, forward, right, "captured return");
            var after = world.Publication.Committed.Read();
            Require(ReferenceEquals(before.Root, after.Root) && before.Stamp == after.Stamp &&
                after.Root is VolumeWorldRoot { Player: { } actor } && SameState(actor, state),
                "Return planning changed committed Core authority or actor.");
            // Do not publish the movement draft. The real empty completion must preserve root/actor custody.
            cut = await exploration.SealAsync(BarrierKind.CommitResults, cancel.Token).ConfigureAwait(false);
            Require(exploration.Finish(cut).Status == BarrierStatus.Unchanged, "Return walking regression empty completion failed.");
            var completed = world.Publication.Committed.Read();
            Require(ReferenceEquals(before.Root, completed.Root) &&
                completed.Root is VolumeWorldRoot { Player: { } finalActor } && SameState(finalActor, state),
                "Return empty completion changed committed root or actor custody.");
            exploration.Drain(terrain);
        }
        Console.WriteLine("PASS: captured return walking query via public package API: Clear draft, grounded Held position and zero velocity, unchanged planning authority (2M/64). Historical flight, native walking and installed qualification remain open.");
    }
}
