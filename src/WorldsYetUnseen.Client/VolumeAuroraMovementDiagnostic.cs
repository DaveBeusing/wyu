using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using Groundwork.Core;
using Groundwork.Diagnostics;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

internal static partial class GameHost
{
    // One representative seed, not a replay of an actual save. No render/provider/device is created.
    internal static int RunVolumeAuroraMovementDiagnostic(ulong seed, bool settleSequence = false)
    {
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var token = cancellation.Token;
        var report = new Dictionary<string, object?>
        {
            ["schema"] = "wyu.volume-aurora-movement-diagnostic.v1",
            ["seed"] = seed, ["actualSaveReplay"] = false, ["nativeProvider"] = false,
            ["mode"] = settleSequence ? "bounded-committed-settle-sequence" : "single-step",
            ["timingQualification"] = false, ["maximumSeconds"] = 90,
            ["expectedPackage"] = "0.1.0-dev.48814834145.1",
            ["verifiedConsumerSource"] = "59e6b5d4822f1b959e4aa5a4bbaf4b2a9029177b",
        };
        var assembly = typeof(VolumeStreamingCoordinator).Assembly;
        report["actualHostRuntime"] = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription;
        report["actualEnvironmentVersion"] = Environment.Version.ToString();
        report["processArchitecture"] = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString();
        report["actualEngineInformationalVersion"] = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        report["actualEngineSha256"] = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(assembly.Location)));
        var clock = new AuroraAdmissionClock();
        var timeout = TimeSpan.FromSeconds(2);
        var budget = new ProcessResourceBudget(new ProcessResourceLimits(1, RuntimeQuota));
        using var reservation = budget.TryReserveRuntime(RuntimeQuota)
            ?? throw new InvalidOperationException("Movement diagnostic runtime reservation failed.");
        var runtime = RuntimeSafetyAuthority.Create(clock, new(timeout, timeout, timeout), reservation);
        Exception? failure = null;
        try
        {
            token.ThrowIfCancellationRequested();
            if (!runtime.TryAllocateWorldId(out var id)) throw new InvalidOperationException("Diagnostic world allocation failed.");
            var world = runtime.OpenWorld(id, WorldQuota,
                new BarrierSupervisorPolicy(WorldQuota.Diagnostics.RequiredEvidenceRecords),
                new CaveInventory(id, InventoryState.Starter), new ExplorationJobScope());
            VolumeExploration.CaptureAuroraMovementDiagnostic(world, seed, report, settleSequence, token);
            report["outcome"] = "CAPTURED_NOT_QUALIFIED";
        }
        catch (Exception error)
        {
            failure = error;
            report["outcome"] = "FAILED_RETAINED_PARTIAL";
            report["failure"] = error.ToString();
        }
        finally
        {
            var deadline = runtime.StopControl.RequestStop(HostStopReason.ExternalCancellation);
            clock.Advance(timeout);
            _ = deadline.IsExpired(clock);
            report["runtimeSettlement"] = runtime.SettleStop().ToString();
        }
        report["runtimeReleased"] = Equals(report["runtimeSettlement"], ShutdownSettlement.Released.ToString());
        Console.WriteLine(JsonSerializer.Serialize(report));
        return failure is null && Equals(report["runtimeReleased"], true) ? 0 : 1;
    }
}

