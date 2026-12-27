using System.Text.Json;
using System.Text.RegularExpressions;

// Separate timing-only observations. No orbital binding, geometry or source qualification is inferred.
internal static partial class NativeOrbitCaptureVerifier
{
    internal sealed record VolumeFrameSample(ulong Sequence, long Owner, ulong Fence, long SwapChain,
        string Phase, string Kind, int Index, decimal HostNs, decimal OwnerNs, decimal SubmissionLatencyNs, decimal GpuNs);
    internal sealed record VolumeFramePhase(string Phase, int Warmup, int Measured, int Retirement,
        string Identity, string Coverage, decimal? HostP95, decimal? HostP99, decimal? OwnerP95, decimal? OwnerP99,
        decimal? SubmissionLatencyP95, decimal? SubmissionLatencyP99, decimal? GpuP95, decimal? GpuP99);
    internal sealed record VolumeFrameReport(string ObservationIntegrity, string CaptureCoverage, string Qualification,
        string RuntimeImplementation226, string ObservationScope, int HostAttempts, int JoinedFrames, int UnmatchedHosts,
        int DuplicateOrAmbiguousRecords, int GpuRowsOutsideVolumeHosts, ulong LostOrFailedReceipts,
        IReadOnlyList<VolumeFrameSample> Samples, IReadOnlyList<VolumeFramePhase> Phases, string CpuMetric,
        string OwnerMetric, string SubmissionMetric, string GpuScope, string PhysicalDisplay, string Authority);

    internal static VolumeFrameReport VerifyVolumeFullFrameTiming(string directory)
    {
        var root = Path.GetFullPath(directory);
        using var document = Parse(Read(root, "volume-frame-hosts-inventory.json", FileLimit));
        var inventory = document.RootElement;
        Require(Text(inventory, "schema") == "wyu.volume-frame-hosts.v1" &&
            Text(inventory, "qualification") == "UNQUALIFIED" && Text(inventory, "runtimeImplementation226") == "NO-GO" &&
            Text(inventory, "physicalDisplay") == "UNAVAILABLE" && Text(inventory, "geometryAuthority") == "NONE" &&
            Text(inventory, "observationScope") == "volume-camera-host-gpu-present" &&
            !Boolean(inventory, "complete") && Text(inventory, "coverage") == "REQUIRES_OFFLINE_VOLUME_JOIN",
            "Unsupported volume-host schema, scope or authority.");
        Require(Integer(inventory, "capacity") == FrameLimit && Boolean(inventory, "collectionSealed"),
            "Unsealed or unsupported volume-host storage.");
        var process = Integer(inventory, "processId");
        Require(process > 0, "Invalid volume capture process.");

        // Reuse the unchanged strict parser for the shared native/GPU/Present exports.
        // Its orbital coverage may be incomplete: volume rows never acquire orbital reference credit.
        var legacy = VerifyFullFrameTiming(root);
        _ = Verify(root, 0, out var capture);
        var fullBytes = Read(root, "full-frame-timing-inventory.json", FileLimit);
        Require(Digest(inventory, "fullFrameInventorySha256") == Hash(fullBytes) &&
            Digest(inventory, "nativeManifestSha256") == capture.ManifestSha256 &&
            Unsigned(inventory, "qpcFrequency") == capture.QpcFrequency, "Volume/shared inventory identity mismatch.");
        using var fullDocument = Parse(fullBytes);
        var full = fullDocument.RootElement;
        Require(Digest(full, "nativeManifestSha256") == capture.ManifestSha256 &&
            Text(full, "schema") == "wyu.native-orbit-full-frame-timing.v1" &&
            Text(full, "client") == capture.Client && Text(full, "renderer") == capture.Renderer &&
            Unsigned(full, "qpcFrequency") == capture.QpcFrequency && Boolean(full, "collectionSealed"),
            "Shared native inventory changed.");
        var stopped = Boolean(inventory, "stopped");
        var attachments = Array(full, "owners", TimingOwnerLimit).ToArray();
        Require(attachments.Length == 1 && Integer(attachments[0], "attachmentId") == 1 &&
            Boolean(attachments[0], "stopped") == stopped, "Volume/shared attachment mismatch.");

        var hosts = new List<VolumeHost>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var page in Array(inventory, "pages", 64))
        {
            var name = Text(page, "name");
            Require(VolumeHostPageName().IsMatch(name) && names.Add(name), "Unsafe or duplicate volume-host page.");
            foreach (var line in VolumeLines(ReadBound(root, page, name), page))
            {
                Require(hosts.Count < FrameLimit, "Too many volume-host attempts.");
                using var rowDocument = Parse(StrictUtf8.GetBytes(line));
                var row = rowDocument.RootElement;
                Require(Text(row, "schema") == "wyu.volume-frame-host.v1", "Unknown volume-host row.");
                var h = Property(row, "host");
                Require(Integer(h, "attachmentId") == 1 && Text(h, "submissionKind") == "VolumeCamera" &&
                    !h.TryGetProperty("binding", out _), "Volume hosts cannot borrow orbital bindings.");
                var host = new VolumeHost(Unsigned(h, "sequence"), Text(h, "phase"), Text(h, "sampleKind"),
                    Integer(h, "sampleIndex"), Signed(h, "hostBeginQpc"), Signed(h, "submitEnterQpc"),
                    Signed(h, "submitReturnQpc"), Text(h, "submissionResult"));
                Require(host.Sequence > 0 && host.Phase.Length is > 0 and <= 64 &&
                    host.Kind is "warmup" or "measured" or "retirement" or "diagnostic" &&
                    (host.Kind == "diagnostic" ? host.Index == -1 : host.Index >= 0) &&
                    host.Begin > 0 && host.Enter >= host.Begin && host.End >= host.Enter &&
                    host.Result is "Accepted" or "Replaced" or "InvalidFrame" or "StaleSequence" or "NotRunning" or "Closed" or "Faulted",
                    "Invalid volume-host receipt.");
                hosts.Add(host);
            }
        }
        Require((ulong)hosts.Count == Unsigned(inventory, "hostRows"), "Volume-host denominator mismatch.");
        Require(Unsigned(inventory, "replacedSubmissions") == (ulong)hosts.Count(h => h.Result == "Replaced") &&
            Unsigned(inventory, "rejectedSubmissions") == (ulong)hosts.Count(h => h.Result is "InvalidFrame" or "StaleSequence" or "NotRunning" or "Closed") &&
            Unsigned(inventory, "faultedSubmissions") == (ulong)hosts.Count(h => h.Result == "Faulted"),
            "Volume submission counters contradict retained attempts.");
        var lost = legacy.LostReceipts;
        foreach (var field in new[] { "hostLost", "invalidHostRows", "lateRows", "replacedSubmissions", "rejectedSubmissions", "faultedSubmissions" })
            lost = checked(lost + Unsigned(inventory, field));
        lost = checked(lost + Unsigned(full, "replacedSubmissions") + Unsigned(full, "rejectedSubmissions"));

