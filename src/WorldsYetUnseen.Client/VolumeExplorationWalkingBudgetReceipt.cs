using System.Text;
using System.Text.Json;
using Groundwork.Core;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    private bool walkingBudgetReceiptAttempted;

    private WalkingBudgetCaptureResult ReportWalkingBudget(VolumeQueryStatus status, VolumeStreamingCoordinator terrain,
        PlanetWalkState state, BarrierStamp begin, int forward, int right, float angle,
        double speed, double x, double z, double divisor, TextWriter? output = null)
    {
        bool track = WalkingBudgetLifecycleEnabled;
        if (track) walkingBudgetLifecycle.Observe(status);
        if (!WalkingBudgetReceipt.TryClaim(ref walkingBudgetReceiptAttempted,
            volumeAurora?.PreviewCertifiedWalking == true, status)) return new(0, 0);
        WalkingBudgetCaptureResult result;
        try
        {
            var selection = _selection;
            var descriptor = Descriptor;
            var committed = _ports.Committed.Read();
            var root = committed.Root as VolumeWorldRoot;
            var currentView = terrain.View;
            var minimum = selection?.Minimum ?? default;
            var data = new WalkingBudgetReceiptData(
                WalkingBudgetVector.From(state.Position), WalkingBudgetVector.From(state.Velocity),
                WalkingBudgetVector.From(state.Heading), forward, right, _yaw,
                BitConverter.SingleToInt32Bits(_yaw), angle, BitConverter.SingleToInt32Bits(angle),
                speed, x, z, divisor, speed * x / divisor, speed * z / divisor,
                VolumeQueryLimits.Default.TriangleTests, VolumeQueryLimits.Default.Iterations,
                WalkingBudgetStamp.From(begin), WalkingBudgetStamp.From(committed.Stamp), _tick, _environmentTick,
                selection is not null, selection?.Descriptor == descriptor, terrain.WorldIdentity == descriptor.WorldId,
                descriptor.WorldId, descriptor.PlanetId, descriptor.Seed,
                descriptor.GeneratorVersion, descriptor.TerrainSchemaVersion, descriptor.MaterialCatalogVersion,
                descriptor.ParameterSha256, descriptor.RadiusMeters, descriptor.CellSizeMeters,
                new(minimum.X, minimum.Y, minimum.Z), selection?.Width ?? 0,
                selection is null ? 0 : selection.Requests.Length, selection?.SupportCells ?? 0, _fineBricks,
                WalkingBudgetView.From(currentView), _published.Generation, _published.TerrainRevision,
                WalkingBudgetView.From(_published.View), _published.PlanIdentity,
                new(_published.Minimum.X, _published.Minimum.Y, _published.Minimum.Z), _published.Width, root is not null,
                root?.Terrain == _published, root?.Player == state, committed.Stamp == begin,
                root?.Terrain.Generation ?? 0, root?.Terrain.TerrainRevision ?? 0);
            result = new(WalkingBudgetReceipt.TryWrite(data, output ?? Console.Out) ? 1 : 2, 0);
        }
        catch (Exception failure) { result = new(3, failure.HResult); }
        if (track) walkingBudgetLifecycle.Record(result);
        return result;
    }
}

internal readonly record struct WalkingBudgetCaptureResult(int Code, int HResult);

