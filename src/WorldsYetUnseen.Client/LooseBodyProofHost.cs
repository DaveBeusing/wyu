using System.Collections.Immutable;
using Groundwork.Core;
using Groundwork.Voxels;
using Groundwork.Physics.Bepu;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

// A real single-threaded Core/terrain publication host shared with the executable, without a test framework dependency.
internal sealed class LooseBodyProofHost : IDisposable
{
    private static readonly PlanetDescriptor Descriptor = new(new Guid("00112233-4455-6677-8899-aabbccddeeff"),
        new Guid("10213243-5465-7687-98a9-bacbdcedfe0f"), 42, 1, 1, 1, new string('a', 64), 128);
    private readonly Clock clock = new();
    private readonly RuntimeSafetyAuthority runtime;
    private VolumeStreamingSelection selection;
    private readonly VolumeResources unit;
    private LooseBodyFleetOwner solver = null!;
    private VolumeFrameRegistration? frame;
    private ulong tick, generation, terrainRevision, frameSequence;
    private readonly SamplingCounter samples = new();
    private Source source = new(16);
    private readonly ReferencePlanet? planet;
    private readonly bool referenceMesh;
    internal static PlanetDescriptor InspectionDescriptor => Descriptor;
    internal long SourceSamples => Interlocked.Read(ref samples.Value);
    // TryRegisterFrame owns exactly one coordinator reader until this fixture disposes it.
    internal int InspectionOwnedReaders => frame is null ? 0 : 1;
    public WorldSafetyPorts World { get; }
    public VolumeStreamingCoordinator Terrain { get; }
    public LooseBodyFleet Fleet => solver.Fleet;
    public LooseBodyFleetStep Last { get; private set; }
    public BarrierOutcome LastOutcome { get; private set; }
    public bool LastAccepted { get; private set; }
    public int Copy(Span<LooseBodySnapshot> destination)
    {
        Check(Fleet.CopySnapshot(Fleet.Publication, destination, out var count), "Committed snapshot");
        return count;
    }
    public ulong GlobalTick => tick;

