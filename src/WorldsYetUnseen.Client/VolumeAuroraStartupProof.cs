using Groundwork.Core;
using Groundwork.Diagnostics;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

internal static partial class GameHost
{
    // Real runtime/world and the production exploration setup, without initializing a window,
    // renderer, generation job or native device. This checks pre-work admission, not rendering.
    internal static void VerifyAuroraStartupAdmission()
    {
        var clock = new AuroraAdmissionClock();
        var timeout = TimeSpan.FromSeconds(2);
        var budget = new ProcessResourceBudget(new ProcessResourceLimits(1, RuntimeQuota));
        using var reservation = budget.TryReserveRuntime(RuntimeQuota)
            ?? throw new InvalidOperationException("Aurora startup proof runtime reservation failed.");
        var runtime = RuntimeSafetyAuthority.Create(clock, new(timeout, timeout, timeout), reservation);
        var settlement = ShutdownSettlement.Pending;
        try
        {
            if (!runtime.TryAllocateWorldId(out var id))
                throw new InvalidOperationException("Aurora startup proof world allocation failed.");
            var world = runtime.OpenWorld(id, WorldQuota,
                new BarrierSupervisorPolicy(WorldQuota.Diagnostics.RequiredEvidenceRecords),
                new CaveInventory(id, InventoryState.Starter), new ExplorationJobScope());
            VolumeExploration.VerifyAuroraStartupAdmission(world);
        }
        finally
        {
            var deadline = runtime.StopControl.RequestStop(HostStopReason.ExternalCancellation);
            clock.Advance(timeout);
            _ = deadline.IsExpired(clock);
            settlement = runtime.SettleStop();
        }
        if (settlement != ShutdownSettlement.Released)
            throw new InvalidOperationException("Aurora startup proof did not settle its real runtime reservation.");
    }

    private sealed class AuroraAdmissionClock : TimeProvider
    {
        private long _time = TimeSpan.TicksPerSecond;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => _time;
        internal void Advance(TimeSpan span) => _time += span.Ticks;
    }
}

internal sealed partial class VolumeExploration
{
    internal static void VerifyAuroraStartupAdmission(WorldSafetyPorts world)
    {
        var planet = new ReferencePlanet(new Guid("64bba24a-9e49-4414-b864-b7fd0ae0922f"), 42);
        // None of the exercised production setup/admission functions reads the UI parameter.
        var exploration = new VolumeExploration(world, planet, null!, null, null, null, null,
            volumeAurora: new VolumeAuroraOptions());
        using var terrain = exploration.CreateTerrain();
        var selection = exploration.SelectTerrain(new(16, ReferencePlanet.RadiusMeters, 16), East);
        var credits = exploration.Charge(selection);
        if (selection.Requests.Length != 64 || credits.LeaseSlots != selection.Requests.Length)
            throw new InvalidOperationException("Aurora startup did not reserve all actual brick leases.");
        var ordinary = VolumeStreamingSelection.Select(planet.Descriptor,
            new PlanetVector(16, ReferencePlanet.RadiusMeters, 16), East);
        if (exploration.Charge(ordinary).LeaseSlots != 64)
            throw new InvalidOperationException("Ordinary 64-brick lease accounting changed.");
        // Accounting regression only: do not admit this wider selection against compact-profile quotas.
        var wide = VolumeStreamingSelection.Select(planet.Descriptor,
            new PlanetVector(16, ReferencePlanet.RadiusMeters, 16), East, width: 8).WithFineMeshes();
        if (wide.Requests.Length != 512 || exploration.Charge(wide).LeaseSlots != wide.Requests.Length)
            throw new InvalidOperationException("Wider 512-brick selection no longer charges every actual lease.");

        if (!terrain.ConfirmMask(terrain.View))
            throw new InvalidOperationException("Aurora CPU startup proof mask was rejected.");
        var before = terrain.Statistics;
        Reject(credits with { LeaseSlots = selection.Requests.Length - 1 }, planet.Field, "one missing brick lease");
        Reject(credits with { CpuBytes = terrain.RequiredEditableCpuBytes(selection, exploration.MeshBytes) - 1 },
            planet.Field, "one missing editable CPU byte");
        Reject(credits, new ReferencePlanet(planet.Descriptor.WorldId, planet.Descriptor.Seed).Field,
            "equal descriptor with different editable source reference");
        if (terrain.Statistics.Used != before.Used || terrain.Statistics.Generations != before.Generations)
            throw new InvalidOperationException("Rejected startup attempts retained terrain charges.");
        var result = terrain.TryStage(VolumeWorkClass.Movement, selection, 0, 1,
            exploration.MeshBytes, credits, planet.Field, out var work);
        using (work)
        {
            if (result != VolumeAdmission.Accepted || work is null)
                throw new InvalidOperationException($"Production Aurora startup admission failed ({result}).");
        }
        if (terrain.Statistics.Used != before.Used)
            throw new InvalidOperationException("Cancelled CPU startup work retained its reservation.");

        void Reject(VolumeResources resources, IPlanetBrickSource source, string reason)
        {
            var admission = terrain.TryStage(VolumeWorkClass.Movement, selection, 0, 1,
                exploration.MeshBytes, resources, source, out var rejected);
            using (rejected)
                if (admission != VolumeAdmission.Invalid || rejected is not null)
                    throw new InvalidOperationException($"Startup negative control was not Invalid: {reason} ({admission}).");
        }
    }
}