        var gpus = new List<FullGpu>();
        var orbitalHostSequences = new HashSet<ulong>();
        foreach (var page in Array(full, "pages", 64))
            foreach (var line in VolumeLines(ReadBound(root, page, Text(page, "name")), page))
            {
                using var rowDocument = Parse(StrictUtf8.GetBytes(line));
                var row = rowDocument.RootElement;
                if (Text(row, "schema") == "wyu.full-frame-host.v1")
                    orbitalHostSequences.Add(Unsigned(Property(row, "host"), "sequence"));
                else
                {
                    Require(Text(row, "schema") == "wyu.full-frame-gpu.v1" && gpus.Count < FrameLimit,
                        "Unknown or excessive shared GPU row.");
                    var g = Property(row, "gpu");
                    var gpu = new FullGpu(Integer(g, "attachmentId"), Signed(g, "ownerLifetime"), Unsigned(g, "sequence"),
                        Unsigned(g, "drawFence"), Signed(g, "swapChainLifetime"), Unsigned(g, "frameStart"),
                        Unsigned(g, "frameEnd"), Unsigned(g, "gpuFrequency"), Signed(g, "ownerBeginQpc"),
                        Signed(g, "recordBeginQpc"), Signed(g, "submitEndQpc"), Signed(g, "receiptQpc"),
                        Unsigned(g, "qpcFrequency"), Text(g, "status"), Unsigned(g, "droppedSamples"),
                        Boolean(g, "readbackRecorded"), Text(g, "mode"), Boolean(g, "orbitalCaptureBound"));
                    Require(gpu.Attachment == 1 && gpu.Sequence > 0 && gpu.QpcFrequency == capture.QpcFrequency &&
                        gpu.Status is "Retired" or "Unavailable" && gpu.Mode is "AsynchronousCommandList" or "SerializedLegacyTiming",
                        "Invalid shared GPU scope.");
                    if (gpu.Status == "Retired")
                        Require(gpu.Owner > 0 && gpu.Fence > 0 && gpu.SwapChain > 0 &&
                            gpu.Frequency is > 0 and <= 1_000_000_000_000 && gpu.End > gpu.Start &&
                            gpu.Begin > 0 && gpu.Record >= gpu.Begin && gpu.Submit >= gpu.Record && gpu.Receipt >= gpu.Submit,
                            "Invalid shared GPU clocks.");
                    gpus.Add(gpu);
                }
            }
        Require((ulong)gpus.Count == Unsigned(full, "gpuRows"), "Shared GPU denominator changed.");
        var hostGroups = hosts.GroupBy(h => h.Sequence).ToDictionary(g => g.Key, g => g.ToArray());
        var gpuGroups = gpus.GroupBy(g => (g.Attachment, g.Sequence)).ToDictionary(g => g.Key, g => g.ToArray());
        var fences = gpus.GroupBy(g => (g.Owner, g.Fence)).ToDictionary(g => g.Key, g => g.Count());
        var presents = capture.Presents.GroupBy(p => (p.RenderOwner, p.RenderFence)).ToDictionary(g => g.Key, g => g.ToArray());
        var nativeKeys = capture.Frames.Select(f => (f.Owner, f.Fence)).ToHashSet();
        var samples = new List<VolumeFrameSample>();
        var ambiguous = hostGroups.Values.Sum(g => Math.Max(0, g.Length - 1));
        var usedGpus = new HashSet<FullGpu>();
        foreach (var host in hosts)
        {
            if (hostGroups[host.Sequence].Length != 1 || orbitalHostSequences.Contains(host.Sequence)) { ambiguous++; continue; }
            if (!gpuGroups.TryGetValue((1, host.Sequence), out var gs)) continue;
            if (gs.Length != 1) { ambiguous++; continue; }
            var g = gs[0];
            if (fences[(g.Owner, g.Fence)] != 1) { ambiguous++; continue; }
            if (g.OrbitalBound || nativeKeys.Contains((g.Owner, g.Fence)) || g.Status != "Retired" ||
                g.Mode != "AsynchronousCommandList" || g.Dropped != 0 || g.Readback || host.Result != "Accepted" ||
                host.Enter > g.Record || !presents.TryGetValue((g.Owner, g.Fence), out var ps)) continue;
            if (ps.Length != 1) { ambiguous++; continue; }
            var p = ps[0];
            if (p.Process != process || p.RenderSequence != host.Sequence || p.Lifetime != g.SwapChain || p.Result != 0 ||
                p.Before < g.Submit || !usedGpus.Add(g)) continue;
            decimal Ns(long ticks) => ticks * 1_000_000_000m / capture.QpcFrequency;
            var hostNs = Ns(host.End - host.Begin); var ownerNs = Ns(g.Submit - g.Begin);
            var latency = Ns(Math.Max(host.End, g.Submit) - host.Begin);
            var gpuNs = (g.End - g.Start) * 1_000_000_000m / g.Frequency;
            Require(hostNs is > 0 and <= 1_000_000_000_000_000m && ownerNs is > 0 and <= 1_000_000_000_000_000m &&
                latency is > 0 and <= 1_000_000_000_000_000m && gpuNs is > 0 and <= 1_000_000_000_000_000m,
                "Invalid volume elapsed interval.");
            samples.Add(new(host.Sequence, g.Owner, g.Fence, g.SwapChain, host.Phase, host.Kind, host.Index,
                hostNs, ownerNs, latency, gpuNs));
        }

