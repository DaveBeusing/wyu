using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Client;

// Diagnostic transport only. The existing charged-lease admission remains the authority.
// Serialization, independent oracles and file IO run after owner settlement, never on the GPU owner.
internal sealed class NativeOrbitCapture : IDisposable
{
    private static readonly string? RendererInformationalVersion =
        typeof(D3D12Renderer).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
    private static readonly NativeOrbitVertexTransformProfile RendererTransformProfile =
        NativeOrbitFalseRejectionOracle.CapturedVertexTransformProfile(RendererInformationalVersion);
    private const int MaximumFrames = 32768;
    private const int MaximumContexts = 64;
    private const int MaximumPages = 64;
    private const int MaximumPageBytes = 4 * 1024 * 1024;
    private readonly string _directory;
    private readonly SkyTimingReceipts? _timing;
    internal FullFrameReceipts? FullFrameTiming { get; }
    private readonly JsonSerializerOptions _json = NativeOrbitFrameJson.CreateOptions();
    private readonly Dictionary<string, Context> _contexts = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Expected> _expected = new(MaximumFrames, StringComparer.Ordinal);
    private readonly D3D12OrbitalFrameRecord[] _records = new D3D12OrbitalFrameRecord[MaximumFrames];
    private readonly Dictionary<(long Owner, ulong Fence), Verified> _verified = new(MaximumFrames);
    private readonly List<object> _pages = new(MaximumPages);
    private ProceduralGlobe.Geometry? _geometry;
    private PlanetDescriptor? _descriptor;
    private OrbitalTerrainProfile _profile;
    private ulong _epoch;
    private VolumePublicationInfo _source;
    private RenderMeshInstance[] _meshes = [];
    private string? _positionsSha;
    private string? _sourceGeometrySha;
    private string? _triangleSha;
    private bool _hasLastContext;
    private VolumePublicationInfo? _lastCurrent;
    private string? _lastContextSha;
    private int _count;
    private long _lost;
    private long _replaced;
    private bool _disposed;
    private long _remainingOracleTriangles = 500_000_000;

    internal GpuOrbitalCaptureTrace Trace { get; } = new(256);
    internal D3D12NativePresentTrace PresentTrace { get; } = new(65536);
    internal bool ScriptedHost { get; set; }

    private NativeOrbitCapture(string directory)
    {
        _directory = directory;
        Directory.CreateDirectory(directory);
        if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidOperationException("Native Orbit capture rejects a reparse output directory.");
        _timing = SkyTimingReceipts.CreateIfRequested();
        FullFrameTiming = FullFrameReceipts.CreateIfRequested();
    }

