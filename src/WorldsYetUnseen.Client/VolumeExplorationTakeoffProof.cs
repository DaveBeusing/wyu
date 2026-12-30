using Groundwork.Core;
using Groundwork.Diagnostics;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

internal static partial class GameHost
{
    internal static void VerifyTakeoffTerrainPrebuild()
    {
        var clock = new AuroraAdmissionClock();
        var timeout = TimeSpan.FromSeconds(2);
        var budget = new ProcessResourceBudget(new ProcessResourceLimits(1, RuntimeQuota));
        using var reservation = budget.TryReserveRuntime(RuntimeQuota)
            ?? throw new InvalidOperationException("Takeoff proof runtime reservation failed.");
        var runtime = RuntimeSafetyAuthority.Create(clock, new(timeout, timeout, timeout), reservation);
        var settlement = ShutdownSettlement.Pending;
        try
        {
            if (!runtime.TryAllocateWorldId(out var id))
                throw new InvalidOperationException("Takeoff proof world ID.");
            var world = runtime.OpenWorld(id, WorldQuota,
                new BarrierSupervisorPolicy(WorldQuota.Diagnostics.RequiredEvidenceRecords),
                new CaveInventory(id, InventoryState.Starter), new ExplorationJobScope());
            VolumeExploration.VerifyTakeoffTerrainPrebuild(world).GetAwaiter().GetResult();
        }
        finally
        {
            var deadline = runtime.StopControl.RequestStop(HostStopReason.ExternalCancellation);
            clock.Advance(timeout);
            _ = deadline.IsExpired(clock);
            settlement = runtime.SettleStop();
        }
        if (settlement != ShutdownSettlement.Released)
            throw new InvalidOperationException("Takeoff proof owner not released.");
    }
}

internal sealed partial class VolumeExploration
{
    internal static async Task VerifyTakeoffTerrainPrebuild(WorldSafetyPorts world)
    {
        var planet = new ReferencePlanet(new Guid("9b0b8cfe-00e1-42e7-b651-709edf108998"), 42);
        using var exploration = new VolumeExploration(world, planet, null!, null, null, null, null);
        using var terrain = exploration.CreateTerrain(restore: false);
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var token = cancel.Token;
        var foot = planet.FindSpawnCandidates().First();
        var takeoff = exploration.SelectTerrain(LandingFootprint.CoverageCenter(planet.Descriptor, foot), East, supportCells: LandingFootprint.SupportCells);
        Require(exploration.TryStageTakeoffTerrain(terrain, takeoff) is null, "Takeoff terrain was admitted before any publication.");

        Require(terrain.ConfirmMask(terrain.View), "Takeoff proof mask refused.");
        using (var walking = Stage(exploration.SelectTerrain(foot, East), 0))
        {
            Require(walking.Execute(token), "Takeoff proof walking terrain failed.");
            _ = await exploration.BeginAsync(token).ConfigureAwait(false);
            var cut = await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false);
            var prepared = terrain.TryPreparePublication(walking.Generation, cut, [])
                ?? throw new InvalidOperationException("Takeoff proof publication refused.");
            Require(exploration.Finish(cut, prepared).Status == BarrierStatus.Committed, "Takeoff proof commit failed.");
        }
        using (var lease = terrain.TryRead() ?? throw new InvalidOperationException("Takeoff proof terrain unavailable."))
            exploration._published = lease.Info;

        using var prebuilt = exploration.TryStageTakeoffTerrain(terrain, takeoff)
            ?? throw new InvalidOperationException("Takeoff terrain did not fit the streaming budget.");
        Require(prebuilt.Execute(token), "Takeoff prebuild failed.");
        var reused = Load(prebuilt);
        var cold = Load(null);
        Require(reused.Bricks.ToArray().All(static brick => brick.Reused) && reused.Meshes.ToArray().All(static mesh => mesh.Reused),
            "The takeoff load did not take over the prebuilt terrain.");
        Require(!cold.Bricks.ToArray().Any(static brick => brick.Reused), "The takeoff comparison reused terrain.");
        Require(reused.Bricks.ToArray().Select(static brick => brick with { ElapsedTicks = 0, Reused = false })
                .SequenceEqual(cold.Bricks.ToArray().Select(static brick => brick with { ElapsedTicks = 0 })) &&
            reused.Meshes.ToArray().Select(static mesh => mesh with { ElapsedTicks = 0, Reused = false })
                .SequenceEqual(cold.Meshes.ToArray().Select(static mesh => mesh with { ElapsedTicks = 0 })),
            "Prebuilt takeoff terrain differs from a full build.");
        Console.WriteLine("PASS: takeoff terrain prebuild stays in the streaming budget, survives the view change and matches a full build.");

        VolumeStreamingWorkDetailedProfile Load(VolumeStreamingWork? donor)
        {
            var view = terrain.ChangeView(terrain.View.Frame, terrain.View.RendererEpoch);
            Require(terrain.ConfirmMask(view), "Takeoff proof mask refused.");
            using var work = Stage(takeoff, 1);
            VolumeStreamingWorkDetailedProfile profile;
            Require(donor is null ? work.ExecuteDetailedProfiled(out profile, token) : work.ExecuteDetailedProfiled(donor, out profile, token),
                "Takeoff proof load failed.");
            return profile;
        }

        VolumeStreamingWork Stage(VolumeStreamingSelection selection, ulong revision) =>
            terrain.TryStage(VolumeWorkClass.Movement, selection, revision, 1, exploration.MeshBytes,
                exploration.Charge(selection), exploration.Field, out var work) == VolumeAdmission.Accepted && work is not null
                ? work : throw new InvalidOperationException("Takeoff proof admission refused.");
    }
}
