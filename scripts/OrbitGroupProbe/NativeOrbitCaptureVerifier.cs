using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Groundwork.Rendering;
using WorldsYetUnseen.Client;

internal static partial class NativeOrbitCaptureVerifier
{
    private const int FileLimit = 4 * 1024 * 1024;
    private const int FrameLimit = 32768;
    private const long MaximumReplayTriangles = 500_000_000;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    internal sealed record Report(string Integrity, string Qualification, string RuntimeImplementation226,
        int NativeFrames, int OracleKnownFrames, int OracleUnknownFrames, int? OracleMismatchCount, int ObservedOracleMismatches,
        int UniquePresentCandidates, int VerifiedPresentCalls, int SuccessfulPresentCalls, int AmbiguousPresentFrames, int MissingPresentFrames,
        int MissingCpuFrames, int MissingGpuFrames, string PresentEndpoint, string PhysicalDisplay, string Authority,
        IReadOnlyList<string> Limitations, int AlternativeCoreGroups, int AlternativeFloat32Groups);

    internal sealed record UnknownReasonCount(string Decision, string Reason, long Count);
    internal sealed record UnknownReasonDetail(long OwnerLifetime, ulong Sequence, ulong QueueFence,
        string ContextSha256, int Group, string Decision, string Reason, int TrianglesExamined);
    internal sealed record ReasonsReport(string Schema, Report Verification, long UnknownOracleGroups,
        IReadOnlyList<UnknownReasonCount> GroupReasonCounts, IReadOnlyList<UnknownReasonCount> FrameReasonCounts,
        int DetailLimit, IReadOnlyList<UnknownReasonDetail> Details, long DetailsTruncated, string Scope);

    internal static ReasonsReport VerifyReasons(string directory, int maximumDetails = 64, long maximumReplayTriangles = MaximumReplayTriangles)
    {
        if (maximumDetails is < 0 or > 64) throw new ArgumentOutOfRangeException(nameof(maximumDetails));
        var trace = new ReasonTrace(maximumDetails);
        var report = Verify(directory, maximumReplayTriangles, out _, trace);
        return trace.Complete(report);
    }

