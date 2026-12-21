using System.Text.Json;
using System.Text.RegularExpressions;

// Raw, identity-bound observations. This does not grant renderer or reference qualification.
internal static partial class NativeOrbitCaptureVerifier
{
    internal sealed record FullFrameSample(int Attachment, long Owner, ulong Sequence, ulong Fence, string Phase,
        string Kind, int Index, decimal HostNs, decimal OwnerNs, decimal SubmissionLatencyNs, decimal GpuNs,
        bool ReadbackRecorded);
    internal sealed record FullFramePhase(int Attachment, string Phase, int Warmup, int Measured,
        int Retirement, string Identity, string Coverage, decimal? HostP95, decimal? HostP99,
        decimal? OwnerP95, decimal? OwnerP99, decimal? SubmissionLatencyP95, decimal? SubmissionLatencyP99,
        decimal? GpuP95, decimal? GpuP99);
    internal sealed record FullFrameReport(string ObservationIntegrity, string CaptureCoverage,
        string ReferenceDenominator, string Qualification, string RuntimeImplementation226,
        int NativeFrames, int HostAttempts, int GpuReceipts, int JoinedFrames, int MissingNativeFrames,
        int UnmatchedHostAttempts, int UnmatchedGpuReceipts, int DuplicateOrAmbiguousRecords,
        ulong LostReceipts, IReadOnlyList<FullFrameSample> Samples, IReadOnlyList<FullFramePhase> Phases,
        string CpuMetric, string OwnerMetric, string SubmissionMetric, string GpuScope,
        string Scheduling, string PhysicalDisplay)
    {
        public string ObservationScope { get; init; } = "native-orbit-bound-frames";
        public int ExcludedUnboundGpuRows { get; init; }
    }

