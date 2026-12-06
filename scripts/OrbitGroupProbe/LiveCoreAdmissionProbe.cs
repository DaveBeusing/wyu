using System.Buffers.Binary;
using System.Numerics;
using System.Reflection;
using Groundwork.Core;
using Groundwork.Rendering;
using Groundwork.Voxels;

// Portable producer-to-consumer tests. Real Core publication and a charged retained
// lease issue every certificate; no fabricated certificate, renderer or GPU device.
internal static class LiveCoreAdmissionProbe
{
    private const BindingFlags Internal = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic;

    internal static void Verify(Assembly client)
    {
        var admissionType = client.GetType("WorldsYetUnseen.Client.OrbitalOccluderAdmission", true)!;
        var profileType = client.GetType("WorldsYetUnseen.Client.OrbitalTerrainProfile", true)!;
        var globe = client.GetType("WorldsYetUnseen.Client.ProceduralGlobe", true)!;
        var mode = globe.GetNestedType("MeshMode", BindingFlags.NonPublic)!;
        var producer = admissionType.GetMethod("FromCommitted", Internal)!;
        var evaluate = admissionType.GetMethod("Evaluate", Internal)!;
        var guard = admissionType.GetMethod("Guard", Internal)!;
        var bind = globe.GetMethod("BindOccluder", Internal)!;
        var build = globe.GetMethods(Internal).Single(method => method.Name == "Build" && method.GetParameters()[0].ParameterType == typeof(PlanetDescriptor));
        var profile = Enum.Parse(profileType, "OpaqueVertexTerrain");
        var unknown = Enum.Parse(profileType, "Unknown");
        var cases = 0;
        double original = 0;
        foreach (var scenario in new[] { "natural", "cave", "connected", "removed", "destroyed", "refilled", "unknown" })
        {
            var field = Field(scenario);
            using var fixture = new Fixture(field, Overlay(scenario));
            fixture.Publish().GetAwaiter().GetResult();
            using var lease = fixture.Terrain.TryRead() ?? throw new InvalidOperationException("Missing committed probe lease.");
            var source = lease.Info;
            var destination = checked(source.View.RendererEpoch + 1);
            var admission = producer.Invoke(null, [lease, field.Descriptor, source, destination, profile])!;
            var expected = scenario is "destroyed" or "unknown" ? "NoAuthoritativeProof" : "Eligible";
            Check(Reason(admission, source, destination, profile) == expected, scenario + " authoritative producer");
            if (expected != "Eligible") continue;
            var radius = (double)admissionType.GetProperty("RadiusMeters", Internal)!.GetValue(admission)!;
            if (scenario == "natural") original = radius;
            if (scenario == "removed") Check(radius < 8, "removal shrinks core");
            if (scenario == "refilled") Check(radius == original, "final refill restores natural core bound");
            Check(Reason(admission, source, source.View.RendererEpoch, profile) == "StaleEpoch", "source epoch is not far epoch");
            Check(Reason(admission, source with { TerrainRevision = source.TerrainRevision + 1 }, destination, profile) == "StalePublication", "stale revision");
            Check(Reason(admission, source with { Generation = source.Generation + 1 }, destination, profile) == "StalePublication", "stale generation");
            Check(Reason(admission, source, destination, unknown) == "UnprovenOpacity", "unknown render profile");
            var denied = producer.Invoke(null, [lease, field.Descriptor, source, destination, unknown])!;
            Check(Reason(denied, source, destination, profile) == "NoAuthoritativeProof", "producer denies unknown opacity");
            fixture.Terrain.ChangeView(source.View.Frame, destination + 1);
            Check(Reason(admission, source, destination, profile) == "Eligible", "return prebuild view churn does not relabel far owner");

            var scene = new RenderScene(Matrix4x4.Identity, new(0.7f, 0.8f, 0.9f, 1),
                Matrix4x4.CreateLookAt(new(300, 0, 0), Vector3.Zero, Vector3.UnitY), 1.05f, 1, 1000);
            var frame = new RenderFrame(41, new(0.1f, 0.2f, 0.3f, 1), scene);
            var suppressed = (RenderFrame)guard.Invoke(admission, [frame, field.Descriptor,
                source with { TerrainRevision = source.TerrainRevision + 1 }, destination, profile])!;
            Check(suppressed == (frame with { Scene = scene with { SuppressOrbitalHorizon = true } }), "stale frame changes only suppression");
            Check((RenderFrame)guard.Invoke(admission, [frame, field.Descriptor, source, destination, profile])! == frame,
                "current frame retains exact scene");
            var alreadySuppressed = frame with { Scene = scene with { SuppressOrbitalHorizon = true } };
            Check((RenderFrame)guard.Invoke(admission, [alreadySuppressed, field.Descriptor, source, destination, profile])! == alreadySuppressed,
                "admission cannot enable suppressed frame");

            Func<LatticeCoordinate, PlanetLandform> landform = field is PlanetDensityField density ? density.SampleLandform : ((PlanetGeologyField)field).SampleLandform;
            var geometry = build.Invoke(null, [field.Descriptor, landform, (Func<LatticeCoordinate, ushort>)field.SampleMaterial,
                new PlanetVector(0, 128, 0), null, CancellationToken.None, false, Enum.Parse(mode, "Horizon")])!;
            var grouped = geometry.GetType().GetProperty("Grouped")!;
            var before = (RenderMeshRegion)grouped.GetValue(geometry)!;
            var bound = bind.Invoke(null, [geometry, admission, field.Descriptor, source, destination, profile])!;
            var after = (RenderMeshRegion)grouped.GetValue(bound)!;
            Check(after.UsesOrbitalHorizon && after.UsesFrustumCulling, "late bound complete opaque globe");
            VerifyCoreRays(after, radius);
            Check(before.Instances.Length == after.Instances.Length, "same group count");
            for (var index = 0; index < before.Instances.Length; index++)
                Check(ReferenceEquals(before.Instances[index].Mesh, after.Instances[index].Mesh), "late binding never resamples mesh");
            var invalid = bind.Invoke(null, [geometry, admission, field.Descriptor,
                source with { TerrainRevision = source.TerrainRevision + 1 }, destination, profile])!;
            Check(!((RenderMeshRegion)grouped.GetValue(invalid)!).UsesOrbitalHorizon, "stale creation fails open");
            var pbrProfile = Enum.Parse(profileType, "OpaquePbrTerrain");
            var pbrAdmission = producer.Invoke(null, [lease, field.Descriptor, source, destination, pbrProfile])!;
            var pbrGeometry = build.Invoke(null, [field.Descriptor, landform, (Func<LatticeCoordinate, ushort>)field.SampleMaterial,
                new PlanetVector(0, 128, 0), null, CancellationToken.None, true, Enum.Parse(mode, "Horizon")])!;
            var pbrBound = bind.Invoke(null, [pbrGeometry, pbrAdmission, field.Descriptor, source, destination, pbrProfile])!;
            Check(((RenderMeshRegion)grouped.GetValue(pbrBound)!).UsesOrbitalHorizon, "opaque PBR profile and exact appearance geometry");
            Check(Reason(pbrAdmission, source, destination, profile) == "UnprovenOpacity", "opaque profile identity still matches exact factory");
            var incomplete = geometry.GetType().GetMethod("<Clone>$")!.Invoke(geometry, null)!;
            grouped.SetValue(incomplete, new RenderMeshRegion([before.Instances[0]]));
            var incompleteBound = bind.Invoke(null, [incomplete, admission, field.Descriptor, source, destination, profile])!;
            Check(!((RenderMeshRegion)grouped.GetValue(incompleteBound)!).UsesOrbitalHorizon, "missing coverage denies admission");
            var unculled = build.Invoke(null, [field.Descriptor, landform, (Func<LatticeCoordinate, ushort>)field.SampleMaterial,
                new PlanetVector(0, 128, 0), null, CancellationToken.None, false, Enum.Parse(mode, "GroupedUnculled")])!;
            var protectedB = bind.Invoke(null, [unculled, admission, field.Descriptor, source, destination, profile])!;
            var bRegion = (RenderMeshRegion)grouped.GetValue(protectedB)!;
            Check(!bRegion.UsesOrbitalHorizon && !bRegion.UsesFrustumCulling, "valid proof cannot alter uncullable B");
            var otherWorld = new PlanetDescriptor(Guid.NewGuid(), field.Descriptor.PlanetId, field.Descriptor.Seed,
                field.Descriptor.GeneratorVersion, 1, 1, field.Descriptor.ParameterSha256, field.Descriptor.RadiusMeters);
            Check(evaluate.Invoke(admission, [otherWorld, source, destination, profile])!.ToString() == "IdentityMismatch", "foreign world");
            var foreignGeometry = geometry.GetType().GetMethod("<Clone>$")!.Invoke(geometry, null)!;
            geometry.GetType().GetProperty("Descriptor", Internal)!.SetValue(foreignGeometry, otherWorld);
            var foreignBound = bind.Invoke(null, [foreignGeometry, admission, field.Descriptor, source, destination, profile])!;
            Check(!((RenderMeshRegion)grouped.GetValue(foreignBound)!).UsesOrbitalHorizon, "foreign geometry cannot borrow world proof");

            string Reason(object value, VolumePublicationInfo publication, ulong epoch, object policy) =>
                evaluate.Invoke(value, [field.Descriptor, publication, epoch, policy])!.ToString()!;
        }
        Console.WriteLine($"PASS: {cases} actual lease/proof/admission/frame/mesh checks; caves, destructive edits and refill; no native execution.");

        void Check(bool success, string message)
        {
            cases++;
            if (!success) throw new InvalidOperationException("Live core admission: " + message);
        }
    }