// Closed, scalar-only schema: never serialize engine roots, resources, requests or paths.
internal readonly record struct WalkingBudgetVector(double X, double Y, double Z)
{
    internal static WalkingBudgetVector From(PlanetVector value) => new(value.X, value.Y, value.Z);
    internal bool Finite => double.IsFinite(X) && double.IsFinite(Y) && double.IsFinite(Z);
}
internal readonly record struct WalkingBudgetBrick(long X, long Y, long Z);
internal readonly record struct WalkingBudgetStamp(ulong World, ulong Tick, int Kind, ulong Epoch, ulong Revision)
{
    internal static WalkingBudgetStamp From(BarrierStamp value) =>
        new(value.World.Value, value.Tick, (int)value.Kind, value.Epoch, value.Revision);
}
internal readonly record struct WalkingBudgetView(ulong RendererEpoch, ulong View, WalkingBudgetVector Origin, ulong FrameRevision)
{
    internal static WalkingBudgetView From(VolumeViewIdentity value) =>
        new(value.RendererEpoch, value.View, WalkingBudgetVector.From(value.Frame.Origin), value.Frame.Revision);
}
internal readonly record struct WalkingBudgetReceiptData(
    WalkingBudgetVector Position, WalkingBudgetVector Velocity, WalkingBudgetVector Heading,
    int RawForward, int RawRight, float Yaw, int YawBits, float Angle, int AngleBits,
    double Speed, double X, double Z, double Divisor, double FinalForward, double FinalRight,
    int TriangleTestLimit, int IterationLimit,
    WalkingBudgetStamp Begin, WalkingBudgetStamp Committed, ulong HostTick, ulong EnvironmentTick,
    bool SelectionAvailable, bool SelectionDescriptorMatchesHost, bool CoordinatorWorldMatchesHost,
    Guid WorldId, Guid PlanetId, ulong Seed, uint GeneratorVersion,
    uint TerrainSchemaVersion, uint MaterialCatalogVersion, string ParameterSha256,
    double RadiusMeters, double CellSizeMeters, WalkingBudgetBrick SelectionMinimum,
    int SelectionWidth, int SelectionBricks, int SupportCells, int FineBricks,
    WalkingBudgetView CurrentView, ulong PublishedGeneration, ulong PublishedTerrainRevision,
    WalkingBudgetView PublishedView, string PublishedPlanIdentity, WalkingBudgetBrick PublishedMinimum,
    int PublishedWidth, bool CommittedVolumeRootAvailable,
    bool CommittedTerrainMatchesPublished, bool CommittedPlayerMatchesPreState, bool CommittedStampMatchesBegin,
    ulong CommittedTerrainGeneration, ulong CommittedTerrainRevision)
{
    // Published plans are admitted against the coordinator's fixed descriptor. Keep
    // raw selection and published metadata separately even when this comparison fails.
    public bool SelectionMatchesPublished => SelectionAvailable && SelectionDescriptorMatchesHost &&
        CoordinatorWorldMatchesHost && SelectionMinimum == PublishedMinimum && SelectionWidth == PublishedWidth;
    public bool CurrentViewMatchesPublished => CurrentView == PublishedView;
    public bool QueryIdentityCoherent => SelectionMatchesPublished && CurrentViewMatchesPublished &&
        CommittedVolumeRootAvailable && CommittedTerrainMatchesPublished && CommittedPlayerMatchesPreState &&
        CommittedStampMatchesBegin;
}

internal static class WalkingBudgetReceipt
{
    internal const string Prefix = "WYU_WALKING_BUDGET_V1 ";
    internal const int MaximumLineBytes = 8192;

    // Called on the host owner; a failed write/capture also consumes the one lifetime attempt.
    internal static bool TryClaim(ref bool attempted, bool optedIn, VolumeQueryStatus status)
    {
        if (attempted || !optedIn || status != VolumeQueryStatus.BudgetExceeded) return false;
        attempted = true;
        return true;
    }

    internal static bool TryWrite(in WalkingBudgetReceiptData data, TextWriter output)
    {
        try
        {
            if (!data.Position.Finite || !data.Velocity.Finite || !data.Heading.Finite ||
                !data.CurrentView.Origin.Finite || !data.PublishedView.Origin.Finite ||
                !float.IsFinite(data.Yaw) || !float.IsFinite(data.Angle) ||
                data.YawBits != BitConverter.SingleToInt32Bits(data.Yaw) ||
                data.AngleBits != BitConverter.SingleToInt32Bits(data.Angle) ||
                !double.IsFinite(data.Speed) || !double.IsFinite(data.X) || !double.IsFinite(data.Z) ||
                !double.IsFinite(data.Divisor) || !double.IsFinite(data.FinalForward) || !double.IsFinite(data.FinalRight) ||
                !double.IsFinite(data.RadiusMeters) || !double.IsFinite(data.CellSizeMeters) ||
                data.ParameterSha256 is not { Length: 64 } || data.PublishedPlanIdentity is not { Length: 64 }) return false;
            foreach (char value in data.ParameterSha256) if (!Uri.IsHexDigit(value)) return false;
            foreach (char value in data.PublishedPlanIdentity) if (!Uri.IsHexDigit(value)) return false;
            string line = Prefix + JsonSerializer.Serialize(data);
            if (Encoding.UTF8.GetByteCount(line) + 2 > MaximumLineBytes) return false;
            output.WriteLine(line);
            return true;
        }
        catch (Exception) { return false; }
    }
}