    private const string FullFrameGpuScope = "renderer-command-list-excludes-present-other-command-lists-and-timestamp-resolve";
    internal static FullFrameReport VerifyFullFrameTiming(string directory)
    {
        var root = Path.GetFullPath(directory);
        _ = Verify(root, 0, out var capture);
        using var document = Parse(Read(root, "full-frame-timing-inventory.json", FileLimit));
        var inventory = document.RootElement;
        Require(Text(inventory, "schema") == "wyu.native-orbit-full-frame-timing.v1", "Unsupported full-frame schema.");
        Require(Digest(inventory, "nativeManifestSha256") == capture.ManifestSha256, "Full-frame/native inventory mismatch.");
        Require(Text(inventory, "client") == capture.Client && Text(inventory, "renderer") == capture.Renderer &&
            !string.IsNullOrWhiteSpace(capture.Client) && !string.IsNullOrWhiteSpace(capture.Renderer), "Full-frame source identity mismatch.");
        _ = Digest(inventory, "clientSha256"); _ = Digest(inventory, "rendererSha256");
        Require(Text(inventory, "qualification") == "BLOCKED" && Text(inventory, "runtimeImplementation226") == "NO-GO" &&
            Text(inventory, "sourceQualification") == "UNQUALIFIED" && Text(inventory, "physicalDisplay") == "UNAVAILABLE",
            "Raw full-frame timing cannot grant qualification.");
        Require(Text(inventory, "scheduling") == "asynchronous-fence-retirement" &&
            Text(inventory, "cpuScope") == "elapsed-host-frame" && Text(inventory, "gpuScope") == FullFrameGpuScope &&
            Text(inventory, "readbackMode") == "per-frame-recorded" &&
            Text(inventory, "observationScope") == "native-orbit-bound-frames", "Unsupported full-frame endpoint declaration.");
        Require(Unsigned(inventory, "qpcFrequency") == capture.QpcFrequency && capture.QpcFrequency > 0,
            "Full-frame QPC frequency mismatch.");
        Require(Integer(inventory, "capacity") == FrameLimit && Integer(inventory, "ownerCapacity") == TimingOwnerLimit &&
            Integer(inventory, "phaseCapacity") == 64 && Boolean(inventory, "collectionSealed"), "Unsupported or unsealed full-frame storage.");
        var owners = new HashSet<int>();
        var stopped = true;
        foreach (var owner in Array(inventory, "owners", TimingOwnerLimit))
        {
            var id = Integer(owner, "attachmentId");
            Require(id > 0 && owners.Add(id), "Invalid or duplicate full-frame attachment.");
            stopped &= Boolean(owner, "stopped");
        }
        ulong lost = 0;
        foreach (var name in new[] { "hostLost", "gpuLost", "ownerLost", "phaseLost", "invalidHostRows", "lateRows", "traceDropped", "faultedSubmissions" })
            lost = checked(lost + Unsigned(inventory, name));

        var hosts = new List<FullHost>();
        var gpus = new List<FullGpu>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var page in Array(inventory, "pages", 64))
        {
            var name = Text(page, "name");
            Require(FullFramePageName().IsMatch(name) && names.Add(name), "Unsafe or duplicate full-frame page.");
            var bytes = ReadBound(root, page, name);
            Require(bytes.Length > 0 && bytes[^1] == (byte)'\n', "Full-frame page must end in newline.");
            var lines = StrictUtf8.GetString(bytes).Split('\n');
            Require((ulong)(lines.Length - 1) == Unsigned(page, "rows"), "Full-frame row count mismatch.");
            foreach (var line in lines.AsSpan(0, lines.Length - 1))
            {
                Require(line.Length is > 0 and <= 4096 && hosts.Count + gpus.Count < 2 * FrameLimit, "Full-frame row bound.");
                using var rowDocument = Parse(StrictUtf8.GetBytes(line));
                var row = rowDocument.RootElement;
                if (Text(row, "schema") == "wyu.full-frame-host.v1")
                {
                    Require(hosts.Count < FrameLimit, "Too many host attempts.");
                    var h = Property(row, "host");
                    var host = new FullHost(Integer(h, "attachmentId"), Unsigned(h, "sequence"), Text(h, "binding"),
                        Text(h, "phase"), Text(h, "sampleKind"), Integer(h, "sampleIndex"),
                        Signed(h, "hostBeginQpc"), Signed(h, "submitEnterQpc"), Signed(h, "submitReturnQpc"),
                        Text(h, "submissionResult"));
                    Require(owners.Contains(host.Attachment) && host.Sequence > 0 && (host.Kind == "diagnostic" ? host.Index == -1 : host.Index >= 0) &&
                        host.Begin > 0 && host.Enter >= host.Begin && host.End >= host.Enter &&
                        host.Kind is "warmup" or "measured" or "retirement" or "diagnostic" &&
                        host.Result is "Accepted" or "Replaced" or "InvalidFrame" or "StaleSequence" or "NotRunning" or "Closed" or "Faulted" &&
                        host.Phase.Length is > 0 and <= 64 &&
                        (host.Binding.Length == 0 || Sha().IsMatch(host.Binding)), "Invalid host full-frame receipt.");
                    hosts.Add(host);
                }
                else if (Text(row, "schema") == "wyu.full-frame-gpu.v1")
                {
                    Require(gpus.Count < FrameLimit, "Too many full-frame GPU receipts.");
                    var g = Property(row, "gpu");
                    var gpu = new FullGpu(Integer(g, "attachmentId"), Signed(g, "ownerLifetime"), Unsigned(g, "sequence"),
                        Unsigned(g, "drawFence"), Signed(g, "swapChainLifetime"), Unsigned(g, "frameStart"),
                        Unsigned(g, "frameEnd"), Unsigned(g, "gpuFrequency"), Signed(g, "ownerBeginQpc"),
                        Signed(g, "recordBeginQpc"), Signed(g, "submitEndQpc"), Signed(g, "receiptQpc"),
                        Unsigned(g, "qpcFrequency"), Text(g, "status"), Unsigned(g, "droppedSamples"),
                        Boolean(g, "readbackRecorded"), Text(g, "mode"), Boolean(g, "orbitalCaptureBound"));
                    Require(owners.Contains(gpu.Attachment) && gpu.Sequence > 0 && gpu.Status is "Retired" or "Unavailable" &&
                        gpu.QpcFrequency == capture.QpcFrequency && gpu.Mode is "AsynchronousCommandList" or "SerializedLegacyTiming", "Invalid full-frame GPU attachment or status.");
                    if (gpu.Status == "Retired")
                        Require(gpu.Owner > 0 && gpu.Fence > 0 && gpu.SwapChain > 0 &&
                            gpu.Frequency is > 0 and <= 1_000_000_000_000 && gpu.End > gpu.Start &&
                            gpu.Begin > 0 && gpu.Record >= gpu.Begin && gpu.Submit >= gpu.Record && gpu.Receipt >= gpu.Submit,
                            "Invalid retired full-frame clocks/identity.");
                    gpus.Add(gpu);
                }
                else throw Invalid("Unknown full-frame row schema.");
            }
        }
        Require((ulong)hosts.Count == Unsigned(inventory, "hostRows") && (ulong)gpus.Count == Unsigned(inventory, "gpuRows"),
            "Full-frame receipt denominator mismatch.");