    public LooseBodyProofHost(bool projectedContact = true, ReferencePlanet? planet = null, PlanetVector focus = default, bool referenceMesh = false,
        bool bodyContacts = false)
    {
        // The default is a small flat fixture; a reference planet publishes the game's own terrain around the focus.
        this.planet = planet; this.referenceMesh = referenceMesh;
        var descriptor = planet?.Descriptor ?? Descriptor;
        source = new(16, 8, samples);
        var quota = new ResourceQuota(1, 16, new JobQuota(8, 4, 16, 16, 4, 8, 16, 65536, 65536, 65536),
            new DiagnosticQuota(1, 16384, 12, 32768, 4, 4, 64, 1024));
        quota = LooseBodyFleetOwner.WithPublicationQuota(quota);
        var budget = new ProcessResourceBudget(new ProcessResourceLimits(1, quota));
        var reservation = budget.TryReserveRuntime(quota) ?? throw new InvalidOperationException("Runtime reservation failed.");
        runtime = RuntimeSafetyAuthority.Create(clock, new RuntimeTimingLimits(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2)), reservation);
        Check(runtime.TryAllocateWorldId(out var id), "World ID");
        var worldQuota = quota with { OutstandingOperations = 8, Diagnostics = quota.Diagnostics with { EmergencyRecords = 9, EmergencyBytes = 28672 } };
        World = runtime.OpenWorld(id, worldQuota, new ContinuePolicy(), new CaveInventory(id) { FreeGround = true }, new ScopePolicy());
        selection = Select(descriptor, planet is null ? new(0, 0, 16) : focus);
        // Only the game's own terrain can be edited; the flat fixture has no stable edit baseline.
        const int EditSamples = 4096;
        unit = new(VolumeStreamingCoordinator.RequiredCpuBytes(selection, 10_000_000) + (planet is null ? 0 : 64L * EditSamples + 4096), 100, 20, 100, 1, 1, 1, selection.Requests.Length, 1);
        var baseline = unit.Retained + unit.Retained;
        baseline = baseline with { LeaseSlots = baseline.LeaseSlots + 16 };
        var limits = new VolumeStreamingLimits(baseline + unit + unit + unit + unit, baseline, unit, unit, unit, unit, 16, 16, 1024);
        Terrain = planet is null ? new(World, descriptor, limits) : new(World, planet.Field, limits, EditSamples);
        solver = new LooseBodyFleetOwner(Terrain, projectedContact, bodyContacts);
        if (planet is not null)
        {
            Check(Terrain.View.Frame.TryRebase(focus, out var near), "Planet frame");
            Terrain.ChangeView(near, Terrain.View.RendererEpoch);
        }
        Check(Terrain.ConfirmMask(Terrain.View), "Mask");
        ReplaceTerrain(16);
    }

    public bool Advance(bool paused = false, bool reject = false)
    {
        LastAccepted = false; Last = default;
        if (!paused)
        {
            var stamp = World.Publication.Committed.Read().Stamp;
            Last = solver.Prepare(stamp);
        }
        var proposal = Last.Proposal;
        if (!paused && Last.ReadStatus == VolumePhysicsReadStatus.Completed && proposal.IsValid &&
            Terrain.IsCurrentPhysicsTerrain(proposal.Stamp, proposal.Terrain))
        {
            var accepted = Commit(proposal, reject);
            if (accepted) Check(Fleet.TryAdopt(proposal, Terrain, LastOutcome), "Fleet adoption");
            else Fleet.Cancel(proposal);
            LastAccepted = accepted;
        }
        else { Fleet.Cancel(proposal); Commit(null); }
        Begin(); return LastAccepted;
    }
    public LooseBodyFleetProposal PreparePending() => solver.Prepare(World.Publication.Committed.Read().Stamp).Proposal;
    public void Rebase(PlanetLocalFrame next)
    {
        Commit(null); frame?.Dispose(); frame = null;
        Terrain.ChangeView(next, Terrain.View.RendererEpoch);
        ReplaceTerrain(source.Top);
        Check(Terrain.View.Frame == next, "Runtime rebase");
    }

    internal void RebaseInspection(PlanetLocalFrame next)
    {
        Commit(null); frame?.Dispose(); frame = null;
        Terrain.ChangeView(next, Terrain.View.RendererEpoch);
        ReplaceTerrain(source.Top, preserveRevision: true);
        Check(Terrain.View.Frame == next, "Inspector presentation rebase");
    }

    public void ReplaceTerrain(long top, int? halfWidth = null, bool preserveRevision = false, ushort? material = null)
    {
        if (tick != 0 && World.Publication.Committed.Read().Stamp.Kind == BarrierKind.BeginTick) Commit(null);
        frame?.Dispose(); frame = null;
        if (terrainRevision > 0) Terrain.ChangeView(Terrain.View.Frame, Terrain.View.RendererEpoch);
        Check(Terrain.ConfirmMask(Terrain.View), "Publication mask");
        source = new(top, halfWidth ?? source.HalfWidth, samples, material ?? source.Material);
        var nextRevision = terrainRevision == 0 ? 1 : preserveRevision ? terrainRevision : terrainRevision + 1;
        Check(Terrain.TryStage(VolumeWorkClass.Movement, selection, terrainRevision, nextRevision,
            10_000_000, unit, planet is null ? source : planet.Field, out var work) == VolumeAdmission.Accepted, "Terrain admission");
        using (work!)
        {
            Check(work!.Execute(), "Terrain execution"); generation = work.Generation;
            Empty(++tick, BarrierKind.BeginTick);
            var cut = Seal(tick, BarrierKind.CommitResults);
            var prepared = Terrain.TryPreparePublication(work.Generation, cut, []) ?? throw new InvalidOperationException("Terrain preparation");
            var result = World.Publication.Finalization.TryFinalize(prepared);
            Check(result.Status == BarrierStatus.Committed, "Terrain commit");
            Observer(result.Stamp!.Value); terrainRevision = nextRevision;
        }
        frame = Terrain.TryRegisterFrame(generation, Terrain.View, ++frameSequence) ?? throw new InvalidOperationException("Terrain frame");
        Check(Terrain.AcknowledgeFrame(frame), "Frame acknowledgement");
        Drain(); Begin();
    }

    /// <summary>Publishes unchanged terrain in another streaming window, as movement does.</summary>
    internal LatticeBrick WindowMinimum => selection.Minimum;
    internal void MoveWindow(PlanetVector center)
    {
        selection = Select(selection.Descriptor, center);
        ReplaceTerrain(source.Top, preserveRevision: true);
    }

    private VolumeStreamingSelection Select(PlanetDescriptor descriptor, PlanetVector center)
    {
        var window = VolumeStreamingSelection.Select(descriptor, center, new(1, 0, 0), width: 4);
        return referenceMesh ? LooseBodyReferenceMesh.Select(window) : window;
    }

    /// <summary>Publishes one real terrain edit between two physics ticks, as the game does.</summary>
    internal void Edit(LatticeCoordinate center, VolumeBrushOperation operation, ushort material) =>
        Edit(new(center.X - 1, center.Y - 1, center.Z - 1), new(center.X + 1, center.Y + 1, center.Z + 1), operation, material);
    internal void Edit(LatticeCoordinate minimum, LatticeCoordinate maximum, VolumeBrushOperation operation, ushort material)
    {
        var intent = new VolumeBrushIntent(tick, 1, terrainRevision, minimum, maximum, operation, material);
        Check(Terrain.SealEditTick(tick, selection.Descriptor, [intent]) == VolumeAdmission.Accepted, "Edit sealing");
        frame?.Dispose(); frame = null;
        Terrain.ChangeView(Terrain.View.Frame, Terrain.View.RendererEpoch);
        Check(Terrain.ConfirmMask(Terrain.View), "Edit mask");
        Check(Terrain.TryStageEdit(intent.Tick, intent.Id, selection, 10_000_000, unit, out var work) == VolumeAdmission.Accepted, "Edit admission");
        using (work!)
        {
            Check(work!.Execute(), "Edit execution"); generation = work.Generation;
            // The edit's own tick closes unchanged; a later cut publishes the finished geometry.
            Commit(null); Empty(++tick, BarrierKind.BeginTick);
            var cut = Seal(tick, BarrierKind.CommitResults);
            var prepared = Terrain.TryPreparePublication(work.Generation, cut, []) ?? throw new InvalidOperationException("Edit preparation");
            var result = World.Publication.Finalization.TryFinalize(prepared);
            Check(result.Status == BarrierStatus.Committed, "Edit commit");
            Observer(result.Stamp!.Value); terrainRevision++;
        }
        frame = Terrain.TryRegisterFrame(generation, Terrain.View, ++frameSequence) ?? throw new InvalidOperationException("Edit frame");
        Check(Terrain.AcknowledgeFrame(frame), "Edit frame acknowledgement");
        Drain(); Begin();
    }

    internal VolumeStreamingWork BeginInspectionPending()
    {
        frame?.Dispose(); frame = null;
        Terrain.ChangeView(Terrain.View.Frame, Terrain.View.RendererEpoch);
        Check(Terrain.ConfirmMask(Terrain.View), "Inspector pending mask");
        Check(Terrain.TryStage(VolumeWorkClass.Movement, selection, terrainRevision, terrainRevision + 1,
            10_000_000, unit, source, out var work) == VolumeAdmission.Accepted, "Inspector pending admission");
        Drain();
        return work!;
    }

    public void RevokeCoverage() => Terrain.ChangeView(Terrain.View.Frame, Terrain.View.RendererEpoch);

    public void RestoreCoverage()
    {
        Check(Terrain.ConfirmMask(Terrain.View), "Restored mask");
        ReplaceTerrain(source.Top);
    }

    private void Begin()
    {
        Empty(++tick, BarrierKind.BeginTick);
        _ = Terrain.BeginTick(World.Publication.Committed.Read().Stamp);
        Drain();
    }

    private bool Commit(LooseBodyFleetProposal? next, bool reject = false)
    {
        var candidates = SealValues(tick, BarrierKind.CommitResults);
        if (next is { } proposal)
        {
            if (reject)
            {
                // A canceled pending proposal cannot enter the Core participant transaction.
                Check(Fleet.Cancel(proposal), "Proposal cancellation");
                Check(!Fleet.TryStagePublication(candidates, proposal), "Canceled value stage was accepted");
            }
            else Check(Fleet.TryStagePublication(candidates, proposal), "Fleet value stage");
        }
        Check(World.Publication.ValuePreparation!.TryPrepare(candidates, World.Publication.Committed.Read().Root,
            World.State.Read().PendingFaultGeneration, [], default, out var prepared) == ValuePreparationStatus.Prepared,
            "Fleet value preparation");
        var result = World.Publication.ValueFinalization!.TryFinalize(prepared);
        Check(result.Status == (next is null || reject ? BarrierStatus.Unchanged : BarrierStatus.Committed), "Fleet value finalization");
        LastOutcome = result;
        Observer(result.Stamp!.Value); Drain();
        return next.HasValue && !reject;
    }

    private ValueCandidateSet SealValues(ulong at, BarrierKind kind)
    {
        var request = new BarrierRequest(World.Publication.Committed.Read().Stamp, at, kind);
        var drain = World.Publication.Borrow.CloseAndDrainAsync(request, World.CreateBorrowedDrainDeadline());
        Check(drain.IsCompletedSuccessfully && drain.Result == BorrowDrainStatus.Drained, "Synchronous value borrow drain");
        Check(World.Publication.ValueCandidates!.SealCandidates(request, out var candidates) == ValueCandidateSealStatus.Sealed,
            "Value candidates");
        return candidates;
    }

    private CandidateSet Seal(ulong at, BarrierKind kind)
    {
        var request = new BarrierRequest(World.Publication.Committed.Read().Stamp, at, kind);
        Check(World.Publication.Borrow.CloseAndDrainAsync(request, World.CreateBorrowedDrainDeadline()).AsTask().GetAwaiter().GetResult() == BorrowDrainStatus.Drained, "Borrow drain");
        var result = World.Publication.Candidates.SealCandidates(request);
        return result.Candidates ?? throw new InvalidOperationException("Seal failed.");
    }

    private void Empty(ulong at, BarrierKind kind)
    {
        var cut = Seal(at, kind);
        var prepared = World.Publication.Preparation.TryPrepare(new BarrierPublicationDraft(cut,
            World.Publication.Committed.Read().Root, World.State.Read().PendingFaultGeneration, []));
        Check(prepared.Publication is not null, "Empty preparation");
        var result = World.Publication.Finalization.TryFinalize(prepared.Publication!);
        Check(result.Status == BarrierStatus.Unchanged, "Empty publication");
    }

    private void Observer(BarrierStamp stamp) => Check(World.Publication.Observer.TryPublish(new(stamp,
        World.State.Read().PendingFaultGeneration, new ObserverRoot(stamp.World))) == ObserverPublication.Published, "Observer");
    private void Drain() { while (Terrain.TryReadEvent(out _)) { } }
    internal static void Check(bool success, string message) { if (!success) throw new InvalidOperationException(message); }
    public void Dispose()
    {
        frame?.Dispose(); solver.Dispose(); Terrain.Stop();
        var deadline = runtime.StopControl.RequestStop(HostStopReason.ExternalCancellation);
        clock.Advance(TimeSpan.FromSeconds(2)); _ = deadline.IsExpired(clock);
        Check(runtime.SettleStop() == ShutdownSettlement.Released, "Proof runtime settlement");
        Check(Terrain.Statistics is { Readers: 0, Generations: 0 } settled && settled.Used == default, "Proof terrain settlement");
    }

    private sealed class SamplingCounter { internal long Value; }
    private readonly record struct Source(long Top, int HalfWidth = 8, SamplingCounter? Counter = null, ushort Material = 1) : IPlanetBrickSource
    {
        public PlanetDescriptor Descriptor => LooseBodyProofHost.Descriptor;
        public long SampleDensity(LatticeCoordinate p)
        {
            if (Counter is not null) Interlocked.Increment(ref Counter.Value);
            return Math.Max(Math.Max(Math.Abs(p.X) - HalfWidth, Math.Abs(p.Y) - HalfWidth), Math.Max(14 - p.Z, p.Z - Top));
        }
        public ushort SampleMaterial(LatticeCoordinate p)
        {
            if (Counter is not null) Interlocked.Increment(ref Counter.Value);
            return Material;
        }
    }
    private sealed record ObserverRoot(WorldId World) : IWorldObserverState;
    private sealed class Clock : TimeProvider
    {
        private long time = TimeSpan.TicksPerSecond;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => time;
        internal void Advance(TimeSpan span) => time += span.Ticks;
    }
    private sealed class ContinuePolicy : IBarrierSupervisorPolicy
    {
        public ValueTask<SupervisorAction> DecideAsync(BarrierReviewRequest request, IFaultEvidenceReader evidence,
            CancellationToken cancellationToken) => ValueTask.FromResult(SupervisorAction.ContinueAtSafeBarrier);
    }
    private sealed record Scope(ImmutableArray<ResourceKey> ReadScopes, ImmutableArray<ResourceKey> CommandScopes) : IAdmittedJobScope;
    private sealed class ScopePolicy : IJobScopePolicy
    {
        public JobScopeAdmission ValidateAdmission(JobSubmission submission, in CommittedWorldView world) =>
            new(JobScopeStatus.Authorized, new Scope(submission.ReadScopes, submission.CommandScopes));
        public bool CanDispatch(IAdmittedJobScope scope, in CommittedWorldView world) => true;
        public JobScopeOverlap EvaluateOverlap(IAdmittedJobScope a, IAdmittedJobScope b, in CommittedWorldView world) => JobScopeOverlap.Independent;
    }
}