internal sealed partial class VolumeExploration
{
    internal static void CaptureAuroraMovementDiagnostic(WorldSafetyPorts world, ulong seed,
        Dictionary<string, object?> report, bool settleSequence, CancellationToken token)
    {
        var planet = new ReferencePlanet(new Guid("64bba24a-9e49-4414-b864-b7fd0ae0922f"), seed);
        var exploration = new VolumeExploration(world, planet, null!, null, null, null, null,
            volumeAurora: new VolumeAuroraOptions());
        using var terrain = exploration.CreateTerrain();
        VolumeFrameRegistration? frame = null;
        VolumeStreamingLease? lease = null;
        try
        {
            token.ThrowIfCancellationRequested();
            var candidate = planet.FindSpawnCandidates().First();
            var selection = exploration.SelectTerrain(candidate, East);
            report["requestCount"] = selection.Requests.Length;
            report["meshRegionCount"] = selection.MeshCount;
            report["meshBudgetBytes"] = exploration.MeshBytes;
            report["candidate"] = Point(candidate);
            Check(terrain.ConfirmMask(terrain.View), "Initial mask");
            var admission = terrain.TryStage(VolumeWorkClass.Movement, selection, 0, 1,
                exploration.MeshBytes, exploration.Charge(selection), planet.Field, out var work);
            report["admission"] = admission.ToString();
            Check(admission == VolumeAdmission.Accepted && work is not null, "Initial admission");
            using (work!)
            {
                Check(work!.Execute(token), "Initial generation execution");
                report["generationExecutionCompleted"] = true;
                report["workGeneration"] = work.Generation;
                report["precommitGeometryTelemetry"] = "UNAVAILABLE_PUBLIC_API";
                Empty(1, BarrierKind.BeginTick);
                var cut = Seal(1, BarrierKind.CommitResults);
                var prepared = terrain.TryPreparePublication(work.Generation, cut, [])
                    ?? throw new InvalidOperationException("Initial terrain preparation failed.");
                var committed = world.Publication.Finalization.TryFinalize(prepared);
                Check(committed.Status == BarrierStatus.Committed && committed.Stamp.HasValue, "Initial commit");
                Observer(committed.Stamp!.Value);
                lease = terrain.TryRead() ?? throw new InvalidOperationException("No current retained terrain lease.");
                report["generation"] = lease.Info.Generation;
                report["terrainRevision"] = lease.Info.TerrainRevision;
                report["planIdentity"] = lease.Info.PlanIdentity;
                report["rendererEpoch"] = lease.Info.View.RendererEpoch;
                long triangleCount = 0;
                foreach (var mesh in lease.Meshes) triangleCount = checked(triangleCount + mesh.Triangles.Length);
                report["actualTriangleCount"] = triangleCount;
                if (lease.TryGetOpticalCoverage(out var opticalCoverage) && opticalCoverage is not null)
                {
                    report["fineMinimum"] = new long[] { opticalCoverage.FineMinimum.X, opticalCoverage.FineMinimum.Y, opticalCoverage.FineMinimum.Z };
                    report["fineMaximum"] = new long[] { opticalCoverage.FineMaximum.X, opticalCoverage.FineMaximum.Y, opticalCoverage.FineMaximum.Z };
                    report["meshOuterRadiusMeters"] = opticalCoverage.MeshOuterRadiusMeters;
                }
                else
                {
                    report["fineMinimum"] = "UNAVAILABLE_OPTICAL_COVERAGE";
                    report["fineMaximum"] = "UNAVAILABLE_OPTICAL_COVERAGE";
                    report["meshOuterRadiusMeters"] = "UNAVAILABLE_OPTICAL_COVERAGE";
                }
                frame = terrain.TryRegisterFrame(work.Generation, terrain.View, 1);
                Check(frame is not null && terrain.AcknowledgeFrame(frame), "CPU fixture frame registration");
            }
            Empty(2, BarrierKind.BeginTick);
            Check(terrain.BeginTick(world.Publication.Committed.Read().Stamp), "Movement BeginTick");
            Check(planet.TryConfirmSpawn(terrain, candidate, out var spawn), "First candidate collision-confirmed spawn");
            var state = new PlanetWalkState(spawn.Foot, East, default);
            report["spawnFoot"] = Point(state.Position);
            var radius = Math.Sqrt(state.Position.X * state.Position.X + state.Position.Y * state.Position.Y + state.Position.Z * state.Position.Z);
            var up = new PlanetVector(state.Position.X / radius, state.Position.Y / radius, state.Position.Z / radius);
            PlanetVector Offset(double distance) => new(state.Position.X + up.X * distance,
                state.Position.Y + up.Y * distance, state.Position.Z + up.Z * distance);
            var body = new VolumeCapsule(Offset(PlanetSurfaceWalker.BodyRadius),
                Offset(PlanetSurfaceWalker.BodyHeight - PlanetSurfaceWalker.BodyRadius), PlanetSurfaceWalker.BodyRadius);
            var supportDelta = new PlanetVector(-up.X * .02, -up.Y * .02, -up.Z * .02);
            report["bodyA"] = Point(body.A); report["bodyB"] = Point(body.B); report["bodyRadius"] = body.Radius;
            report["supportDisplacement"] = Point(supportDelta);
            report["walkingForward"] = 1d; report["walkingRight"] = 0d;
            var queries = new List<Dictionary<string, object?>>(); report["queries"] = queries;
            if (settleSequence)
            {
                RunSequence();
                return;
            }
            bool hitTriangleCap = false;
            Capture("default-clearance", default, VolumeQueryLimits.Default);
            Capture("default-support", supportDelta, VolumeQueryLimits.Default);
            // Representative tangent input, labelled separately from the authoritative walker,
            // which may project travel onto the returned support normal before its own sweep.
            var headingDot = state.Heading.X * up.X + state.Heading.Y * up.Y + state.Heading.Z * up.Z;
            var tx = state.Heading.X - up.X * headingDot;
            var ty = state.Heading.Y - up.Y * headingDot;
            var tz = state.Heading.Z - up.Z * headingDot;
            var tangentLength = Math.Sqrt(tx * tx + ty * ty + tz * tz);
            var step = PlanetSurfaceWalker.WalkSpeed * PlanetSurfaceWalker.StepSeconds / tangentLength;
            var tangentDelta = new PlanetVector(tx * step, ty * step, tz * step);
            report["representativeTangentDisplacement"] = Point(tangentDelta);
            Capture("default-representative-tangent", tangentDelta, VolumeQueryLimits.Default);
            token.ThrowIfCancellationRequested();
            var baseline = terrain.TryPlanMovement(state, 1, 0, out var baselineStatus);
            report["defaultMovementStatus"] = baselineStatus.ToString();
            report["defaultMovementDraft"] = baseline is not null;
            report["movementTriangleTests"] = "UNAVAILABLE_PUBLIC_API";
            report["iterationCount"] = "UNAVAILABLE_PUBLIC_API";
            report["terminalTrace"] = "UNAVAILABLE_PUBLIC_API";
            // Optional control is diagnostic only, never persisted or supplied to production walking.
            if (hitTriangleCap)
            {
                var control = new VolumeQueryLimits(16_000_000, VolumeQueryLimits.Default.Iterations);
                Capture("diagnostic-higher-triangle-clearance", default, control);
                Capture("diagnostic-higher-triangle-support", supportDelta, control);
                Capture("diagnostic-higher-triangle-representative-tangent", tangentDelta, control);
                token.ThrowIfCancellationRequested();
                var draft = terrain.TryPlanMovement(state, 1, 0, out var status, control);
                report["diagnosticHigherMovementStatus"] = status.ToString();
                report["diagnosticHigherMovementDraft"] = draft is not null;
            }
            else report["diagnosticHigherControl"] = "NOT_RUN_BASELINE_SWEEPS_DID_NOT_HIT_TRIANGLE_CAP";

            void RunSequence()
            {
                var ticks = new List<Dictionary<string, object?>>(); report["ticks"] = ticks;
                report["maximumSettleTicks"] = 64; report["maximumForwardTicks"] = 16;
                report["constructionBlocks"] = 0;
                report["movementTriangleTests"] = "UNAVAILABLE_PUBLIC_API";
                report["iterationCount"] = "UNAVAILABLE_PUBLIC_API";
                report["terminalTrace"] = "UNAVAILABLE_PUBLIC_API";
                bool settled = false;
                ulong coreTick = 2;
                for (int index = 0; index < 80; index++)
                {
                    token.ThrowIfCancellationRequested();
                    if (index == 64 && !settled)
                    {
                        report["sequenceStop"] = "NO_FORWARD_NOT_GROUNDED_AND_STATIONARY_AFTER_64";
                        return;
                    }
                    lease?.Dispose(); lease = null;
                    var before = state;
                    var input = index < 64 ? 0d : 1d;
                    var proposal = terrain.TryPlanMovement(before, input, 0, out var status);
                    var row = new Dictionary<string, object?>
                    {
                        ["index"] = index, ["coreTick"] = coreTick, ["phase"] = index < 64 ? "settle" : "forward",
                        ["beforePosition"] = Point(before.Position), ["beforeVelocity"] = Point(before.Velocity),
                        ["beforeHeading"] = Point(before.Heading), ["forward"] = input, ["right"] = 0d,
                        ["status"] = status.ToString(), ["draft"] = proposal is not null,
                        ["triangleLimit"] = VolumeQueryLimits.Default.TriangleTests,
                        ["iterationLimit"] = VolumeQueryLimits.Default.Iterations,
                        ["triangleTests"] = "UNAVAILABLE_PUBLIC_API",
                    };
                    ticks.Add(row);
                    if (status != VolumeQueryStatus.Clear || proposal is null)
                    {
                        report["sequenceStop"] = "FIRST_NON_CLEAR_OR_MISSING_DRAFT";
                        report["failureIndex"] = index;
                        lease = terrain.TryRead() ?? throw new InvalidOperationException("Failure-state lease unavailable.");
                        CaptureFailure(before, input);
                        lease.Dispose(); lease = null;
                        var cut = Seal(coreTick, BarrierKind.CommitResults);
                        var unchanged = world.Publication.Preparation.TryPrepare(new BarrierPublicationDraft(cut,
                            world.Publication.Committed.Read().Root, world.State.Read().PendingFaultGeneration, []));
                        Check(unchanged.Publication is not null, "Failed tick unchanged preparation");
                        var failedTick = world.Publication.Finalization.TryFinalize(unchanged.Publication!);
                        Check(failedTick.Status == BarrierStatus.Unchanged, "Failed tick unchanged finalization");
                        Observer(failedTick.Stamp!.Value);
                        row["commitStatus"] = failedTick.Status.ToString();
                        row["afterPosition"] = Point(before.Position); row["afterVelocity"] = Point(before.Velocity);
                        return;
                    }
                    var candidates = Seal(coreTick, BarrierKind.CommitResults);
                    var publication = terrain.TryPrepareMovement(proposal, candidates, [])
                        ?? throw new InvalidOperationException("Actual movement preparation rejected the sequence draft.");
                    var outcome = world.Publication.Finalization.TryFinalize(publication);
                    row["commitStatus"] = outcome.Status.ToString();
                    Check(outcome.Status == BarrierStatus.Committed && outcome.Stamp.HasValue, "Actual movement finalization");
                    var committedStamp = outcome.Stamp ?? throw new InvalidOperationException("Movement commit stamp missing.");
                    Observer(committedStamp);
                    var committedRoot = world.Publication.Committed.Read().Root as VolumeWorldRoot;
                    Check(committedRoot?.Player == proposal.Result.State, "Committed player equals proposal");
                    state = committedRoot!.Player!.Value;
                    row["afterPosition"] = Point(state.Position); row["afterVelocity"] = Point(state.Velocity);
                    row["grounded"] = proposal.Result.Grounded;
                    row["commitTick"] = committedStamp.Tick;
                    row["commitKind"] = committedStamp.Kind.ToString();
                    lease = terrain.TryRead() ?? throw new InvalidOperationException("Post-commit lease unavailable.");
                    Check(lease.Info.Generation == frame!.Info.Generation, "Sequence retained the same generation");
                    row["generation"] = lease.Info.Generation;
                    if (index == 63)
                    {
                        settled = proposal.Result.Grounded && state.Velocity == default;
                        report["settledAfter64"] = settled;
                    }
                    lease.Dispose(); lease = null;
                    if (index == 79 || index == 63 && !settled) continue;
                    coreTick++;
                    Empty(coreTick, BarrierKind.BeginTick);
                    // As in the production loop, a new frame acknowledgement is consumed only
                    // when one is pending; an already-open movement gate remains authoritative.
                    row["nextBeginConsumedFrameAcknowledgement"] = terrain.BeginTick(world.Publication.Committed.Read().Stamp);
                }
                report["sequenceStop"] = "COMPLETED_64_SETTLE_AND_16_FORWARD";
            }

            void CaptureFailure(PlanetWalkState before, double input)
            {
                var failureQueries = new List<Dictionary<string, object?>>(); report["failureQueries"] = failureQueries;
                var currentBody = ConstructionCollision.Body(before);
                var length = Math.Sqrt(before.Position.X * before.Position.X + before.Position.Y * before.Position.Y + before.Position.Z * before.Position.Z);
                var axis = new PlanetVector(before.Position.X / length, before.Position.Y / length, before.Position.Z / length);
                var support = new PlanetVector(-axis.X * .02, -axis.Y * .02, -axis.Z * .02);
                var headingDot = before.Heading.X * axis.X + before.Heading.Y * axis.Y + before.Heading.Z * axis.Z;
                var tangent = new PlanetVector(before.Heading.X - axis.X * headingDot,
                    before.Heading.Y - axis.Y * headingDot, before.Heading.Z - axis.Z * headingDot);
                var tangentLength = Math.Sqrt(tangent.X * tangent.X + tangent.Y * tangent.Y + tangent.Z * tangent.Z);
                var distance = input * PlanetSurfaceWalker.WalkSpeed * PlanetSurfaceWalker.StepSeconds / tangentLength;
                var representative = new PlanetVector(tangent.X * distance, tangent.Y * distance, tangent.Z * distance);
                bool observedCap = false;
                Query("default-failed-state-clearance", default, VolumeQueryLimits.Default);
                Query("default-failed-state-support", support, VolumeQueryLimits.Default);
                if (input != 0) Query("default-failed-state-representative-tangent", representative, VolumeQueryLimits.Default);
                if (observedCap)
                {
                    var control = new VolumeQueryLimits(16_000_000, VolumeQueryLimits.Default.Iterations);
                    Query("diagnostic-higher-failed-state-clearance", default, control);
                    Query("diagnostic-higher-failed-state-support", support, control);
                    token.ThrowIfCancellationRequested();
                    var higher = terrain.TryPlanMovement(before, input, 0, out var higherStatus, control);
                    report["diagnosticHigherMovementStatus"] = higherStatus.ToString();
                    report["diagnosticHigherMovementDraft"] = higher is not null;
                }
                else report["diagnosticHigherControl"] = "NOT_RUN_NO_STANDALONE_TRIANGLE_CAP_OBSERVED";

                void Query(string label, PlanetVector delta, VolumeQueryLimits limits)
                {
                    token.ThrowIfCancellationRequested();
                    var result = lease!.Sweep(currentBody, delta, limits);
                    var cap = result.Status == VolumeQueryStatus.BudgetExceeded && result.TriangleTests == limits.TriangleTests;
                    if (label.StartsWith("default-", StringComparison.Ordinal)) observedCap |= cap;
                    failureQueries.Add(new()
                    {
                        ["label"] = label, ["bodyA"] = Point(currentBody.A), ["bodyB"] = Point(currentBody.B),
                        ["radius"] = currentBody.Radius, ["displacement"] = Point(delta), ["status"] = result.Status.ToString(),
                        ["fraction"] = result.Fraction, ["triangleTests"] = result.TriangleTests,
                        ["triangleLimit"] = limits.TriangleTests, ["iterationLimit"] = limits.Iterations,
                        ["hitTriangleCounterCap"] = cap, ["iterationCount"] = "UNAVAILABLE_PUBLIC_API",
                    });
                }
            }

            void Capture(string label, PlanetVector delta, VolumeQueryLimits limits)
            {
                token.ThrowIfCancellationRequested();
                var result = lease!.Sweep(body, delta, limits);
                var cap = result.Status == VolumeQueryStatus.BudgetExceeded && result.TriangleTests == limits.TriangleTests;
                if (label.StartsWith("default-", StringComparison.Ordinal)) hitTriangleCap |= cap;
                queries.Add(new()
                {
                    ["label"] = label, ["status"] = result.Status.ToString(), ["triangleTests"] = result.TriangleTests,
                    ["triangleLimit"] = limits.TriangleTests, ["iterationLimit"] = limits.Iterations,
                    ["displacement"] = Point(delta),
                    ["fraction"] = result.Fraction, ["hitTriangleCounterCap"] = cap,
                    ["iterationCount"] = "UNAVAILABLE_PUBLIC_API",
                });
            }
        }
        finally
        {
            lease?.Dispose(); frame?.Dispose(); terrain.Stop();
            var released = terrain.Statistics;
            report["cleanupReaders"] = released.Readers;
            report["cleanupGenerations"] = released.Generations;
            report["cleanupCpuBytes"] = released.Used.CpuBytes;
            report["cleanupLeaseSlots"] = released.Used.LeaseSlots;
        }

        CandidateSet Seal(ulong tick, BarrierKind kind)
        {
            token.ThrowIfCancellationRequested();
            var request = new BarrierRequest(world.Publication.Committed.Read().Stamp, tick, kind);
            Check(world.Publication.Borrow.CloseAndDrainAsync(request, world.CreateBorrowedDrainDeadline()).AsTask().GetAwaiter().GetResult() == BorrowDrainStatus.Drained,
                "Borrow drain");
            return world.Publication.Candidates.SealCandidates(request).Candidates ?? throw new InvalidOperationException("Candidate seal failed.");
        }
        void Empty(ulong tick, BarrierKind kind)
        {
            var prepared = world.Publication.Preparation.TryPrepare(new BarrierPublicationDraft(Seal(tick, kind),
                world.Publication.Committed.Read().Root, world.State.Read().PendingFaultGeneration, []));
            Check(prepared.Publication is not null, "Empty preparation");
            var result = world.Publication.Finalization.TryFinalize(prepared.Publication!);
            Check(result.Status == BarrierStatus.Unchanged, "Empty publication");
            // Core permits observer frames only after CommitResults, never BeginTick.
            if (kind == BarrierKind.CommitResults) Observer(result.Stamp!.Value);
        }
        void Observer(BarrierStamp stamp) => Check(world.Publication.Observer.TryPublish(new(stamp,
            world.State.Read().PendingFaultGeneration, new AuroraMovementObserver(stamp.World))) == ObserverPublication.Published, "Observer publication");
    }

    private static double[] Point(PlanetVector p) => [p.X, p.Y, p.Z];
    private static void Check(bool success, string step)
    {
        if (!success) throw new InvalidOperationException($"Aurora movement diagnostic failed: {step}.");
    }
    private sealed record AuroraMovementObserver(WorldId World) : IWorldObserverState;
}