        var replaced = Unsigned(inventory, "replacedSubmissions");
        var rejected = Unsigned(inventory, "rejectedSubmissions");
        var faulted = Unsigned(inventory, "faultedSubmissions");
        Require(replaced == (ulong)hosts.Count(h => h.Result == "Replaced") &&
            rejected == (ulong)hosts.Count(h => h.Result is "InvalidFrame" or "StaleSequence" or "NotRunning" or "Closed") &&
            faulted == (ulong)hosts.Count(h => h.Result == "Faulted"), "Submission counters contradict retained host attempts.");
        var storage = stopped && owners.Count > 0 && hosts.Count > 0 && gpus.Count > 0 && lost == 0 && replaced == 0 && rejected == 0;
        Require(Text(inventory, "observationInventory") == (storage ? "RETAINED" : "INCOMPLETE") &&
            !Boolean(inventory, "complete") && Text(inventory, "coverage") == "REQUIRES_OFFLINE_NATIVE_PRESENT_JOIN",
            "Full-frame collector storage or authority declaration contradicts raw observations.");
        var hostGroups = hosts.GroupBy(h => (h.Attachment, h.Sequence, h.Binding)).ToDictionary(g => g.Key, g => g.ToArray());
        var gpuGroups = gpus.GroupBy(g => (g.Owner, g.Fence)).ToDictionary(g => g.Key, g => g.ToArray());
        var presents = capture.Presents.GroupBy(p => (p.RenderOwner, p.RenderFence)).ToDictionary(g => g.Key, g => g.ToArray());
        Require(Unsigned(inventory, "unboundGpuRows") == (ulong)gpus.Count(g => !g.OrbitalBound),
            "Unbound GPU declaration contradicts retained rows.");
        var nativeKeys = capture.Frames.Select(f => (f.Owner, f.Fence)).ToHashSet();
        var excludedUnbound = new HashSet<FullGpu>();
        foreach (var group in gpuGroups)
        {
            foreach (var g in group.Value)
                Require(g.OrbitalBound || !nativeKeys.Contains(group.Key), "An unbound receipt contradicts an actual native Orbit frame.");
            if (group.Value.Length == 1)
            {
                var g = group.Value[0];
                if (!g.OrbitalBound && g.Status == "Retired" && g.Mode == "AsynchronousCommandList" && g.Dropped == 0)
                    excludedUnbound.Add(g);
            }
        }
        var samples = new List<FullFrameSample>();
        var usedHosts = new HashSet<FullHost>();
        var usedGpus = new HashSet<FullGpu>();
        var ambiguous = hostGroups.Values.Sum(g => Math.Max(0, g.Length - 1)) + gpuGroups.Values.Sum(g => Math.Max(0, g.Length - 1));
        foreach (var frame in capture.Frames)
        {
            Require(!frame.CpuAvailable && !frame.GpuAvailable, "Legacy scalar cannot replace raw full-frame timing.");
            var key = (frame.Owner, frame.Fence);
            if (!gpuGroups.TryGetValue(key, out var gs) || gs.Length != 1) continue;
            var g = gs[0];
            var binding = Text(frame.PublicFrame, "OrbitalCaptureBinding");
            if (!g.OrbitalBound || g.Status != "Retired" || g.Mode != "AsynchronousCommandList" || g.Dropped != 0 || g.Sequence != frame.Sequence || g.SwapChain != frame.SwapChainLifetime ||
                !hostGroups.TryGetValue((g.Attachment, frame.Sequence, binding), out var hs) || hs.Length != 1 ||
                !presents.TryGetValue(key, out var ps) || ps.Length != 1) continue;
            var h = hs[0]; var p = ps[0];
            // Owner work may complete before the host TrySubmit returns. Do not invent a queue ordering.
            if (h.Result != "Accepted" || h.Enter > g.Record ||
                g.Record > Signed(frame.Native, "RecordingStartedQpc") || g.Submit < frame.Submitted ||
                p.Result != 0 || p.RenderSequence != frame.Sequence || p.Lifetime != g.SwapChain ||
                p.Process != frame.Process || p.Thread != frame.Thread || p.Before < g.Submit ||
                g.Receipt < frame.Submitted || !usedHosts.Add(h))
            { ambiguous++; continue; }
            usedGpus.Add(g);
            var frequency = (decimal)capture.QpcFrequency;
            decimal Ns(long ticks) => ticks * 1_000_000_000m / frequency;
            var hostNs = Ns(h.End - h.Begin);
            var ownerNs = Ns(g.Submit - g.Begin);
            var latency = Ns(Math.Max(h.End, g.Submit) - h.Begin);
            var gpuNs = (g.End - g.Start) * 1_000_000_000m / g.Frequency;
            Require(hostNs is > 0 and <= 1_000_000_000_000_000m && ownerNs is > 0 and <= 1_000_000_000_000_000m &&
                latency is > 0 and <= 1_000_000_000_000_000m && gpuNs is > 0 and <= 1_000_000_000_000_000m,
                "Invalid or excessive full-frame elapsed interval.");
            samples.Add(new(g.Attachment, g.Owner, g.Sequence, g.Fence, h.Phase, h.Kind, h.Index, hostNs, ownerNs, latency, gpuNs, g.Readback));
        }
        var complete = stopped && owners.Count > 0 && lost == 0 && capture.Frames.Length > 0 &&
            samples.Count == capture.Frames.Length && usedHosts.Count == hosts.Count && usedGpus.Count + excludedUnbound.Count == gpus.Count &&
            ambiguous == 0 && gpus.All(g => g.Dropped == 0);
        var phases = new List<FullFramePhase>();
        var phaseKeys = new HashSet<(int, string)>();
        foreach (var plan in Array(inventory, "phaseplans", 64))
        {
            var attachment = Integer(plan, "attachmentId"); var phase = Text(plan, "phase");
            var warmup = Integer(plan, "warmup"); var measured = Integer(plan, "measured");
            var retirement = Integer(plan, "retirement"); var first = Unsigned(plan, "firstSequence");
            var identity = Digest(plan, "identity");
            Require(owners.Contains(attachment) && phase.Length is > 0 and <= 64 && phaseKeys.Add((attachment, phase)) &&
                warmup >= 0 && measured > 0 && retirement >= 0 && first > 0 &&
                (long)warmup + measured + retirement <= FrameLimit, "Invalid or repeated phase denominator.");
            var expectedCount = checked(warmup + measured + retirement);
            var last = checked(first + (ulong)expectedCount - 1);
            var rows = hosts.Where(h => h.Attachment == attachment && h.Sequence >= first && h.Sequence <= last).ToArray();
            var valid = storage && ambiguous == 0 && rows.Length == expectedCount && rows.Select(h => h.Index).Distinct().Count() == expectedCount &&
                rows.All(h => h.Phase == phase && h.Index >= 0 && h.Index < expectedCount && h.Sequence == checked(first + (ulong)h.Index) &&
                    h.Kind == (h.Index < warmup ? "warmup" : h.Index < warmup + measured ? "measured" : "retirement") &&
                    usedHosts.Contains(h));
            var boundGpuRows = gpus.Where(g => g.Attachment == attachment && g.Sequence >= first && g.Sequence <= last && g.OrbitalBound).ToArray();
            valid &= boundGpuRows.Length == expectedCount && boundGpuRows.All(usedGpus.Contains);
            var phaseRows = rows.Where(usedHosts.Contains).Select(h => (h.Sequence, h.Index)).ToHashSet();
            var selected = samples.Where(s => s.Attachment == attachment && s.Phase == phase && s.Kind == "measured" &&
                phaseRows.Contains((s.Sequence, s.Index))).ToArray();
            valid &= selected.Length == measured && selected.Select(s => s.ReadbackRecorded).Distinct().Count() == 1;
            decimal? Q(Func<FullFrameSample, decimal> select, decimal p) =>
                valid ? selected.Select(select).Order().ElementAt((int)decimal.Ceiling(p * measured) - 1) : null;
            phases.Add(new(attachment, phase, warmup, measured, retirement, identity, valid ? "COMPLETE" : "INCOMPLETE",
                Q(s => s.HostNs, .95m), Q(s => s.HostNs, .99m), Q(s => s.OwnerNs, .95m), Q(s => s.OwnerNs, .99m),
                Q(s => s.SubmissionLatencyNs, .95m), Q(s => s.SubmissionLatencyNs, .99m),
                Q(s => s.GpuNs, .95m), Q(s => s.GpuNs, .99m)));
        }

