using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

internal static class NativeOrbitFullFrameTimingVerifierProbe
{
    internal static void Verify()
    {
        var root = Path.Combine(Path.GetTempPath(), "wyu-full-frame-proof-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var count = 0;
        try
        {
            Accept("complete-diagnostic", _ => { }, r => r.CaptureCoverage == "COMPLETE" &&
                r.ReferenceDenominator == "INCOMPLETE" && r.Samples.Count == 1 && r.Phases[0].HostP99 is > 0 &&
                r.Qualification == "BLOCKED" && r.PhysicalDisplay == "UNAVAILABLE");
            Accept("owner-finishes-before-host-return", f => f.Host["submitReturnQpc"] = 119L,
                r => r.Samples[0].SubmissionLatencyNs == r.Samples[0].HostNs);
            Accept("host-finishes-before-owner-return", f => f.Host["submitReturnQpc"] = 100L,
                r => r.Samples[0].SubmissionLatencyNs > r.Samples[0].HostNs);
            Accept("owner-attempt-precedes-host-start", f => f.Gpu["ownerBeginQpc"] = 60L,
                r => r.CaptureCoverage == "COMPLETE");
            Accept("replaced-is-not-complete", f => { f.Host["submissionResult"] = "Replaced"; f.Inventory["replacedSubmissions"] = 1; },
                r => r.CaptureCoverage == "INCOMPLETE" && r.Phases[0].HostP99 is null);
            Accept("missing-host", f => f.Rows.RemoveAt(0), r => r.JoinedFrames == 0 && r.CaptureCoverage == "INCOMPLETE");
            Accept("missing-gpu", f => f.Rows.RemoveAt(1), r => r.JoinedFrames == 0);
            Accept("duplicate-host", f => f.Rows.Add(f.Rows[0].DeepClone().AsObject()), r => r.JoinedFrames == 0);
            Accept("duplicate-gpu", f => f.Rows.Add(f.Rows[1].DeepClone().AsObject()), r => r.JoinedFrames == 0);
            Accept("wrong-owner", f => f.Gpu["ownerLifetime"] = 78L, r => r.JoinedFrames == 0);
            Accept("wrong-binding", f => f.Host["binding"] = new string('A', 64), r => r.JoinedFrames == 0);
            Accept("wrong-sequence", f => f.Gpu["sequence"] = 2UL, r => r.JoinedFrames == 0);
            Accept("wrong-swapchain", f => f.Gpu["swapChainLifetime"] = 2L, r => r.JoinedFrames == 0);
            Accept("failed-present", f => f.Native.Rows[1]["present"]!["HResult"] = -1,
                r => r.JoinedFrames == 0);
            Accept("overflow", f => f.Inventory["gpuLost"] = 1, r => r.CaptureCoverage == "INCOMPLETE");
            Accept("late", f => f.Inventory["lateRows"] = 1, r => r.CaptureCoverage == "INCOMPLETE");
            Accept("unstopped", f => f.Inventory["owners"]![0]!["stopped"] = false, r => r.CaptureCoverage == "INCOMPLETE");
            Accept("incomplete-phase", f => f.Inventory["phaseplans"]![0]!["measured"] = 2,
                r => r.Phases[0].GpuP99 is null);
            Accept("no-partial-warmup", f => f.Host["sampleKind"] = "warmup",
                r => r.Phases[0].HostP99 is null);
            Accept("query-ring-drop", f => f.Gpu["droppedSamples"] = 1UL, r => r.JoinedFrames == 0);

            Accept("record-start-after-native-record", f => f.Gpu["recordBeginQpc"]=105L,
                r => r.JoinedFrames==0 && r.Phases[0].GpuP99 is null);
            Accept("owner-end-before-native-submit", f => f.Gpu["submitEndQpc"]=100L,
                r => r.JoinedFrames==0 && r.Phases[0].OwnerP99 is null);
            Accept("explicit-unbound-row-retained-without-credit", f => {
                var row=f.Rows[1].DeepClone().AsObject(); var g=row["gpu"]!;
                g["ownerLifetime"]=88L; g["sequence"]=2UL; g["drawFence"]=2UL; g["orbitalCaptureBound"]=false; f.Rows.Add(row);
            }, r => r.ExcludedUnboundGpuRows==1 && r.JoinedFrames==1 && r.CaptureCoverage=="COMPLETE" && r.Phases[0].Coverage=="COMPLETE");
            Accept("unavailable-unbound-row-is-not-excluded", f => {
                var row=f.Rows[1].DeepClone().AsObject(); var g=row["gpu"]!;
                g["ownerLifetime"]=88L; g["sequence"]=2UL; g["drawFence"]=2UL; g["orbitalCaptureBound"]=false; g["status"]="Unavailable"; f.Rows.Add(row);
            }, r => r.ExcludedUnboundGpuRows==0 && r.CaptureCoverage=="INCOMPLETE");
            Reject("unbound-flag-contradicts-native", f => f.Gpu["orbitalCaptureBound"]=false);
            Accept("orphan-bound-attempt-inside-phase-blocks-quantiles", f => {
                var row=f.Rows[1].DeepClone().AsObject(); row["gpu"]!["ownerLifetime"]=88L; row["gpu"]!["drawFence"]=2UL; f.Rows.Add(row);
            }, r => r.ExcludedUnboundGpuRows==0 && r.UnmatchedGpuReceipts==1 && r.Phases[0].Coverage=="INCOMPLETE" && r.Phases[0].GpuP99 is null);
            Accept("serialized-mode-never-credited", f => f.Gpu["mode"] = "SerializedLegacyTiming",
                r => r.JoinedFrames == 0 && r.Phases[0].GpuP99 is null);
            Accept("diagnostic-inside-plan-is-missing-population", f => { f.Host["sampleKind"]="diagnostic"; f.Host["sampleIndex"]=-1; },
                r => r.Phases[0].HostP99 is null);
            Accept("unrelated-diagnostic-outside-plan", f => {
                var extra=f.Rows[0].DeepClone().AsObject(); extra["host"]!["sequence"]=2UL;
                extra["host"]!["sampleKind"]="diagnostic"; extra["host"]!["sampleIndex"]=-1; f.Rows.Add(extra);
            }, r => r.CaptureCoverage=="INCOMPLETE" && r.Phases[0].Coverage=="COMPLETE" && r.Phases[0].HostP99 is >0);
            Reject("reversed-host", f => f.Host["submitReturnQpc"] = 84L);
            Reject("bad-owner-clock", f => f.Gpu["recordBeginQpc"] = 69L);
            Reject("bad-gpu-clock", f => f.Gpu["frameEnd"] = 100UL);
            Reject("zero-frequency", f => f.Gpu["gpuFrequency"] = 0UL);
            Reject("wrong-qpc", f => f.Gpu["qpcFrequency"] = 3UL);
            Reject("unknown-attachment", f => f.Gpu["attachmentId"] = 2);
            Reject("unknown-result", f => f.Host["submissionResult"] = "Success");
            Reject("fake-qualification", f => f.Inventory["qualification"] = "PASSED");
            Reject("legacy-scheduling", f => f.Inventory["scheduling"] = "serialized-prior-queue-idle");
            Reject("unsealed", f => f.Inventory["collectionSealed"] = false);
            Reject("repeated-phase", f => f.Inventory["phaseplans"]!.AsArray().Add(f.Inventory["phaseplans"]![0]!.DeepClone()));
            Reject("denominator-overflow", f => f.Inventory["phaseplans"]![0]!["warmup"] = int.MaxValue);

            var malformed = Fixture.Create(root, "bad-hash"); malformed.Flush();
            malformed.Inventory["pages"]![0]!["sha256"] = new string('A', 64); malformed.WriteInventory();
            MustReject(malformed, "bad-hash");
            var counters=Fixture.Create(root,"contradictory-counters"); counters.Flush();
            counters.Inventory["rejectedSubmissions"]=1; counters.Inventory["observationInventory"]="INCOMPLETE"; counters.WriteInventory();
            MustReject(counters,"contradictory-counters");
            var storage=Fixture.Create(root,"contradictory-storage"); storage.Inventory["gpuLost"]=1; storage.Flush();
            storage.Inventory["observationInventory"]="RETAINED"; storage.WriteInventory(); MustReject(storage,"contradictory-storage");
            Console.WriteLine($"PASS: {count} full-frame raw endpoint, identity, denominator and failure controls; no native evidence.");
        }
        finally { Directory.Delete(root, true); }

        void Accept(string name, Action<Fixture> mutate, Func<NativeOrbitCaptureVerifier.FullFrameReport, bool> predicate)
        {
            var f = Fixture.Create(root, name); mutate(f); f.Flush();
            if (!predicate(NativeOrbitCaptureVerifier.VerifyFullFrameTiming(f.Root)))
                throw new InvalidOperationException("Full-frame regression: " + name);
            count++;
        }
        void Reject(string name, Action<Fixture> mutate)
        {
            var f = Fixture.Create(root, name); mutate(f); f.Flush(); MustReject(f, name);
        }
        void MustReject(Fixture f, string name)
        {
            try { NativeOrbitCaptureVerifier.VerifyFullFrameTiming(f.Root); }
            catch (Exception e) when (e is InvalidDataException or JsonException or ArgumentException or
                InvalidOperationException or OverflowException or KeyNotFoundException)
            { count++; return; }
            throw new InvalidOperationException("Full-frame malformed fixture accepted: " + name);
        }
    }

    private sealed class Fixture
    {
        internal required NativeOrbitCaptureVerifierProbe.Fixture Native;
        internal required List<JsonObject> Rows;
        internal required JsonObject Inventory;
        internal string Root => Native.Root;
        internal JsonObject Host => Rows[0]["host"]!.AsObject();
        internal JsonObject Gpu => Rows[1]["gpu"]!.AsObject();
        internal static Fixture Create(string root, string name)
        {
            var n = NativeOrbitCaptureVerifierProbe.Fixture.Create(root, name);
            n.Native["OwnerLifetime"] = 77L; n.Native["Sequence"] = 1UL; n.Native["QueueFence"] = 1UL;
            n.Native["RecordingStartedQpc"] = 100L; n.Native["SubmittedQpc"] = 110L;
            var p = n.Rows[1]["present"]!;
            p["RenderOwnerLifetime"] = 77L; p["RenderFrameSequence"] = 1UL; p["RenderQueueFence"] = 1UL;
            p["BeforeQpc"] = 120L; p["AfterQpc"] = 130L;
            n.Manifest["client"] = "synthetic-client"; n.Manifest["renderer"] = "synthetic-renderer";
            var binding = n.Native["Frame"]!["OrbitalCaptureBinding"]!.GetValue<string>();
            var rows = new List<JsonObject>
            {
                JsonSerializer.SerializeToNode(new { schema = "wyu.full-frame-host.v1", host = new {
                    attachmentId=1, sequence=1UL, binding, phase="orbit", sampleKind="measured", sampleIndex=0,
                    hostBeginQpc=80L, submitEnterQpc=85L, submitReturnQpc=100L, submissionResult="Accepted" } })!.AsObject(),
                JsonSerializer.SerializeToNode(new { schema = "wyu.full-frame-gpu.v1", gpu = new {
                    attachmentId=1, ownerLifetime=77L, sequence=1UL, drawFence=1UL, swapChainLifetime=1L,
                    frameStart=100UL, frameEnd=200UL, gpuFrequency=1_000_000UL, ownerBeginQpc=70L,
                    recordBeginQpc=90L, submitEndQpc=115L, receiptQpc=150L, qpcFrequency=10_000_000UL,
                    status="Retired", droppedSamples=0UL, readbackRecorded=false, mode="AsynchronousCommandList",orbitalCaptureBound=true } })!.AsObject()
            };
            var inventory = JsonSerializer.SerializeToNode(new {
                schema="wyu.native-orbit-full-frame-timing.v1", nativeManifestSha256=new string('A',64),
                client="synthetic-client",renderer="synthetic-renderer",clientSha256=new string('B',64),rendererSha256=new string('C',64),
                qualification="BLOCKED",runtimeImplementation226="NO-GO",sourceQualification="UNQUALIFIED",physicalDisplay="UNAVAILABLE",qpcFrequency=10_000_000UL,
                observationScope="native-orbit-bound-frames",unboundGpuRows=0,
                scheduling="asynchronous-fence-retirement",cpuScope="elapsed-host-frame",
                gpuScope="renderer-command-list-excludes-present-other-command-lists-and-timestamp-resolve",readbackMode="per-frame-recorded",
                capacity=32768,ownerCapacity=8,phaseCapacity=64,collectionSealed=true,hostRows=1,gpuRows=1,
                observationInventory="RETAINED",complete=false,coverage="REQUIRES_OFFLINE_NATIVE_PRESENT_JOIN",
                hostLost=0,gpuLost=0,ownerLost=0,phaseLost=0,invalidHostRows=0,lateRows=0,traceDropped=0,
                faultedSubmissions=0,replacedSubmissions=0,rejectedSubmissions=0,
                owners=new[]{new{attachmentId=1,stopped=true}},
                phaseplans=new[]{new{attachmentId=1,phase="orbit",warmup=0,measured=1,retirement=0,firstSequence=1UL,identity=new string('D',64)}},
                pages=Array.Empty<object>() })!.AsObject();
            return new() { Native=n,Rows=rows,Inventory=inventory };
        }
        internal void Flush()
        {
            Native.Flush();
            var bytes=Encoding.UTF8.GetBytes(string.Join('\n',Rows.Select(row=>row.ToJsonString()))+"\n");
            File.WriteAllBytes(Path.Combine(Root,"full-frame-timing-000.jsonl"),bytes);
            Inventory["pages"]=JsonSerializer.SerializeToNode(new[]{new{name="full-frame-timing-000.jsonl",bytes=bytes.Length,rows=Rows.Count,sha256=Hash(bytes)}});
            Inventory["nativeManifestSha256"]=Hash(File.ReadAllBytes(Path.Combine(Root,"manifest.json")));
            var rejected=Rows.Count(r=>r.ContainsKey("host") && r["host"]!["submissionResult"]!.GetValue<string>() is "InvalidFrame" or "StaleSequence" or "NotRunning" or "Closed");
            Inventory["rejectedSubmissions"]=rejected;
            var lossNames=new[]{"hostLost","gpuLost","ownerLost","phaseLost","invalidHostRows","lateRows","traceDropped","faultedSubmissions","replacedSubmissions","rejectedSubmissions"};
            Inventory["observationInventory"]=Rows.Any(r=>r.ContainsKey("host")) && Rows.Any(r=>r.ContainsKey("gpu")) && Inventory["owners"]![0]!["stopped"]!.GetValue<bool>() && lossNames.All(n=>Inventory[n]!.GetValue<int>()==0) ? "RETAINED" : "INCOMPLETE";
            Inventory["unboundGpuRows"]=Rows.Count(r=>r.ContainsKey("gpu") && !r["gpu"]!["orbitalCaptureBound"]!.GetValue<bool>());
            Inventory["hostRows"]=Rows.Count(r=>r.ContainsKey("host")); Inventory["gpuRows"]=Rows.Count(r=>r.ContainsKey("gpu"));
            WriteInventory();
        }
        internal void WriteInventory()=>File.WriteAllText(Path.Combine(Root,"full-frame-timing-inventory.json"),Inventory.ToJsonString());
    }
    private static string Hash(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes));
}