    private sealed class ReasonTrace(int maximumDetails)
    {
        private readonly Dictionary<(string Decision, string Reason), long> _groups = new();
        private readonly Dictionary<string, long> _frames = new(StringComparer.Ordinal);
        private readonly List<UnknownReasonDetail> _details = new(maximumDetails);
        private long _total;
        internal void Group(Frame frame, int group, NativeOrbitOracleResult result)
        {
            if (result.Verdict != NativeOrbitOracleVerdict.Unknown) return;
            var decision = frame.Masks[0].Contains(group) ? "Frustum" : frame.Masks[1].Contains(group) ? "Horizon" : "BackFacing";
            var key = (decision, result.Reason);
            _groups.TryGetValue(key, out var count); _groups[key] = count + 1; _total++;
            if (_details.Count < maximumDetails)
                _details.Add(new(frame.Owner, frame.Sequence, frame.Fence, frame.ContextSha, group, decision, result.Reason, result.TrianglesExamined));
        }
        internal void FrameUnknown(Replay replay)
        {
            if (replay.Known) return;
            _frames.TryGetValue(replay.Reason, out var count); _frames[replay.Reason] = count + 1;
        }
        internal ReasonsReport Complete(Report report) => new("wyu.native-orbit-reasons.v1", report, _total,
            _groups.OrderBy(p => p.Key.Decision, StringComparer.Ordinal).ThenBy(p => p.Key.Reason, StringComparer.Ordinal)
                .Select(p => new UnknownReasonCount(p.Key.Decision, p.Key.Reason, p.Value)).ToArray(),
            _frames.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => new UnknownReasonCount("Frame", p.Key, p.Value)).ToArray(),
            maximumDetails, _details.ToArray(), _total - _details.Count,
            "Same bounded verifier replay; group counts cover final Unknown oracle results only. Frame admission/work-budget/retained-lineage uncertainty is separate; no inferred group results, second oracle pass, qualification or allowlist change.");
    }

    internal static Report Verify(string directory) => Verify(directory, MaximumReplayTriangles);

    // The testable work cap cannot be raised above the public offline-tool bound.
    internal static Report Verify(string directory, long maximumReplayTriangles) => Verify(directory, maximumReplayTriangles, out _);

    private static Report Verify(string directory, long maximumReplayTriangles, out TimingNativeCapture timingCapture, ReasonTrace? reasonTrace = null)
    {
        Require(maximumReplayTriangles is >= 0 and <= MaximumReplayTriangles, "Invalid oracle work budget.");
        var remainingTriangles = maximumReplayTriangles;
        var root = Path.GetFullPath(directory);
        RejectReparse(root);
        var inventoryBytes = Read(root, "manifest.json", FileLimit);
        using var inventory = Parse(inventoryBytes);
        var manifest = inventory.RootElement;
        Require(Text(manifest, "schema") == "wyu.native-orbit-inventory.v1", "Unknown inventory schema.");
        Require(Text(manifest, "qualification") == "BLOCKED" && Text(manifest, "runtimeImplementation226") == "NO-GO",
            "A capture inventory cannot grant qualification or runtime approval.");
        foreach (var name in new[] { "hostStorageLoss", "nativeDropped", "nativePresentDropped", "attachmentFailures", "missingAcceptedRecords" })
            Require(Unsigned(manifest, name) == 0, "Incomplete capture inventory: " + name);
        var vertexTransformProfile = NativeOrbitFalseRejectionOracle.CapturedVertexTransformProfile(
            manifest.TryGetProperty("renderer", out var renderer) && renderer.ValueKind == JsonValueKind.String ? renderer.GetString() : null);
        var frequency = Unsigned(manifest, "qpcFrequency");
        Require(frequency > 0 && frequency <= 1_000_000_000_000, "Invalid QPC frequency.");
        Require(Unsigned(manifest, "nativeRecords") <= FrameLimit, "Too many native records.");
        using var contextDocument = Parse(Read(root, "contexts.json", FileLimit));
        var contextRoot = contextDocument.RootElement;
        Require(Text(contextRoot, "schema") == "wyu.orbit-proof-contexts.v1", "Unknown context schema.");
        var geometries = ReadGeometries(root, contextRoot);
        var contexts = new Dictionary<string, Context>(StringComparer.Ordinal);
        foreach (var item in Array(contextRoot, "contexts", 64))
        {
            var digest = Digest(item, "sha256");
            var sidecar = Property(item, "sidecar");
            Require(Hash(StrictUtf8.GetBytes(sidecar.GetRawText())) == digest, "Context digest mismatch.");
            Require(Text(sidecar, "schema") == "wyu.orbit-proof-context.v1", "Unknown proof-context schema.");
            var triangles = Digest(sidecar, "trianglePositionsSha256");
            Require(geometries.TryGetValue(triangles, out var meshes), "Missing source geometry.");
            Require(contexts.TryAdd(digest, new(sidecar.Clone(), meshes!, triangles)), "Duplicate context.");
        }
        var frames = new List<Frame>(FrameLimit);
        var presents = new List<Present>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "manifest.json", "contexts.json" };
        var identities = new HashSet<(long, ulong)>();
        var presentIdentities = new HashSet<(long, ulong)>();
        var totalRows = 0;
        foreach (var page in Array(manifest, "pages", 64))
        {
            var name = Text(page, "name");
            Require(PageName().IsMatch(name) && names.Add(name), "Unsafe or duplicate journal page.");
            var bytes = ReadBound(root, page, name);
            Require(bytes.Length > 0 && bytes[^1] == (byte)'\n', "Journal requires complete newline-terminated rows.");
            var lines = StrictUtf8.GetString(bytes).Split('\n');
            Require((ulong)(lines.Length - 1) == Unsigned(page, "rows"), "Journal row-count mismatch.");
            foreach (var line in lines.AsSpan(0, lines.Length - 1))
            {
                Require(line.Length is > 0 and <= 1_048_576 && ++totalRows <= 98_304, "Journal row bound exceeded.");
                using var document = Parse(StrictUtf8.GetBytes(line));
                var row = document.RootElement;
                switch (Text(row, "schema"))
                {
                    case "wyu.native-orbit-frame.v1":
                        Require(frames.Count < FrameLimit, "Too many native frames.");
                        var frame = ReadFrame(row, contexts);
                        Require(identities.Add((frame.Owner, frame.Fence)), "Duplicate native owner/fence identity.");
                        Require(frames.Count == 0 || frame.Submitted > frames[^1].Submitted,
                            "Native SPSC submission clock order is not strictly increasing.");
                        frames.Add(frame);
                        break;
                    case "groundwork.native-present.v1":
                        Require(presents.Count < 65_536, "Too many Present calls.");
                        var present = ReadPresent(Property(row, "present"));
                        Require(presentIdentities.Add((present.Lifetime, present.Ordinal)), "Duplicate Present identity.");
                        presents.Add(present);
                        break;
                    default: throw Invalid("Unknown journal schema.");
                }
            }
        }
        Require((ulong)frames.Count == Unsigned(manifest, "nativeRecords"), "Native record denominator mismatch.");
        var verified = new Dictionary<(long, ulong), Replay>();
        var known = 0; var unknown = 0; var mismatches = 0;
        var matchedPresent = 0; var verifiedPresent = 0; var successfulPresent = 0; var ambiguousPresent = 0; var absentPresent = 0;
        var missingCpu = 0; var missingGpu = 0;
        var presentGroups = presents.GroupBy(value => (value.Process, value.Thread))
            .ToDictionary(group => group.Key, group => group.OrderBy(value => value.Before).ToArray());
        for (var frameIndex = 0; frameIndex < frames.Count; frameIndex++)
        {
            var frame = frames[frameIndex];
            var replay = ReplayOracle(frame, verified, vertexTransformProfile, ref remainingTriangles, reasonTrace);
            reasonTrace?.FrameUnknown(replay);
            verified.Add((frame.Owner, frame.Fence), replay);
            if (replay.Known) known++; else unknown++;
            mismatches += replay.Mismatches;
            if (!frame.CpuAvailable) missingCpu++;
            if (!frame.GpuAvailable) missingGpu++;
            var nextSubmission = frameIndex + 1 < frames.Count ? frames[frameIndex + 1].Submitted : long.MaxValue;
            var candidateCount = 0;
            var linkedCount = 0;
            Present linked = default;
            if (presentGroups.TryGetValue((frame.Process, frame.Thread), out var candidates))
            {
                var low = 0; var high = candidates.Length;
                while (low < high)
                {
                    var middle = low + (high - low) / 2;
                    if (candidates[middle].Before < frame.Submitted) low = middle + 1; else high = middle;
                }
                for (var index = low; index < candidates.Length && candidates[index].Before < nextSubmission; index++)
                {
                    var candidate = candidates[index];
                    if (frame.SwapChainLifetime.HasValue && candidate.Lifetime != frame.SwapChainLifetime.Value) continue;
                    candidateCount++;
                    // Present.QueueFence is its distinct presentation reservation, never the render fence.
                    if (frame.SwapChainLifetime.HasValue && candidate.RenderOwner == frame.Owner &&
                        candidate.RenderSequence == frame.Sequence && candidate.RenderFence == frame.Fence)
                    {
                        if (linkedCount++ == 0) linked = candidate;
                    }
                }
            }
            if (candidateCount == 1) matchedPresent++;
            if (linkedCount == 1)
            {
                verifiedPresent++;
                if (linked.Result == 0) successfulPresent++;
            }
            else if (linkedCount > 1 || candidateCount > 1) ambiguousPresent++;
            else absentPresent++;
        }
        var integrity = mismatches > 0 ? "CHANGES REQUIRED" : unknown > 0 || frames.Count == 0 ? "INCOMPLETE" : "VERIFIED";
        // The timing reader consumes these exact validated objects, never a second
        // native journal read that could race replacement by a concurrent writer.
        timingCapture = new(Hash(inventoryBytes),
            manifest.TryGetProperty("client", out var client) && client.ValueKind == JsonValueKind.String ? client.GetString() : null,
            renderer.ValueKind == JsonValueKind.String ? renderer.GetString() : null,
            frequency, frames.ToArray(), presents.ToArray());
        return new(integrity, "BLOCKED", "NO-GO", frames.Count, known, unknown,
            unknown > 0 || frames.Count == 0 ? null : mismatches, mismatches, matchedPresent, verifiedPresent, successfulPresent, ambiguousPresent, absentPresent,
            missingCpu, missingGpu, verifiedPresent == frames.Count && frames.Count > 0 ? "NATIVE_CALL_BRACKETS_JOINED" : "UNAVAILABLE", "UNAVAILABLE", "Hash-bound declarations; Core certificate authority and collector authenticity are not established by JSON",
            ["Historical R09 recovery is not established", "Oracle work is capped at 500 million source triangles; exhaustion is unavailable, never zero", "Installed provenance and complete paired matrix require separate acceptance",
             "Actual target render-owner/sequence/fence and swap-chain lifetime bind Present calls; its reserved QueueFence is distinct",
             "Present call brackets are not physical display timing", "Native material/residency and full-phase timing require their own measured evidence",
             "Alternative proofs establish union-of-independent invisibility certificates; actual native rejection masks are unchanged"],
            verified.Values.Sum(value => value.CoreAlternatives), verified.Values.Sum(value => value.Float32Alternatives));
    }

    private static Dictionary<string, RenderMeshInstance[]> ReadGeometries(string root, JsonElement document)
    {
        var result = new Dictionary<string, RenderMeshInstance[]>(StringComparer.Ordinal);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in Array(document, "geometries", 64))
        {
            var digest = Digest(item, "trianglePositionsSha256");
            var name = Text(item, "name");
            Require(GeometryName().IsMatch(name) && names.Add(name), "Unsafe or duplicate geometry filename.");
            var bytes = ReadBound(root, item, name);
            using var stream = new MemoryStream(bytes, writable: false);
            using var reader = new BinaryReader(stream, StrictUtf8, leaveOpen: true);
            Require(reader.ReadBytes(12).AsSpan().SequenceEqual("WYUORBITGEO1"u8), "Unknown geometry schema.");
            var count = reader.ReadInt32();
            Require(count is >= 1 and <= 97, "Invalid geometry group count.");
            var groups = new RenderMeshInstance[count];
            for (var group = 0; group < count; group++)
            {
                var translation = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                var positionCount = reader.ReadInt32(); var indexCount = reader.ReadInt32();
                Require(positionCount is >= 0 and <= RenderMesh.MaximumVertexCount &&
                    indexCount is >= 0 and <= RenderMesh.MaximumIndexCount && indexCount % 3 == 0,
                    "Invalid geometry array bounds.");
                Require((long)positionCount * 12 + (long)indexCount * 4 <= stream.Length - stream.Position, "Truncated geometry arrays.");
                var positions = new Vector3[positionCount]; var indices = new uint[indexCount];
                for (var index = 0; index < positions.Length; index++)
                    positions[index] = new(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                for (var index = 0; index < indices.Length; index++) indices[index] = reader.ReadUInt32();
                groups[group] = new(RenderMesh.Create(positions, indices), translation);
            }
            Require(stream.Position == stream.Length, "Trailing geometry bytes.");
            Require(OrbitalCaptureIdentity.ComputeTrianglePositionsSha256(groups) == digest, "Oriented source-triangle digest mismatch.");
            Require(result.TryAdd(digest, groups), "Duplicate geometry identity.");
        }
        return result;
    }

    private static Frame ReadFrame(JsonElement row, Dictionary<string, Context> contexts)
    {
        var native = Property(row, "native");
        var contextSha = Digest(row, "contextSha256");
        Require(contexts.TryGetValue(contextSha, out var context), "Unknown frame context.");
        var publicFrame = Property(native, "Frame");
        var sequence = Unsigned(native, "Sequence");
        Require(sequence > 0 && Unsigned(publicFrame, "Sequence") == sequence, "Native/public sequence mismatch.");
        var expected = Digest(row, "expectedPublicFrameSha256");
        Require(FrameHash(publicFrame, zeroSequence: false) == expected, "Actual public frame differs from submitted frame.");
        using var bindingStream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(bindingStream))
        {
            writer.WriteStartObject(); writer.WriteString("contextSha256", contextSha);
            writer.WriteNumber("Sequence", sequence); writer.WriteString("publicFrameSha256", expected); writer.WriteEndObject();
        }
        Require(Digest(publicFrame, "OrbitalCaptureBinding") == Hash(bindingStream.ToArray()), "Native frame/proof binding mismatch.");
        Require(Digest(native, "TrianglePositionsSha256") == context!.TrianglesSha, "Native source triangles differ from sidecar.");
        var groupCount = Integer(native, "GroupCount");
        Require(groupCount == context.Meshes.Length, "Native group ordering/count differs from source geometry.");
        var owner = Signed(native, "OwnerLifetime"); var fence = Unsigned(native, "QueueFence");
        var process = Integer(native, "ProcessId"); var thread = Unsigned(native, "NativeThreadId");
        var start = Signed(native, "RecordingStartedQpc"); var submitted = Signed(native, "SubmittedQpc");
        Require(owner > 0 && fence > 0 && process > 0 && thread is > 0 and <= uint.MaxValue && start > 0 && submitted >= start,
            "Invalid actual owner, process, thread, fence or clock identity.");
        var width = Integer(native, "Width"); var height = Integer(native, "Height");
        Require(width is > 0 and <= 65536 && height is > 0 and <= 65536, "Invalid actual target dimensions.");
        var masks = new[] { Mask(native, "FrustumRejected"), Mask(native, "HorizonRejected"), Mask(native, "DamageRejected"),
            Mask(native, "TerrainSubmitted"), Mask(native, "Unknown"), OptionalMask(native, "BackFacingRejected") };
        foreach (var mask in masks)
            for (var index = groupCount; index < 128; index++) Require(!mask.Contains(index), "Mask addresses absent geometry.");
        Require(Integer(native, "MarkerIndex") is >= -1 && Integer(native, "MarkerIndex") < groupCount, "Invalid marker index.");
        Require(!row.TryGetProperty("physicalDisplayNs", out var display) || display.ValueKind == JsonValueKind.Null,
            "This capture schema has no physical-display source.");
        long? swapChainLifetime = null;
        if (native.TryGetProperty("SwapChainLifetime", out var lifetime) && lifetime.ValueKind != JsonValueKind.Null)
        {
            var actual = lifetime.GetInt64();
            Require(actual >= 0, "Invalid swap-chain lifetime.");
            if (actual > 0) swapChainLifetime = actual;
        }
        return new(native.Clone(), publicFrame.Clone(), context, contextSha, owner, fence, sequence, process, (uint)thread,
            submitted, width, height, masks, AvailableDuration(row, "cpuHostFrameNs"), AvailableDuration(row, "gpuFrameNs"), swapChainLifetime);
    }

    private static Replay ReplayOracle(Frame frame, Dictionary<(long, ulong), Replay> previous, NativeOrbitVertexTransformProfile vertexTransformProfile, ref long remainingTriangles, ReasonTrace? reasonTrace)
    {
        var n = frame.Native;
        if (Boolean(n, "PreservedColor"))
        {
            var sourceFence = Unsigned(n, "ColorSourceFence");
            if (Boolean(n, "ColorLineageAvailable") && sourceFence < frame.Fence && previous.TryGetValue((frame.Owner, sourceFence), out var prior) &&
                prior.Frame.Sequence == Unsigned(n, "ColorSourceSequence") && prior.Frame.ContextSha == frame.ContextSha &&
                prior.Frame.Width == frame.Width && prior.Frame.Height == frame.Height &&
                FrameHash(prior.Frame.PublicFrame, true) == FrameHash(frame.PublicFrame, true) && prior.Known)
                return new(frame, true, prior.Mismatches, "Verified retained-color lineage; no fresh rejection inferred");
            return new(frame, false, 0, "Unverified retained-color lineage");
        }
        if (!Boolean(n, "Complete") || !Boolean(n, "MatrixAvailable") || Boolean(n, "PartialDamage"))
            return new(frame, false, 0, "Incomplete native decisions, matrix or damage lineage");
        if (!Boolean(n, "BindingValid") || (!Boolean(n, "FrustumEnabled") && frame.Masks[0] != default))
            return new(frame, false, 0, "Inconsistent native binding or frustum policy");
        var matrix = Matrix(Property(n, "WorldViewProjection"));
        var mismatch = 0; var uncertain = false;
        var coreAlternatives = 0; var float32Alternatives = 0;
        var authority = TryAuthority(frame, out var eye, out var radius, out var nearRay);
        ulong triangles = 0; var submittedGroups = 0;
        for (var group = 0; group < frame.Context.Meshes.Length; group++)
        {
            var decisions = frame.Masks.Take(4).Count(value => value.Contains(group)) + (frame.Masks[5].Contains(group) ? 1 : 0);
            if (decisions != 1 || frame.Masks[4].Contains(group))
                return new(frame, false, mismatch, "Missing or contradictory native group decisions");
            if (frame.Masks[0].Contains(group) || frame.Masks[1].Contains(group) || frame.Masks[5].Contains(group))
            {
                var work = frame.Context.Meshes[group].Mesh.Indices.Length / 3;
                if (work > remainingTriangles) return new(frame, false, mismatch, "Oracle work budget exhausted");
                remainingTriangles -= work;
            }
            NativeOrbitOracleResult result;
            if (frame.Masks[0].Contains(group))
            {
                result = NativeOrbitFalseRejectionOracle.CheckFrustum(frame.Context.Meshes[group], matrix);
                result = NativeOrbitFalseRejectionOracle.ResolveFrustumUnknown(frame.Context.Meshes[group], matrix, result,
                    authority && group != Integer(n, "MarkerIndex") && Boolean(n, "HorizonAdmitted") && Boolean(n, "HorizonEvaluated"),
                    eye, radius, nearRay,
                    NativeOrbitFalseRejectionOracle.SupportsCapturedVertexTransformPath(vertexTransformProfile,
                        PathFlag(n, "TexturedDrawPath"), PathFlag(n, "ShadowedDrawPath"), PathFlag(n, "MaterialPipelineBound"),
                        n.TryGetProperty("FusedTerrainStyle", out var fusedStyle) && fusedStyle.ValueKind == JsonValueKind.Null),
                    ref remainingTriangles);
            }
            else if (frame.Masks[1].Contains(group))
                result = authority && group != Integer(n, "MarkerIndex") && Boolean(n, "HorizonAdmitted") && Boolean(n, "HorizonEvaluated")
                    ? NativeOrbitFalseRejectionOracle.CheckHorizon(frame.Context.Meshes[group], eye, radius, nearRay)
                    : new(NativeOrbitOracleVerdict.Unknown, "Missing current core authority or rejected marker", 0);
            else if (frame.Masks[5].Contains(group))
                result = authority && group != Integer(n, "MarkerIndex") && Boolean(n, "HorizonAdmitted") && Boolean(n, "HorizonEvaluated")
                    ? NativeOrbitFalseRejectionOracle.CheckBackFacing(frame.Context.Meshes[group], eye)
                    : new(NativeOrbitOracleVerdict.Unknown, "Missing current core authority or rejected marker", 0);
            else
            {
                if (frame.Masks[3].Contains(group)) { triangles += (ulong)frame.Context.Meshes[group].Mesh.Indices.Length / 3; submittedGroups++; }
                continue;
            }
            reasonTrace?.Group(frame, group, result);
            if (result.Reason == "FrustumUnknownCertifiedCoreAlternative") coreAlternatives++;
            if (result.Reason == "AllTrianglesOutsideFloat32CommonPlanes") float32Alternatives++;
            if (result.Verdict == NativeOrbitOracleVerdict.NotConservativelyRejected) mismatch++;
            uncertain |= result.Verdict == NativeOrbitOracleVerdict.Unknown;
        }
        if (triangles != Unsigned(n, "SubmittedTerrainTriangles") || Unsigned(n, "TerrainColorDrawCalls") < (ulong)submittedGroups)
            return new(frame, false, mismatch, "Actual terrain counters disagree with submitted groups");
        return new(frame, !uncertain, mismatch, uncertain ? "Independent oracle uncertainty" : "Independent source-triangle replay", coreAlternatives, float32Alternatives);
    }

    // Missing/malformed flags cannot establish the restricted successor path. Historical profiles ignore them.
    private static bool? PathFlag(JsonElement native, string name) =>
        native.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False ? value.GetBoolean() : null;

    private static bool TryAuthority(Frame frame, out Vector3 eye, out double radius, out double nearRay)
    {
        eye = default; radius = 0; nearRay = double.NaN;
        var sidecar = frame.Context.Sidecar;
        if (!Boolean(sidecar, "authoritativeAtSubmit")) return false;
        Require(Text(sidecar, "mode") == "Horizon", "Authority attached to an unsupported mode.");
        Require(Text(sidecar, "profile") is "OpaqueVertexTerrain" or "OpaquePbrTerrain", "Unknown opaque profile.");
        var core = Property(sidecar, "core"); var source = Property(sidecar, "source");
        Require(core.ValueKind == JsonValueKind.Object && Same(Property(core, "Descriptor"), Property(sidecar, "descriptor")) &&
            Same(Property(core, "Terrain"), source) && Same(source, Property(sidecar, "currentAtSubmit")), "Inconsistent declared proof publication.");
        Require(Property(Property(sidecar, "descriptor"), "WorldId").GetGuid() != Guid.Empty, "Empty proof world.");
        var sourceEpoch = Unsigned(Property(source, "View"), "RendererEpoch");
        Require(sourceEpoch < ulong.MaxValue && Unsigned(sidecar, "destinationEpoch") == sourceEpoch + 1, "Proof/destination epoch mismatch.");
        radius = Math.Min(Positive(core, "RadiusMeters"), Positive(sidecar, "renderedInnerRadius"));
        var nativeRadius = NullableNumber(frame.Native, "HorizonInnerRadius");
        if (!nativeRadius.HasValue || !(nativeRadius > 0) || nativeRadius.Value > radius + Math.Max(1, radius) * 1e-10) return false;
        // Replay the actual native shell bound, not a larger equally opaque declaration.
        radius = nativeRadius.Value;
        var scene = Property(frame.PublicFrame, "Scene");
        if (scene.ValueKind != JsonValueKind.Object || !Matrix(Property(scene, "World")).IsIdentity || Boolean(scene, "SuppressOrbitalHorizon") ||
            !Matrix4x4.Invert(Matrix(Property(scene, "View")), out var inverse)) return false;
        eye = inverse.Translation;
        var near = Positive(scene, "NearPlane"); var fov = Positive(scene, "VerticalFieldOfView");
        if (!(fov < Math.PI)) return false;
        var halfY = near * Math.Tan(fov * 0.5); var halfX = halfY * ((float)frame.Width / frame.Height);
        nearRay = 0;
        for (var corner = 0; corner < 4; corner++)
        {
            var x = (corner & 1) == 0 ? -halfX : halfX; var y = (corner & 2) == 0 ? -halfY : halfY; var z = -near;
            var dx = x * inverse.M11 + y * inverse.M21 + z * inverse.M31;
            var dy = x * inverse.M12 + y * inverse.M22 + z * inverse.M32;
            var dz = x * inverse.M13 + y * inverse.M23 + z * inverse.M33;
            nearRay = Math.Max(nearRay, Math.Sqrt(dx * dx + dy * dy + dz * dz));
        }
        return double.IsFinite(nearRay);
    }

    private static Present ReadPresent(JsonElement value)
    {
        var result = new Present(Signed(value, "SwapChainLifetime"), Unsigned(value, "CallOrdinal"), Integer(value, "ProcessId"),
            checked((uint)Unsigned(value, "NativeThreadId")), Unsigned(value, "QueueFence"), Signed(value, "BeforeQpc"), Signed(value, "AfterQpc"), Integer(value, "HResult"),
            OptionalSigned(value, "RenderOwnerLifetime"), OptionalUnsigned(value, "RenderFrameSequence"), OptionalUnsigned(value, "RenderQueueFence"));
        Require(result.Lifetime > 0 && result.Ordinal > 0 && result.Process > 0 && result.Thread > 0 && result.Fence > 0 &&
            result.Before > 0 && result.After >= result.Before, "Invalid actual Present identity or call bracket.");
        Require(Unsigned(value, "WindowHandle") > 0 && Unsigned(value, "SwapChainAddress") > 0 &&
            Unsigned(value, "SyncInterval") <= 4 && Unsigned(value, "Flags") <= uint.MaxValue,
            "Missing or invalid native Present call inputs.");
        Require(result.RenderOwner >= 0, "Invalid render-owner linkage.");
        return result;
    }

    private static byte[] ReadBound(string root, JsonElement description, string name)
    {
        var bytes = Read(root, name, FileLimit);
        Require((ulong)bytes.Length == Unsigned(description, "bytes") && Hash(bytes) == Digest(description, "sha256"), "Artifact size/digest mismatch.");
        return bytes;
    }
    private static byte[] Read(string root, string name, int maximum)
    {
        Require(SimpleName().IsMatch(name), "Unsafe artifact name.");
        var path = Path.Combine(root, name); RejectReparse(path);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        Require(stream.Length is > 0 && stream.Length <= maximum, "Artifact byte bound exceeded.");
        var bytes = new byte[checked((int)stream.Length)]; stream.ReadExactly(bytes); return bytes;
    }
    private static void RejectReparse(string path)
    {
        for (var info = new FileInfo(Path.GetFullPath(path)); info is not null; info = info.Directory is { } parent ? new FileInfo(parent.FullName) : null)
            Require((File.GetAttributes(info.FullName) & FileAttributes.ReparsePoint) == 0, "Reparse artifacts are not accepted.");
    }
    private static JsonDocument Parse(byte[] bytes)
    {
        _ = StrictUtf8.GetString(bytes);
        var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 64 });
        try { var nodes = 0; RejectDuplicates(document.RootElement, ref nodes); return document; }
        catch { document.Dispose(); throw; }
    }
    private static void RejectDuplicates(JsonElement value, ref int nodes)
    {
        Require(++nodes <= 500_000, "JSON node bound exceeded.");
        if (value.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in value.EnumerateObject()) { Require(names.Add(property.Name), "Duplicate JSON property."); RejectDuplicates(property.Value, ref nodes); }
        }
        else if (value.ValueKind == JsonValueKind.Array)
            foreach (var item in value.EnumerateArray()) RejectDuplicates(item, ref nodes);
    }
    private static string FrameHash(JsonElement frame, bool zeroSequence)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            foreach (var property in frame.EnumerateObject())
                if (property.Name == "OrbitalCaptureBinding") writer.WriteNull(property.Name);
                else if (zeroSequence && property.Name == "Sequence") writer.WriteNumber(property.Name, 0);
                else property.WriteTo(writer);
            writer.WriteEndObject();
        }
        return Hash(stream.ToArray());
    }
    private static Matrix4x4 Matrix(JsonElement value)
    {
        Span<float> items = stackalloc float[16]; var offset = 0;
        for (var row = 1; row <= 4; row++) for (var column = 1; column <= 4; column++)
        {
            var item = Property(value, $"M{row}{column}").GetSingle();
            Require(float.IsFinite(item), "Nonfinite native matrix."); items[offset++] = item;
        }
        return new(items[0],items[1],items[2],items[3],items[4],items[5],items[6],items[7],items[8],items[9],items[10],items[11],items[12],items[13],items[14],items[15]);
    }
    private static GroupMask Mask(JsonElement value, string name) { var mask = Property(value, name); return new(Unsigned(mask, "Low"), Unsigned(mask, "High")); }
    // Records from engines before normal-cone rejection (Groundwork #212) carry no back-facing mask.
    private static GroupMask OptionalMask(JsonElement value, string name) =>
        value.TryGetProperty(name, out var mask) && mask.ValueKind != JsonValueKind.Null ? new(Unsigned(mask, "Low"), Unsigned(mask, "High")) : default;
    private static bool AvailableDuration(JsonElement value, string name)
    {
        if (!value.TryGetProperty(name, out var item) || item.ValueKind == JsonValueKind.Null) return false;
        var number = item.GetDouble(); Require(double.IsFinite(number) && number > 0 && number <= 1e15, "Invalid duration."); return true;
    }
    private static double? NullableNumber(JsonElement value, string name)
    {
        var item = Property(value, name); if (item.ValueKind == JsonValueKind.Null) return null;
        var number = item.GetDouble(); Require(double.IsFinite(number), "Nonfinite measurement."); return number;
    }
    private static double Positive(JsonElement value, string name) { var number = NullableNumber(value, name); Require(number > 0, "Expected positive finite value."); return number!.Value; }
    private static JsonElement Property(JsonElement value, string name) => value.GetProperty(name);
    private static string Text(JsonElement value, string name) { var text = Property(value, name).GetString(); Require(text is not null && text.Length <= 1024, "Missing or oversized string."); return text!; }
    private static string Digest(JsonElement value, string name) { var digest = Text(value, name); Require(Sha().IsMatch(digest), "Invalid SHA256."); return digest; }
    private static ulong Unsigned(JsonElement value, string name) => Property(value, name).GetUInt64();
    private static long Signed(JsonElement value, string name) => Property(value, name).GetInt64();
    private static long OptionalSigned(JsonElement value, string name) => value.TryGetProperty(name, out var item) ? item.GetInt64() : 0;
    private static ulong OptionalUnsigned(JsonElement value, string name) => value.TryGetProperty(name, out var item) ? item.GetUInt64() : 0;
    private static int Integer(JsonElement value, string name) => Property(value, name).GetInt32();
    private static bool Boolean(JsonElement value, string name) => Property(value, name).GetBoolean();
    private static JsonElement.ArrayEnumerator Array(JsonElement value, string name, int maximum) { var array = Property(value, name); Require(array.ValueKind == JsonValueKind.Array && array.GetArrayLength() <= maximum, "Invalid array bound."); return array.EnumerateArray(); }
    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
    private static bool Same(JsonElement left, JsonElement right) => left.GetRawText() == right.GetRawText();
    private static void Require(bool condition, string message) { if (!condition) throw Invalid(message); }
    private static InvalidDataException Invalid(string message) => new(message);
    [GeneratedRegex("^[A-F0-9]{64}$", RegexOptions.CultureInvariant)] private static partial Regex Sha();
    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9_.-]{0,100}$", RegexOptions.CultureInvariant)] private static partial Regex SimpleName();
    [GeneratedRegex("^native-orbit-[0-9]{4}\\.jsonl$", RegexOptions.CultureInvariant)] private static partial Regex PageName();
    [GeneratedRegex("^geometry-[A-F0-9]{64}\\.bin$", RegexOptions.CultureInvariant)] private static partial Regex GeometryName();
    private readonly record struct GroupMask(ulong Low, ulong High) { internal bool Contains(int group) => group < 64 ? (Low & (1UL << group)) != 0 : (High & (1UL << (group - 64))) != 0; }
    private sealed record Context(JsonElement Sidecar, RenderMeshInstance[] Meshes, string TrianglesSha);
    private sealed record Frame(JsonElement Native, JsonElement PublicFrame, Context Context, string ContextSha, long Owner, ulong Fence,
        ulong Sequence, int Process, uint Thread, long Submitted, int Width, int Height, GroupMask[] Masks, bool CpuAvailable, bool GpuAvailable, long? SwapChainLifetime);
    private sealed record Replay(Frame Frame, bool Known, int Mismatches, string Reason, int CoreAlternatives = 0, int Float32Alternatives = 0);
    private readonly record struct Present(long Lifetime, ulong Ordinal, int Process, uint Thread, ulong Fence, long Before, long After, int Result, long RenderOwner, ulong RenderSequence, ulong RenderFence);
}