        // These are per-capture denominators, not proof of five pairs or an installed campaign.
        var reference = complete && phases.Count > 0 && phases.All(p => p.Coverage == "COMPLETE" &&
            p.Warmup == 256 && p.Measured is >= 2000 and <= 4096 && p.Retirement == 1) ? "PER_CAPTURE_COUNTS_COMPLETE" : "INCOMPLETE";
        return new("VALIDATED", complete ? "COMPLETE" : "INCOMPLETE", reference, "BLOCKED", "NO-GO",
            capture.Frames.Length, hosts.Count, gpus.Count, samples.Count, capture.Frames.Length - samples.Count,
            hosts.Count - usedHosts.Count, gpus.Count - usedGpus.Count - excludedUnbound.Count, ambiguous, lost, samples, phases,
            "elapsed-host-frame", "elapsed-owner-attempt-through-submit-return",
            "elapsed-host-through-owner-submission-wall-latency", FullFrameGpuScope,
            "asynchronous-fence-retirement", "UNAVAILABLE") { ExcludedUnboundGpuRows = excludedUnbound.Count };
    }

    [GeneratedRegex("^full-frame-timing-[0-9]{3}\\.jsonl$", RegexOptions.CultureInvariant)]
    private static partial Regex FullFramePageName();
    private sealed record FullHost(int Attachment, ulong Sequence, string Binding, string Phase, string Kind,
        int Index, long Begin, long Enter, long End, string Result);
    private sealed record FullGpu(int Attachment, long Owner, ulong Sequence, ulong Fence, long SwapChain,
        ulong Start, ulong End, ulong Frequency, long Begin, long Record, long Submit, long Receipt,
        ulong QpcFrequency, string Status, ulong Dropped, bool Readback, string Mode, bool OrbitalBound);
}

