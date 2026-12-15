using System.Globalization;
using System.Text.Json;
using Groundwork.Core;
using Groundwork.Diagnostics;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

internal static partial class GameHost
{
    internal static void VerifyWalkingBudgetAdapter()
    {
        var clock = new AuroraAdmissionClock();
        var timeout = TimeSpan.FromSeconds(2);
        var budget = new ProcessResourceBudget(new ProcessResourceLimits(1, RuntimeQuota));
        using var reservation = budget.TryReserveRuntime(RuntimeQuota)
            ?? throw new InvalidOperationException("Budget adapter proof runtime reservation failed.");
        var runtime = RuntimeSafetyAuthority.Create(clock, new(timeout, timeout, timeout), reservation);
        var settlement = ShutdownSettlement.Pending;
        try
        {
            if (!runtime.TryAllocateWorldId(out var id)) throw new InvalidOperationException("Budget proof world ID.");
            var world = runtime.OpenWorld(id, WorldQuota,
                new BarrierSupervisorPolicy(WorldQuota.Diagnostics.RequiredEvidenceRecords),
                new CaveInventory(id, InventoryState.Starter), new ExplorationJobScope());
            VolumeExploration.VerifyWalkingBudgetAdapter(world).GetAwaiter().GetResult();
        }
        finally
        {
            var deadline = runtime.StopControl.RequestStop(HostStopReason.ExternalCancellation);
            clock.Advance(timeout); _ = deadline.IsExpired(clock); settlement = runtime.SettleStop();
        }
        if (settlement != ShutdownSettlement.Released) throw new InvalidOperationException("Budget proof owner not released.");
    }
}

internal sealed partial class VolumeExploration
{
    internal static async Task VerifyWalkingBudgetAdapter(WorldSafetyPorts world)
    {
        var planet = new ReferencePlanet(new Guid("64bba24a-9e49-4414-b864-b7fd0ae0922f"), 42);
        using var exploration = new VolumeExploration(world, planet, null!, null, null, null, null, true,
            volumeAurora: new(FreeTestWorld: true, PreviewCertifiedWalking: true));
        using var terrain = exploration.CreateTerrain();
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var candidate = planet.FindSpawnCandidates().First();
        var selection = exploration.SelectTerrain(candidate, East);
        var frame = terrain.View.Frame;
        if (frame.TryRebase(candidate, out var rebased)) frame = rebased;
        var view = terrain.ChangeView(frame, 1);
        Require(terrain.ConfirmMask(view), "Budget proof mask refused.");
        Require(terrain.TryStage(VolumeWorkClass.Movement, selection, 0, 1, exploration.MeshBytes,
            exploration.Charge(selection), planet.Field, out var work) == VolumeAdmission.Accepted && work is not null,
            "Budget proof generation refused.");
        using (var owned = work!)
        {
            Require(owned.Execute(cancel.Token), "Budget proof generation failed.");
            _ = await exploration.BeginAsync(cancel.Token).ConfigureAwait(false);
            var cut = await exploration.SealAsync(BarrierKind.CommitResults, cancel.Token).ConfigureAwait(false);
            var prepared = terrain.TryPreparePublication(owned.Generation, cut, [])
                ?? throw new InvalidOperationException("Budget proof terrain preparation refused.");
            Require(exploration.Finish(cut, prepared).Status == BarrierStatus.Committed, "Budget proof terrain commit.");
            using var registration = terrain.TryRegisterFrame(owned.Generation, view, 1)
                ?? throw new InvalidOperationException("Budget proof registration refused.");
            Require(terrain.AcknowledgeFrame(registration), "Budget proof frame ack refused.");
            exploration.Drain(terrain);
            Require(planet.TryConfirmSpawn(terrain, candidate, out var site), "Budget proof spawn refused.");
            var state = new PlanetWalkState(site.Foot, East, default);
            exploration._selection = selection;
            exploration._fineBricks = selection.Requests.Length;
            exploration._published = site.Terrain;
            var begin = await exploration.BeginAsync(cancel.Token).ConfigureAwait(false);
            _ = terrain.BeginTick(begin);
            var movement = terrain.TryPlanMovement(state, 0, 0, VolumeWalkingPolicy.CertifiedHorizontalBlock, out var actualStatus)
                ?? throw new InvalidOperationException($"Budget proof real idle refused ({actualStatus}).");
            cut = await exploration.SealAsync(BarrierKind.CommitResults, cancel.Token).ConfigureAwait(false);
            prepared = terrain.TryPrepareMovement(movement, cut, [])
                ?? throw new InvalidOperationException("Budget proof idle preparation refused.");
            Require(exploration.Finish(cut, prepared).Status == BarrierStatus.Committed, "Budget proof idle commit.");
            exploration.Drain(terrain); state = movement.Result.State;
            begin = await exploration.BeginAsync(cancel.Token).ConfigureAwait(false); _ = terrain.BeginTick(begin);
            exploration._yaw = (float)(3 * Math.PI / 4);
            var before = world.Publication.Committed.Read();
            var beforeStatistics = terrain.Statistics;
            using var output = new StringWriter(CultureInfo.InvariantCulture);
            var result = exploration.ReportWalkingBudget(VolumeQueryStatus.BudgetExceeded, terrain, state, begin,
                1, 0, exploration._yaw, 1, Math.Cos(exploration._yaw), Math.Sin(exploration._yaw), 1, output);
            Require(result.Code == 1, $"Full adapter produced no receipt: code={result.Code} hr={result.HResult}.");
            var text = output.ToString();
            Require(text.StartsWith(WalkingBudgetReceipt.Prefix, StringComparison.Ordinal) &&
                text.Count(value => value == '\n') == 1, "Full adapter output was not exactly one record.");
            using var json = JsonDocument.Parse(text[WalkingBudgetReceipt.Prefix.Length..]);
            Require(json.RootElement.GetProperty("PublishedPlanIdentity").GetString() == site.Terrain.PlanIdentity &&
                json.RootElement.GetProperty("QueryIdentityCoherent").GetBoolean() &&
                json.RootElement.GetProperty("YawBits").GetInt32() == BitConverter.SingleToInt32Bits(exploration._yaw),
                "Full adapter lost real publication coherence or exact input.");
            Require(world.Publication.Committed.Read() == before && terrain.Statistics == beforeStatistics,
                "Diagnostic adapter changed real Core or terrain state.");
            Require(exploration.ReportWalkingBudget(VolumeQueryStatus.BudgetExceeded, terrain, state, begin,
                1, 0, exploration._yaw, 1, Math.Cos(exploration._yaw), Math.Sin(exploration._yaw), 1, output).Code == 0 &&
                output.ToString() == text, "Full adapter emitted twice.");
        }
        static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