    private static void VerifyCoreRays(RenderMeshRegion region, double radius)
    {
        var shell = region.Instances[..^1];
        if (!OrbitalHorizon.TryGetClosedShellRadiusBounds(shell, Vector3.Zero, out var inner, out var outer))
            throw new InvalidOperationException("Core ray oracle has no complete shell.");
        inner = Math.Min(inner, radius);
        foreach (var center in new[] { Vector3.Zero, new Vector3(8192, -4096, 128) })
        foreach (var relativeEye in new[] { new Vector3(300, 0, 0), new Vector3(-300, 0, 0) })
        {
            var eye = relativeEye + center;
            if (!OrbitalHorizon.TryCreate(eye, center, inner, outer, 2, out var horizon))
                throw new InvalidOperationException("Core ray oracle could not prepare cut/rebase.");
            foreach (ref readonly var instance in shell)
            {
                if (!OrbitalMeshBounds.TryCreate(instance.Mesh.Positions, center, out var bounds))
                    throw new InvalidOperationException("Core ray oracle lost group bounds.");
                if (!horizon.IsOccluded(bounds)) continue;
                foreach (var local in instance.Mesh.Positions)
                {
                    var point = local + center;
                    var dx = (double)point.X - eye.X;
                    var dy = (double)point.Y - eye.Y;
                    var dz = (double)point.Z - eye.Z;
                    var length = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                    var projection = -((double)relativeEye.X * dx + (double)relativeEye.Y * dy + (double)relativeEye.Z * dz) / length;
                    var discriminant = projection * projection - ((double)relativeEye.LengthSquared() - inner * inner);
                    if (discriminant <= 0) throw new InvalidOperationException("Rejected group ray misses actual solid core.");
                    var entry = projection - Math.Sqrt(discriminant);
                    if (!(entry > 2 && entry < length)) throw new InvalidOperationException("Rejected group is not behind actual solid core.");
                }
            }
        }
    }