    internal static NativeOrbitCapture? CreateIfRequested(bool qualifyR09)
    {
        var requested = Environment.GetEnvironmentVariable("WYU_ORBIT_NATIVE_CAPTURE");
        FullFrameReceipts.ValidateRequest(requested == "1");
        SkyTimingReceipts.ValidateRequest(requested == "1");
        if (requested is null or "" or "0") return null;
        if (requested != "1" || qualifyR09)
            throw new InvalidOperationException("Native Orbit capture is a separate explicit diagnostic; original R09 hooks cannot be composed.");
        var path = Environment.GetEnvironmentVariable("WYU_ORBIT_NATIVE_CAPTURE_DIRECTORY");
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal) ||
            File.Exists(path) || Directory.Exists(path))
            throw new InvalidOperationException("Native Orbit capture requires a fresh absolute local output directory.");
        return new(Path.GetFullPath(path));
    }

    internal void BeginGeometry(ProceduralGlobe.Geometry geometry, PlanetDescriptor descriptor,
        VolumePublicationInfo source, ulong epoch, OrbitalTerrainProfile profile)
    {
        _geometry = geometry;
        _descriptor = descriptor;
        _epoch = epoch;
        _source = source;
        _profile = profile;
        _meshes = geometry.Grouped is { } region ? region.Instances.ToArray() : [geometry.Meshes.First, geometry.Meshes.Second];
        _positionsSha = OrbitalCaptureIdentity.ComputePositionIndexSha256(_meshes);
        _sourceGeometrySha = OrbitalCaptureIdentity.ComputeGeometrySha256(_meshes);
        _triangleSha = OrbitalCaptureIdentity.ComputeTrianglePositionsSha256(_meshes);
        _hasLastContext = false;
    }

    internal RenderFrame Bind(RenderFrame frame, VolumePublicationInfo? current)
    {
        Drain();
        if (_geometry is not { } geometry || _descriptor is not { } descriptor || _positionsSha is null ||
            _expected.Count == MaximumFrames)
        {
            _lost++;
            return frame;
        }
        var proof = geometry.Admission.CaptureProof;
        var authoritative = geometry.HorizonAdmission == OrbitalOccluderReason.Eligible &&
            geometry.Admission.Source == _source &&
            geometry.Admission.Evaluate(descriptor, current, _epoch, _profile) == OrbitalOccluderReason.Eligible;
        string contextSha;
        Context context;
        if (_hasLastContext && current == _lastCurrent && _lastContextSha is { } cached)
        {
            contextSha = cached;
            context = _contexts[cached];
        }
        else
        {
        var sidecar = new { schema = "wyu.orbit-proof-context.v1", descriptor, source = _source,
            currentAtSubmit = current, destinationEpoch = _epoch, profile = _profile.ToString(),
            mode = geometry.Mode.ToString(), positionsSha256 = _positionsSha,
            trianglePositionsSha256 = _triangleSha,
            sourceGeometrySha256 = _sourceGeometrySha,
            core = proof, authoritativeAtSubmit = authoritative,
            renderedInnerRadius = geometry.HorizonInnerRadius, renderedOuterRadius = geometry.HorizonOuterRadius };
        contextSha = Hash(sidecar);
        if (!_contexts.TryGetValue(contextSha, out context!))
        {
            if (_contexts.Count == MaximumContexts) { _lost++; return frame; }
            context = new(sidecar, _meshes, _triangleSha!, authoritative,
                Math.Min(geometry.HorizonInnerRadius, proof?.RadiusMeters ?? 0));
            _contexts.Add(contextSha, context);
        }
        _hasLastContext = true;
        _lastCurrent = current;
        _lastContextSha = contextSha;
        }
        var inputSha = Hash(frame with { OrbitalCaptureBinding = null });
        var binding = Hash(new { contextSha256 = contextSha, frame.Sequence, publicFrameSha256 = inputSha });
        _expected.TryAdd(binding, new(contextSha, inputSha, frame.Sequence));
        return frame with { OrbitalCaptureBinding = binding };
    }

    internal void ObserveSubmission(in RenderFrame frame, RenderSubmissionResult result)
    {
        if (frame.OrbitalCaptureBinding is { } binding && _expected.TryGetValue(binding, out var expected) &&
            result is RenderSubmissionResult.Accepted or RenderSubmissionResult.Replaced)
        {
            expected.Accepted = true;
            if (result == RenderSubmissionResult.Replaced) _replaced++;
        }
        Drain();
    }

    internal void Drain()
    {
        while (Trace.TryRead(out var record))
        {
            if (_count == _records.Length) _lost++;
            else _records[_count++] = record;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { WriteCapture(); }
        finally { _timing?.Release(); FullFrameTiming?.Release(); }
    }

    private void WriteCapture()
    {
        Drain();
        var pageNumber = 0;
        FileStream? page = null;
        IncrementalHash? pageHash = null;
        string? pageName = null;
        var pageRows = 0;
        var complete = 0;
        var unknown = 0;
        var mismatches = 0;
        long presentDropped = 0;
        try
        {
            for (var index = 0; index < _count; index++)
            {
                var native = _records[index];
                var binding = native.Frame.OrbitalCaptureBinding;
                var expected = binding is not null && _expected.TryGetValue(binding, out var found) ? found : null;
                var context = expected is not null ? _contexts[expected.ContextSha] : null;
                var inputMatches = expected is { Accepted: true } && native.Sequence == expected.Sequence &&
                    Hash(native.Frame with { OrbitalCaptureBinding = null }) == expected.InputSha;
                var positionsMatch = context is not null && native.TrianglePositionsSha256 == context.TrianglesSha &&
                    native.GroupCount == context.Meshes.Length;
                var oracle = Evaluate(native, context, inputMatches && positionsMatch);
                if (oracle.Known) complete++; else unknown++;
                mismatches += oracle.Mismatches;
                if (expected is not null) expected.Observed = true;
                _verified.TryAdd((native.OwnerLifetime, native.QueueFence), new(native, expected?.ContextSha, oracle));
                var row = JsonSerializer.SerializeToUtf8Bytes(new { schema = "wyu.native-orbit-frame.v1", native,
                    contextSha256 = expected?.ContextSha, expectedPublicFrameSha256 = expected?.InputSha,
                    publicFrameMatches = inputMatches, positionsMatch, oracle,
                    cpuHostFrameNs = (long?)null, gpuFrameNs = (long?)null, physicalDisplayNs = (long?)null }, _json);
                AppendRow(row);
            }
            var presents = PresentTrace.Read(out presentDropped);
            foreach (var present in presents)
                AppendRow(JsonSerializer.SerializeToUtf8Bytes(new { schema = "groundwork.native-present.v1", present }, _json));

        }
        finally { ClosePage(); }
        var geometries = WriteGeometryArtifacts();
        WriteNew("contexts.json", new { schema = "wyu.orbit-proof-contexts.v1", geometries,
            contexts = _contexts.Select(pair => new { sha256 = pair.Key, sidecar = pair.Value.Sidecar }) });
        var missingAccepted = _expected.Values.Count(value => value.Accepted && !value.Observed);
        var incomplete = _count == 0 || unknown != 0 || _lost != 0 || Trace.DroppedCount != 0 || Trace.AttachmentFailures != 0 || missingAccepted != 0;
        string[] missing = ["accepted R09 recovery", "full-phase CPU/GPU capture", "physical display", "installed paired qualification", "equal-quality material/residency verifier"];
        WriteNew("manifest.json", new { schema = "wyu.native-orbit-inventory.v1", ScriptedHost,
            client = typeof(NativeOrbitCapture).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
            renderer = RendererInformationalVersion,
            runtime = RuntimeInformation.FrameworkDescription, runtimeVersion = Environment.Version.ToString(),
            processArchitecture = RuntimeInformation.ProcessArchitecture.ToString(),
            qpcFrequency = GpuOrbitalCaptureTrace.QpcFrequency, nativeRecords = _count, verifiedOracleRecords = complete,
            unknownOracleRecords = unknown, oracleMismatches = incomplete ? (int?)null : mismatches,
            observedOracleMismatches = mismatches, hostStorageLoss = _lost,
            nativeDropped = Trace.DroppedCount, attachmentFailures = Trace.AttachmentFailures,
            nativePresentDropped = presentDropped,
            replacedSubmissions = _replaced, missingAcceptedRecords = missingAccepted,
            publicFrameIdentityScope = "public submitted frame fields, native actual matrix and ordered source positions; private owner additions remain native",
            pages = _pages, qualification = "BLOCKED", runtimeImplementation226 = "NO-GO",
            missing });
        _timing?.Export(_directory);
        FullFrameTiming?.Export(_directory);
        Console.WriteLine($"ORBIT NATIVE CAPTURE records={_count} oracleKnown={complete} unknown={unknown} mismatches={mismatches} lost={_lost + Trace.DroppedCount}");

        void AppendRow(byte[] row)
        {
            if (row.Length >= MaximumPageBytes) { _lost++; return; }
            if (page is null || page.Position + row.Length + 1 > MaximumPageBytes)
            {
                ClosePage();
                if (pageNumber == MaximumPages) { _lost++; return; }
                pageName = $"native-orbit-{pageNumber++:D4}.jsonl";
                page = new(Path.Combine(_directory, pageName), FileMode.CreateNew, FileAccess.Write, FileShare.Read);
                pageHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                pageRows = 0;
            }
            page.Write(row); page.WriteByte((byte)'\n');
            pageHash!.AppendData(row); pageHash.AppendData([(byte)'\n']);
            pageRows++;
        }

        void ClosePage()
        {
            if (page is null) return;
            var bytes = page.Position;
            page.Dispose(); page = null;
            _pages.Add(new { name = pageName, bytes, rows = pageRows, sha256 = Convert.ToHexString(pageHash!.GetHashAndReset()) });
            pageHash.Dispose(); pageHash = null;
        }
    }

    private Oracle Evaluate(in D3D12OrbitalFrameRecord native, Context? context, bool bound)
    {
        if (!bound || context is null) return new(false, 0, "missing or mismatched native/host identity");
        if (native.PreservedColor)
        {
            if (native.ColorLineageAvailable && _verified.TryGetValue((native.OwnerLifetime, native.ColorSourceFence), out var prior) &&
                prior.Native.Sequence == native.ColorSourceSequence && prior.ContextSha is not null &&
                _contexts.TryGetValue(prior.ContextSha, out var priorContext) && ReferenceEquals(context, priorContext) &&
                prior.Native.Width == native.Width && prior.Native.Height == native.Height && prior.Oracle.Known &&
                Hash(prior.Native.Frame with { Sequence = 0, OrbitalCaptureBinding = null }) ==
                Hash(native.Frame with { Sequence = 0, OrbitalCaptureBinding = null }))
                return prior.Oracle with { Reason = "verified retained-color lineage; no fresh rejection inferred" };
            return new(false, 0, "unverified retained-color lineage");
        }
        if (!native.Complete || !native.MatrixAvailable || native.PartialDamage || native.Width <= 0 || native.Height <= 0)
            return new(false, 0, "incomplete native decisions, matrix or partial-color lineage");
        var mismatches = 0;
        var uncertain = false;
        var coreAlternatives = 0; var float32Alternatives = 0;
        Vector3 eye = default;
        var nearRay = double.NaN;
        var horizonAuthority = context.Authoritative && context.InnerRadius > 0 &&
            native.HorizonInnerRadius is > 0 && native.HorizonInnerRadius.Value <= context.InnerRadius && native.Frame.Scene is { World.IsIdentity: true, SuppressOrbitalHorizon: false } scene &&
            Matrix4x4.Invert(scene.View, out var inverse) && ValidEye(inverse, out eye) &&
            TryNearRay(scene, inverse, native.Width, native.Height, out nearRay);
        for (var group = 0; group < native.GroupCount; group++)
        {
            var decisions = (native.FrustumRejected.Contains(group) ? 1 : 0) +
                (native.HorizonRejected.Contains(group) ? 1 : 0) + (native.DamageRejected.Contains(group) ? 1 : 0) +
                (native.TerrainSubmitted.Contains(group) ? 1 : 0) + (native.BackFacingRejected.Contains(group) ? 1 : 0);
            if (decisions != 1 || native.Unknown.Contains(group))
                return new(false, mismatches, "missing or contradictory native group decisions");
            if (native.FrustumRejected.Contains(group) || native.HorizonRejected.Contains(group) || native.BackFacingRejected.Contains(group))
            {
                var work = context.Meshes[group].Mesh.Indices.Length / 3;
                if (work > _remainingOracleTriangles)
                    return new(false, mismatches, "oracle source-triangle work budget exhausted");
                _remainingOracleTriangles -= work;
            }
            NativeOrbitOracleResult result;
            if (native.FrustumRejected.Contains(group))
            {
                result = NativeOrbitFalseRejectionOracle.CheckFrustum(context.Meshes[group], native.WorldViewProjection);
                result = NativeOrbitFalseRejectionOracle.ResolveFrustumUnknown(context.Meshes[group], native.WorldViewProjection,
                    result, horizonAuthority && native.HorizonAdmitted && native.HorizonEvaluated && group != native.MarkerIndex,
                    eye, native.HorizonInnerRadius ?? double.NaN, nearRay,
                    NativeOrbitFalseRejectionOracle.SupportsCapturedVertexTransformPath(RendererTransformProfile,
                        native.TexturedDrawPath, native.ShadowedDrawPath, native.MaterialPipelineBound, native.FusedTerrainStyle is null),
                    ref _remainingOracleTriangles);
            }
            else if (native.HorizonRejected.Contains(group))
                result = horizonAuthority && native.HorizonAdmitted && native.HorizonEvaluated && group != native.MarkerIndex
                    ? NativeOrbitFalseRejectionOracle.CheckHorizon(context.Meshes[group], eye, native.HorizonInnerRadius!.Value, nearRay)
                    : new(NativeOrbitOracleVerdict.Unknown, "missing current core authority or rejected marker", 0);
            else if (native.BackFacingRejected.Contains(group))
                result = horizonAuthority && native.HorizonAdmitted && native.HorizonEvaluated && group != native.MarkerIndex
                    ? NativeOrbitFalseRejectionOracle.CheckBackFacing(context.Meshes[group], eye)
                    : new(NativeOrbitOracleVerdict.Unknown, "missing current core authority or rejected marker", 0);
            else continue;
            if (result.Reason == "FrustumUnknownCertifiedCoreAlternative") coreAlternatives++;
            if (result.Reason == "AllTrianglesOutsideFloat32CommonPlanes") float32Alternatives++;
            if (result.Verdict == NativeOrbitOracleVerdict.NotConservativelyRejected) mismatches++;
            uncertain |= result.Verdict == NativeOrbitOracleVerdict.Unknown;
        }
        return new(!uncertain, mismatches, (uncertain ? "oracle uncertainty" : "independent source-triangle oracle") +
            $"; alternative core proofs={coreAlternatives}, FP32 common-plane proofs={float32Alternatives}; native decisions unchanged");
    }

    private List<object> WriteGeometryArtifacts()
    {
        var result = new List<object>(MaximumContexts);
        foreach (var context in _contexts.Values.DistinctBy(value => value.TrianglesSha))
        {
            long length = 16;
            foreach (var instance in context.Meshes)
                length = checked(length + 20L + instance.Mesh.Positions.Length * 12L + instance.Mesh.Indices.Length * 4L);
            if (length > MaximumPageBytes) { _lost++; continue; }
            var name = "geometry-" + context.TrianglesSha + ".bin";
            var path = Path.Combine(_directory, name);
            using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
            using (var writer = new BinaryWriter(file))
            {
                writer.Write("WYUORBITGEO1"u8);
                writer.Write(context.Meshes.Length);
                foreach (var instance in context.Meshes)
                {
                    writer.Write(instance.Translation.X); writer.Write(instance.Translation.Y); writer.Write(instance.Translation.Z);
                    writer.Write(instance.Mesh.Positions.Length); writer.Write(instance.Mesh.Indices.Length);
                    writer.Write(MemoryMarshal.AsBytes(instance.Mesh.Positions));
                    writer.Write(MemoryMarshal.AsBytes(instance.Mesh.Indices));
                }
            }
            using var input = File.OpenRead(path);
            result.Add(new { trianglePositionsSha256 = context.TrianglesSha, name, bytes = input.Length,
                sha256 = Convert.ToHexString(SHA256.HashData(input)) });
        }
        return result;
    }

    private static bool TryNearRay(in RenderScene scene, in Matrix4x4 inverse, int width, int height, out double distance)
    {
        distance = 0;
        if (!(scene.NearPlane > 0) || !(scene.VerticalFieldOfView > 0 && scene.VerticalFieldOfView < Math.PI)) return false;
        var halfY = scene.NearPlane * Math.Tan(scene.VerticalFieldOfView * 0.5);
        var halfX = halfY * ((float)width / height);
        for (var corner = 0; corner < 4; corner++)
        {
            var x = (corner & 1) == 0 ? -halfX : halfX;
            var y = (corner & 2) == 0 ? -halfY : halfY;
            var z = -(double)scene.NearPlane;
            var dx = x * inverse.M11 + y * inverse.M21 + z * inverse.M31;
            var dy = x * inverse.M12 + y * inverse.M22 + z * inverse.M32;
            var dz = x * inverse.M13 + y * inverse.M23 + z * inverse.M33;
            distance = Math.Max(distance, Math.Sqrt(dx * dx + dy * dy + dz * dz));
        }
        return double.IsFinite(distance);
    }

    private static bool ValidEye(Matrix4x4 inverse, out Vector3 eye)
    {
        eye = inverse.Translation;
        return float.IsFinite(eye.X) && float.IsFinite(eye.Y) && float.IsFinite(eye.Z);
    }
    private string Hash<T>(T value) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value, _json)));
    private void WriteNew<T>(string name, T value)
    {
        using var file = new FileStream(Path.Combine(_directory, name), FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        JsonSerializer.Serialize(file, value, _json);
    }
    private sealed record Context(object Sidecar, RenderMeshInstance[] Meshes, string TrianglesSha, bool Authoritative, double InnerRadius);
    private sealed class Expected(string contextSha, string inputSha, ulong sequence)
    {
        internal string ContextSha { get; } = contextSha;
        internal string InputSha { get; } = inputSha;
        internal ulong Sequence { get; } = sequence;
        internal bool Accepted { get; set; }
        internal bool Observed { get; set; }
    }
    private readonly record struct Oracle(bool Known, int Mismatches, string Reason);
    private readonly record struct Verified(D3D12OrbitalFrameRecord Native, string? ContextSha, Oracle Oracle);
}