        var storage = stopped && lost == 0 && ambiguous == 0 && gpus.All(g => g.Dropped == 0);
        var phases = new List<VolumeFramePhase>();
        var ranges = new List<(ulong First, ulong Last)>();
        var phaseNames = new HashSet<string>(StringComparer.Ordinal);
        var assigned = new HashSet<ulong>();
        foreach (var plan in Array(inventory, "phaseplans", 64))
        {
            var phase = Text(plan, "phase"); var first = Unsigned(plan, "firstSequence");
            var warmup = Integer(plan, "warmup"); var measured = Integer(plan, "measured"); var retirement = Integer(plan, "retirement");
            var identity = Digest(plan, "identity");
            Require(Integer(plan, "attachmentId") == 1 && phase.Length is > 0 and <= 64 && phase != "orbit" &&
                phaseNames.Add(phase) && first > 0 && warmup >= 0 && measured > 0 && retirement == 1 &&
                (long)warmup + measured + retirement <= FrameLimit, "Invalid or repeated volume phase.");
            var count = checked(warmup + measured + retirement); var last = checked(first + (ulong)count - 1);
            Require(ranges.All(r => first > r.Last || last < r.First), "Overlapping volume phases.");
            ranges.Add((first, last));
            Require(Array(full, "phaseplans", 64).Count(p => SameVolumePhase(p, plan)) == 1,
                "Volume phase disagrees with shared declaration.");
            var rows = hosts.Where(h => h.Sequence >= first && h.Sequence <= last).ToArray();
            foreach (var row in rows) assigned.Add(row.Sequence);
            var valid = storage && rows.Length == count && rows.All(h => h.Phase == phase && h.Index >= 0 && h.Index < count &&
                h.Sequence == checked(first + (ulong)h.Index) &&
                h.Kind == (h.Index < warmup ? "warmup" : h.Index < warmup + measured ? "measured" : "retirement")) &&
                samples.Count(s => s.Sequence >= first && s.Sequence <= last) == count;
            var selected = samples.Where(s => s.Sequence >= first && s.Sequence <= last && s.Kind == "measured").ToArray();
            valid &= selected.Length == measured;
            decimal? Q(Func<VolumeFrameSample, decimal> select, decimal p) =>
                valid ? selected.Select(select).Order().ElementAt((int)decimal.Ceiling(p * measured) - 1) : null;
            phases.Add(new(phase, warmup, measured, retirement, identity, valid ? "COMPLETE" : "INCOMPLETE",
                Q(s => s.HostNs, .95m), Q(s => s.HostNs, .99m), Q(s => s.OwnerNs, .95m), Q(s => s.OwnerNs, .99m),
                Q(s => s.SubmissionLatencyNs, .95m), Q(s => s.SubmissionLatencyNs, .99m), Q(s => s.GpuNs, .95m), Q(s => s.GpuNs, .99m)));
        }
        var complete = storage && phases.Count > 0 && phases.All(p => p.Coverage == "COMPLETE") &&
            samples.Count == hosts.Count && hosts.All(h => h.Kind == "diagnostic" || assigned.Contains(h.Sequence));
        return new("VALIDATED", complete ? "COMPLETE" : "INCOMPLETE", "UNQUALIFIED", "NO-GO",
            "volume-camera-host-gpu-present", hosts.Count, samples.Count, hosts.Count - samples.Count, ambiguous,
            gpus.Count - usedGpus.Count, lost, samples, phases, "elapsed-host-frame", "elapsed-owner-attempt-through-submit-return",
            "elapsed-host-through-owner-submission-wall-latency", FullFrameGpuScope, "UNAVAILABLE",
            "Hash-bound timing declarations only; no geometry, camera, consumed CPU, source, full-route or physical display qualification");
    }

    private static bool SameVolumePhase(JsonElement left, JsonElement right) =>
        Integer(left, "attachmentId") == Integer(right, "attachmentId") && Text(left, "phase") == Text(right, "phase") &&
        Integer(left, "warmup") == Integer(right, "warmup") && Integer(left, "measured") == Integer(right, "measured") &&
        Integer(left, "retirement") == Integer(right, "retirement") && Unsigned(left, "firstSequence") == Unsigned(right, "firstSequence") &&
        Digest(left, "identity") == Digest(right, "identity");

    private static string[] VolumeLines(byte[] bytes, JsonElement page)
    {
        Require(bytes.Length > 0 && bytes[^1] == (byte)'\n', "Volume/shared page must end in newline.");
        var lines = StrictUtf8.GetString(bytes).Split('\n');
        Require((ulong)(lines.Length - 1) == Unsigned(page, "rows") && lines.Length <= 2 * FrameLimit + 1 &&
            lines.AsSpan(0, lines.Length - 1).ToArray().All(l => l.Length is > 0 and <= 4096), "Volume/shared row bound.");
        return lines[..^1];
    }

    [GeneratedRegex("^volume-frame-hosts-[0-9]{3}\\.jsonl$", RegexOptions.CultureInvariant)]
    private static partial Regex VolumeHostPageName();
    private sealed record VolumeHost(ulong Sequence, string Phase, string Kind, int Index, long Begin, long Enter, long End, string Result);
}