    private static IPlanetBrickSource Field(string scenario)
    {
        var landform = new PlanetLandformRecipe(61, 0, 0, new(17, 0), new(11, 0), new(5, 0), 13, 7, 19);
        var geology = new PlanetGeologyRecipe(landform, 12, 100, 19, 0, 7, 0, 8, 64, 65536, 65536, 21, 22, 23, 24);
        var connected = new PlanetConnectedRecipe(geology, 2, 512, 384, 256, 128);
        var version = scenario == "cave" ? 2u : scenario == "connected" ? 3u : 1u;
        var descriptor = new PlanetDescriptor(new("00112233-4455-6677-8899-aabbccddeeff"),
            new("10213243-5465-7687-98a9-bacbdcedfe0f"), 42, version, 1, 1,
            version == 1 ? landform.ParameterSha256 : version == 2 ? geology.ParameterSha256 : connected.ParameterSha256, 128);
        IPlanetBrickSource field = version == 1 ? new PlanetDensityField(descriptor, landform) :
            version == 2 ? new PlanetGeologyField(descriptor, geology) : PlanetTerrainGenerator.CreateConnected(descriptor, connected);
        return scenario == "unknown" ? new Unknown(field) : field;
    }

    private static byte[]? Overlay(string scenario)
    {
        if (scenario is not ("removed" or "destroyed" or "refilled")) return null;
        var bytes = new byte[40];
        BinaryPrimitives.WriteInt32LittleEndian(bytes, 1);
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(8), scenario == "destroyed" ? 0 : -8);
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(32), scenario == "refilled" ? -128 : 128);
        return bytes;
    }

    private sealed class Fixture : IDisposable
    {
        private readonly RuntimeSafetyAuthority _runtime;
        private readonly WorldSafetyPorts _world;
        private readonly IPlanetBrickSource _field;
        private readonly VolumeStreamingSelection _selection;
        private readonly VolumeResources _charge;
        private readonly ulong _revision;
        internal VolumeStreamingCoordinator Terrain { get; }
        internal Fixture(IPlanetBrickSource field, byte[]? overlay)
        {
            _field = field;
            var quota = new ResourceQuota(1, 16, new JobQuota(8, 4, 16, 16, 4, 8, 16, 65536, 65536, 65536),
                new DiagnosticQuota(1, 16384, 12, 32768, 4, 4, 64, 1024));
            var budget = new ProcessResourceBudget(new ProcessResourceLimits(1, quota));
            using var reservation = budget.TryReserveRuntime(quota) ?? throw new InvalidOperationException("Probe runtime quota.");
            var timeout = TimeSpan.FromSeconds(10);
            _runtime = RuntimeSafetyAuthority.Create(TimeProvider.System, new(timeout, timeout, timeout), reservation);
            if (!_runtime.TryAllocateWorldId(out var id)) throw new InvalidOperationException("Probe world id.");
            _world = _runtime.OpenWorld(id, quota with { OutstandingOperations = 8,
                Diagnostics = quota.Diagnostics with { EmergencyRecords = 9, EmergencyBytes = 28672 } }, new Supervisor(), new Root(id), new NoJobs());
            _selection = field is PlanetGeologyField ? VolumeStreamingSelection.SelectCave(field.Descriptor, new(64, 33, 26),
                new(-1, 0, 0), new(new(64, 33, 26), new(64, 33, 26), 0.5), default) :
                VolumeStreamingSelection.Select(field.Descriptor, new(128, 0, 0), new(-1, 0, 0));
            _charge = new(VolumeStreamingCoordinator.RequiredCpuBytes(_selection, 32_000_000) + 256 * 64L + 4096,
                0, 0, 0, 1, 1, 1, 64, 1);
            var retained = _charge.Retained + _charge.Retained + _charge.Retained;
            retained = retained with { LeaseSlots = retained.LeaseSlots + 16 };
            var limits = new VolumeStreamingLimits(retained + _charge + _charge + _charge + _charge,
                retained, _charge, _charge, _charge, _charge, 16, 16, 1024);
            _revision = overlay is null ? 1UL : 7UL;
            Terrain = overlay is null ? new(_world, field, limits, 256) :
                new(_world, field, limits, 256, field.Descriptor, _revision, overlay, static material => material is 7 or 19);
        }

        internal async Task Publish()
        {
            if (!Terrain.ConfirmMask(Terrain.View) || Terrain.TryStage(VolumeWorkClass.Movement, _selection, 0, _revision,
                32_000_000, _charge, _field, out var work) != VolumeAdmission.Accepted || work is null)
                throw new InvalidOperationException("Probe work admission.");
            using (work)
            {
                if (!work.Execute()) throw new InvalidOperationException("Probe mesh generation.");
                var begin = await Seal(BarrierKind.BeginTick);
                var empty = _world.Publication.Preparation.TryPrepare(new BarrierPublicationDraft(begin,
                    _world.Publication.Committed.Read().Root, _world.State.Read().PendingFaultGeneration, [])).Publication
                    ?? throw new InvalidOperationException("Probe BeginTick draft.");
                if (_world.Publication.Finalization.TryFinalize(empty).Status != BarrierStatus.Unchanged)
                    throw new InvalidOperationException("Probe BeginTick finalization.");
                var commit = await Seal(BarrierKind.CommitResults);
                var ready = Terrain.TryPreparePublication(work.Generation, commit, []) ?? throw new InvalidOperationException("Probe publication draft.");
                if (_world.Publication.Finalization.TryFinalize(ready).Status != BarrierStatus.Committed)
                    throw new InvalidOperationException("Probe publication finalization.");
            }
        }

        private async Task<CandidateSet> Seal(BarrierKind kind)
        {
            var publication = _world.Publication;
            var request = new BarrierRequest(publication.Committed.Read().Stamp, 1, kind);
            if (await publication.Borrow.CloseAndDrainAsync(request, _world.CreateBorrowedDrainDeadline()) != BorrowDrainStatus.Drained)
                throw new InvalidOperationException("Probe borrow drain.");
            return publication.Candidates.SealCandidates(request).Candidates ?? throw new InvalidOperationException("Probe candidates.");
        }
        public void Dispose()
        {
            Terrain.Stop();
            _runtime.StopControl.RequestStop(HostStopReason.ExternalCancellation);
            if (_runtime.SettleStop() != ShutdownSettlement.Released) throw new InvalidOperationException("Probe runtime settlement.");
        }
    }
    private sealed record Root(WorldId World) : IWorldStateRoot;
    private sealed class Unknown(IPlanetBrickSource source) : IPlanetBrickSource
    {
        public PlanetDescriptor Descriptor => source.Descriptor;
        public long SampleDensity(LatticeCoordinate vertex) => source.SampleDensity(vertex);
        public ushort SampleMaterial(LatticeCoordinate cell) => source.SampleMaterial(cell);
    }
    private sealed class Supervisor : IBarrierSupervisorPolicy
    {
        public ValueTask<SupervisorAction> DecideAsync(BarrierReviewRequest request, IFaultEvidenceReader evidence,
            CancellationToken cancellationToken) => ValueTask.FromResult(SupervisorAction.ContinueAtSafeBarrier);
    }
    private sealed class NoJobs : IJobScopePolicy
    {
        public JobScopeAdmission ValidateAdmission(JobSubmission submission, in CommittedWorldView world) => new(JobScopeStatus.InvalidAccess, null);
        public bool CanDispatch(IAdmittedJobScope scope, in CommittedWorldView world) => false;
        public JobScopeOverlap EvaluateOverlap(IAdmittedJobScope first, IAdmittedJobScope second, in CommittedWorldView world) => JobScopeOverlap.Independent;
    }
}
