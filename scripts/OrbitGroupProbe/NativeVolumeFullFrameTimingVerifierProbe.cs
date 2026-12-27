using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Groundwork.Rendering;

internal static class NativeVolumeFullFrameTimingVerifierProbe
{
    internal static void Verify()
    {
        var root = Path.Combine(Path.GetTempPath(), "wyu-volume-frame-proof-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var count = 0;
        try
        {
            Accept("complete-near", _ => { }, r => r.CaptureCoverage == "COMPLETE" && r.JoinedFrames == 3 &&
                r.Phases[0].HostP99 is > 0 && r.Qualification == "UNQUALIFIED" && r.PhysicalDisplay == "UNAVAILABLE" &&
                r.ObservationScope == "volume-camera-host-gpu-present");
            Accept("owner-before-host", f => f.Hosts[1]["host"]!["submitReturnQpc"] = 319L,
                r => r.CaptureCoverage == "COMPLETE" && r.Samples[1].SubmissionLatencyNs == r.Samples[1].HostNs);
            Accept("missing-host", f => f.Hosts.RemoveAt(1), Incomplete);
            Accept("no-hosts", f => f.Hosts.Clear(), Incomplete);
            Accept("missing-gpu", f => f.Gpus.RemoveAt(1), Incomplete);
            Accept("no-gpus", f => f.Gpus.Clear(), Incomplete);
            Accept("missing-present", f => f.Native.Rows.RemoveAt(2), Incomplete);
            Accept("duplicate-host", f => f.Hosts.Add(f.Hosts[1].DeepClone().AsObject()), Incomplete);
            Accept("duplicate-gpu", f => f.Gpus.Add(f.Gpus[1].DeepClone().AsObject()), Incomplete);
            Accept("duplicate-present", f => {
                var duplicate=f.Native.Rows[2].DeepClone().AsObject(); duplicate["present"]!["CallOrdinal"]=999UL;
                f.Native.Rows.Add(duplicate);
            }, Incomplete);
            Accept("owner-sequence-ambiguity", f => {
                var duplicate=f.Gpus[1].DeepClone().AsObject(); duplicate["gpu"]!["ownerLifetime"]=78L; f.Gpus.Add(duplicate);
            }, Incomplete);
            Accept("wrong-owner", f => f.Gpus[1]["gpu"]!["ownerLifetime"] = 78L, Incomplete);
            Accept("wrong-process", f => f.Native.Rows[2]["present"]!["ProcessId"] = 999, Incomplete);
            Accept("wrong-fence", f => f.Gpus[1]["gpu"]!["drawFence"] = 999UL, Incomplete);
            Accept("wrong-sequence", f => f.Native.Rows[2]["present"]!["RenderFrameSequence"] = 999UL, Incomplete);
            Accept("wrong-swapchain", f => f.Gpus[1]["gpu"]!["swapChainLifetime"] = 2L, Incomplete);
            Accept("failed-present", f => f.Native.Rows[2]["present"]!["HResult"] = -1, Incomplete);
            Accept("early-present", f => f.Native.Rows[2]["present"]!["BeforeQpc"] = 200L, Incomplete);
            Accept("late-host-enter", f => { f.Hosts[1]["host"]!["submitEnterQpc"] = 291L; f.Hosts[1]["host"]!["submitReturnQpc"] = 300L; }, Incomplete);
            Accept("readback", f => f.Gpus[1]["gpu"]!["readbackRecorded"] = true, Incomplete);
            Accept("orbital-scope", f => f.Gpus[1]["gpu"]!["orbitalCaptureBound"] = true, Incomplete);
            Accept("serialized", f => f.Gpus[1]["gpu"]!["mode"] = "SerializedLegacyTiming", Incomplete);
            Accept("unavailable", f => f.Gpus[1]["gpu"]!["status"] = "Unavailable", Incomplete);
            Accept("gpu-drop", f => f.Gpus[1]["gpu"]!["droppedSamples"] = 1UL, Incomplete);
            foreach (var result in new[] { "Replaced", "Faulted", "Closed", "InvalidFrame", "StaleSequence", "NotRunning" })
                Accept("submission-" + result, f => f.Hosts[1]["host"]!["submissionResult"] = result, Incomplete);
            foreach (var loss in new[] { "hostLost", "invalidHostRows", "lateRows" })
                Accept(loss, f => f.Inventory[loss] = 1UL, Incomplete);
            Accept("shared-gpu-loss", f => f.Full["gpuLost"] = 1UL, Incomplete);
            Accept("unstopped", f => { f.Inventory["stopped"] = false; f.Full["owners"]![0]!["stopped"] = false; }, Incomplete);
            Accept("wrong-index", f => f.Hosts[1]["host"]!["sampleIndex"] = 0, Incomplete);
            Accept("wrong-kind", f => f.Hosts[1]["host"]!["sampleKind"] = "warmup", Incomplete);
            Reject("near-binding", f => f.Hosts[1]["host"]!["binding"] = new string('A',64));
            Reject("wrong-attachment", f => f.Hosts[1]["host"]!["attachmentId"] = 2);
            Reject("wrong-gpu-attachment", f => f.Gpus[1]["gpu"]!["attachmentId"] = 2);
            Reject("wrong-phase", f => f.Inventory["phaseplans"]![0]!["phase"] = "landing");
            Reject("changed-denominator", f => f.Inventory["phaseplans"]![0]!["measured"] = 2);
            Reject("orbital-phase", f => { f.Inventory["phaseplans"]![0]!["phase"]="orbit"; f.Full["phaseplans"]![0]!["phase"]="orbit"; });
            Reject("duplicate-phase", f => f.Inventory["phaseplans"]!.AsArray().Add(f.Inventory["phaseplans"]![0]!.DeepClone()));
            Reject("qualified", f => f.Inventory["qualification"] = "PASSED");
            Reject("physical", f => f.Inventory["physicalDisplay"] = "PASSED");
            Reject("geometry", f => f.Inventory["geometryAuthority"] = "AUTHORITATIVE");
            Reject("unsealed", f => f.Inventory["collectionSealed"] = false);
            Reject("wrong-clock", f => f.Inventory["qpcFrequency"] = 3UL);
            Reject("oversized-page-list", f => {
                var pages = new JsonArray(); for(var i=0;i<65;i++) pages.Add(new JsonObject()); f.OverridePages=pages;
            });
            Reject("unsafe-page", f => f.UnsafePage = "../near.jsonl");
            Reject("invalid-gpu-clock", f => f.Gpus[1]["gpu"]!["gpuFrequency"] = 0UL);
            Reject("negative-host-clock", f => f.Hosts[1]["host"]!["hostBeginQpc"] = -1L);
            var stale=Fixture.Create(root,"stale-shared-hash"); stale.Flush();
            stale.Inventory["fullFrameInventorySha256"]=new string('F',64); stale.WriteInventory(); MustReject(stale);
            var counters=Fixture.Create(root,"contradictory-counters"); counters.Flush();
            counters.Inventory["faultedSubmissions"]=1UL; counters.WriteInventory(); MustReject(counters);
            Console.WriteLine($"PASS: {count} volume host/GPU/Present scope, denominator and failure controls; no native evidence.");
        }
        finally { Directory.Delete(root,true); }

        static bool Incomplete(NativeOrbitCaptureVerifier.VolumeFrameReport r) =>
            r.CaptureCoverage == "INCOMPLETE" && r.Phases.All(p=>p.HostP99 is null && p.GpuP99 is null);
        void Accept(string name, Action<Fixture> mutate, Func<NativeOrbitCaptureVerifier.VolumeFrameReport,bool> predicate)
        {
            var f=Fixture.Create(root,name); mutate(f); f.Flush();
            if(!predicate(NativeOrbitCaptureVerifier.VerifyVolumeFullFrameTiming(f.Root)))
                throw new InvalidOperationException("Volume frame regression: "+name);
            // This separate proof must never promote the existing orbital population.
            if(NativeOrbitCaptureVerifier.VerifyFullFrameTiming(f.Root).Qualification != "BLOCKED")
                throw new InvalidOperationException("Volume proof promoted orbital qualification.");
            count++;
        }
        void Reject(string name, Action<Fixture> mutate) { var f=Fixture.Create(root,name); mutate(f); f.Flush(); MustReject(f); }
        void MustReject(Fixture f)
        {
            try { NativeOrbitCaptureVerifier.VerifyVolumeFullFrameTiming(f.Root); }
            catch(Exception e) when(e is InvalidDataException or JsonException or ArgumentException or InvalidOperationException or
                OverflowException or KeyNotFoundException or IOException) { count++; return; }
            throw new InvalidOperationException("Malformed volume fixture accepted: "+f.Root);
        }
    }

    internal static void VerifyCollector(Assembly client)
    {
        var type=client.GetType("WorldsYetUnseen.Client.FullFrameReceipts",true)!;
        VerifyReferenceRequests(type);
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
        var instance=Activator.CreateInstance(type,nonPublic:true)!;
        var root=Path.Combine(Path.GetTempPath(),"wyu-volume-collector-proof-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            type.GetMethod("DeclarePhase",flags)!.Invoke(instance,["surface",2UL,1,1,1,new string('D',64),true]);
            var host=type.GetMethod("VolumeHost",flags)!;
            host.Invoke(instance,[2UL,80L,85L,100L,RenderSubmissionResult.Accepted]);
            host.Invoke(instance,[3UL,180L,185L,200L,RenderSubmissionResult.Replaced]);
            host.Invoke(instance,[4UL,280L,285L,300L,null]);
            // An unbound orbital receipt still violates its original host-binding obligation.
            type.GetMethod("Host",flags)!.Invoke(instance,[9UL,null,380L,385L,400L,RenderSubmissionResult.Accepted,"orbit"]);
            File.WriteAllText(Path.Combine(root,"manifest.json"),"{}");
            type.GetMethod("Export",flags)!.Invoke(instance,[root]);
            using var volume=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root,"volume-frame-hosts-inventory.json")));
            using var orbital=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root,"full-frame-timing-inventory.json")));
            var v=volume.RootElement; var o=orbital.RootElement;
            if(v.GetProperty("hostRows").GetInt32()!=3 || v.GetProperty("replacedSubmissions").GetInt32()!=1 ||
                v.GetProperty("faultedSubmissions").GetInt32()!=1 || v.GetProperty("qualification").GetString()!="UNQUALIFIED" ||
                o.GetProperty("hostRows").GetInt32()!=1 || o.GetProperty("invalidHostRows").GetInt32()!=1 ||
                o.GetProperty("schema").GetString()!="wyu.native-orbit-full-frame-timing.v1" ||
                o.GetProperty("qualification").GetString()!="BLOCKED")
                throw new InvalidOperationException("Collector crossed volume/orbital storage or authority boundaries.");
            var rows=File.ReadAllLines(Path.Combine(root,"volume-frame-hosts-000.jsonl"));
            for(var i=0;i<rows.Length;i++)
            {
                using var row=JsonDocument.Parse(rows[i]); var h=row.RootElement.GetProperty("host");
                if(h.GetProperty("phase").GetString()!="surface" || h.GetProperty("sampleIndex").GetInt32()!=i ||
                    h.GetProperty("sampleKind").GetString()!=(i==0?"warmup":i==1?"measured":"retirement") ||
                    h.TryGetProperty("binding",out _)) throw new InvalidOperationException("Invalid exported volume phase receipt.");
            }
            host.Invoke(instance,[5UL,400L,410L,420L,RenderSubmissionResult.Accepted]);
            if((long)type.GetField("_volumeLate",flags)!.GetValue(instance)! != 1)
                throw new InvalidOperationException("Late volume attempt was not counted.");
            var bounded=Activator.CreateInstance(type,nonPublic:true)!;
            type.GetField("_volumeHostCount",flags)!.SetValue(bounded,32768);
            host.Invoke(bounded,[1UL,10L,11L,12L,RenderSubmissionResult.Accepted]);
            if((long)type.GetField("_volumeHostLost",flags)!.GetValue(bounded)! != 1)
                throw new InvalidOperationException("Volume host overflow did not fail closed.");
            Console.WriteLine("PASS: actual client volume storage/export, accepted/replaced/faulted, phase kinds, late rows and unchanged orbital binding guard; no renderer created.");
        }
        finally { Directory.Delete(root,true); }
    }

    private static void VerifyReferenceRequests(Type type)
    {
        const BindingFlags flags=BindingFlags.Static|BindingFlags.NonPublic;
        var select=type.GetMethod("ReferenceSamplesFor",flags)!;
        var valid=type.GetMethod("ValidReferenceRequest",flags)!;
        var previous=Environment.GetEnvironmentVariable("WYU_ORBIT_FULL_FRAME_REFERENCE");
        string[] phases=["surface","ascent","orbit","return","landing"];
        try
        {
            foreach(var phase in phases)
            {
                Environment.SetEnvironmentVariable("WYU_ORBIT_FULL_FRAME_REFERENCE",phase);
                foreach(var candidate in phases)
                    if((bool)select.Invoke(null,[candidate])! != (candidate==phase))
                        throw new InvalidOperationException("Reference population crossed phase boundaries.");
                if(!(bool)valid.Invoke(null,[phase,"1",true])! ||
                    (bool)valid.Invoke(null,[phase,"0",true])! ||
                    (bool)valid.Invoke(null,[phase,"1",false])!)
                    throw new InvalidOperationException("Reference phase lost its explicit timing/collection guards.");
            }
            foreach(var invalid in new string?[]{null,"","all","Surface","orbit ","surface,orbit"})
            {
                Environment.SetEnvironmentVariable("WYU_ORBIT_FULL_FRAME_REFERENCE",invalid);
                if((bool)valid.Invoke(null,[invalid,"1",true])! ||
                    phases.Any(p=>(bool)select.Invoke(null,[p])!))
                    throw new InvalidOperationException("Invalid or multiple reference phase admitted.");
            }
            Console.WriteLine("PASS: actual client single-phase selection and explicit timing/collection request guards; no renderer created.");
        }
        finally { Environment.SetEnvironmentVariable("WYU_ORBIT_FULL_FRAME_REFERENCE",previous); }
    }

    private sealed class Fixture
    {
        internal required NativeOrbitCaptureVerifierProbe.Fixture Native;
        internal required JsonObject Full;
        internal required JsonObject Inventory;
        internal List<JsonObject> Hosts {get;}=[];
        internal List<JsonObject> Gpus {get;}=[];
        internal JsonArray? OverridePages;
        internal string? UnsafePage;
        internal string Root=>Native.Root;
        internal static Fixture Create(string root,string name)
        {
            var n=NativeOrbitCaptureVerifierProbe.Fixture.Create(root,name);
            n.Manifest["client"]="synthetic-client"; n.Manifest["renderer"]="synthetic-renderer";
            var phases=JsonSerializer.SerializeToNode(new[]{new{attachmentId=1,phase="surface",warmup=1,measured=1,retirement=1,firstSequence=2UL,identity=new string('D',64)}})!;
            var full=JsonSerializer.SerializeToNode(new{
                schema="wyu.native-orbit-full-frame-timing.v1",nativeManifestSha256=new string('A',64),client="synthetic-client",renderer="synthetic-renderer",
                clientSha256=new string('B',64),rendererSha256=new string('C',64),qualification="BLOCKED",runtimeImplementation226="NO-GO",
                sourceQualification="UNQUALIFIED",physicalDisplay="UNAVAILABLE",qpcFrequency=10_000_000UL,observationScope="native-orbit-bound-frames",unboundGpuRows=3,
                scheduling="asynchronous-fence-retirement",cpuScope="elapsed-host-frame",gpuScope="renderer-command-list-excludes-present-other-command-lists-and-timestamp-resolve",
                readbackMode="per-frame-recorded",capacity=32768,ownerCapacity=8,phaseCapacity=64,collectionSealed=true,hostRows=0,gpuRows=3,
                observationInventory="INCOMPLETE",complete=false,coverage="REQUIRES_OFFLINE_NATIVE_PRESENT_JOIN",hostLost=0,gpuLost=0,ownerLost=0,
                phaseLost=0,invalidHostRows=0,lateRows=0,traceDropped=0,faultedSubmissions=0,replacedSubmissions=0,rejectedSubmissions=0,
                owners=new[]{new{attachmentId=1,stopped=true}},pages=Array.Empty<object>()})!.AsObject();
            full["phaseplans"]=phases.DeepClone();
            var inventory=JsonSerializer.SerializeToNode(new{
                schema="wyu.volume-frame-hosts.v1",nativeManifestSha256=new string('A',64),fullFrameInventorySha256=new string('A',64),
                qualification="UNQUALIFIED",runtimeImplementation226="NO-GO",physicalDisplay="UNAVAILABLE",geometryAuthority="NONE",
                observationScope="volume-camera-host-gpu-present",processId=10,qpcFrequency=10_000_000UL,capacity=32768,collectionSealed=true,stopped=true,
                hostRows=3,hostLost=0UL,invalidHostRows=0UL,lateRows=0UL,replacedSubmissions=0UL,rejectedSubmissions=0UL,faultedSubmissions=0UL,
                complete=false,coverage="REQUIRES_OFFLINE_VOLUME_JOIN",pages=Array.Empty<object>()})!.AsObject();
            inventory["phaseplans"]=phases.DeepClone();
            var f=new Fixture{Native=n,Full=full,Inventory=inventory};
            for(var i=0;i<3;i++)
            {
                var sequence=(ulong)i+2; var offset=(i+1)*100L;
                f.Hosts.Add(JsonSerializer.SerializeToNode(new{schema="wyu.volume-frame-host.v1",host=new{
                    attachmentId=1,sequence,submissionKind="VolumeCamera",phase="surface",sampleKind=i==0?"warmup":i==1?"measured":"retirement",
                    sampleIndex=i,hostBeginQpc=80L+offset,submitEnterQpc=85L+offset,submitReturnQpc=100L+offset,submissionResult="Accepted"}})!.AsObject());
                f.Gpus.Add(JsonSerializer.SerializeToNode(new{schema="wyu.full-frame-gpu.v1",gpu=new{
                    attachmentId=1,ownerLifetime=77L,sequence,drawFence=sequence,swapChainLifetime=1L,frameStart=100UL,frameEnd=200UL,gpuFrequency=1_000_000UL,
                    ownerBeginQpc=70L+offset,recordBeginQpc=90L+offset,submitEndQpc=115L+offset,receiptQpc=150L+offset,qpcFrequency=10_000_000UL,
                    status="Retired",droppedSamples=0UL,readbackRecorded=false,mode="AsynchronousCommandList",orbitalCaptureBound=false}})!.AsObject());
                var present=n.Rows[1].DeepClone().AsObject(); var p=present["present"]!;
                p["RenderOwnerLifetime"]=77L; p["RenderFrameSequence"]=sequence; p["RenderQueueFence"]=sequence;
                p["CallOrdinal"]=sequence; p["QueueFence"]=100UL+sequence; p["BeforeQpc"]=120L+offset; p["AfterQpc"]=130L+offset;
                n.Rows.Add(present);
            }
            return f;
        }
        internal void Flush()
        {
            Native.Flush();
            var gpuBytes=Rows(Gpus); File.WriteAllBytes(Path.Combine(Root,"full-frame-timing-000.jsonl"),gpuBytes);
            Full["pages"]=Gpus.Count==0?new JsonArray():Pages("full-frame-timing-000.jsonl",gpuBytes,Gpus.Count);
            Full["nativeManifestSha256"]=Hash(File.ReadAllBytes(Path.Combine(Root,"manifest.json")));
            Full["gpuRows"]=Gpus.Count; Full["unboundGpuRows"]=Gpus.Count(g=>!g["gpu"]!["orbitalCaptureBound"]!.GetValue<bool>());
            File.WriteAllText(Path.Combine(Root,"full-frame-timing-inventory.json"),Full.ToJsonString());
            var hostBytes=Rows(Hosts); File.WriteAllBytes(Path.Combine(Root,"volume-frame-hosts-000.jsonl"),hostBytes);
            Inventory["pages"]=OverridePages??(Hosts.Count==0?new JsonArray():Pages(UnsafePage??"volume-frame-hosts-000.jsonl",hostBytes,Hosts.Count));
            Inventory["nativeManifestSha256"]=Hash(File.ReadAllBytes(Path.Combine(Root,"manifest.json")));
            Inventory["fullFrameInventorySha256"]=Hash(File.ReadAllBytes(Path.Combine(Root,"full-frame-timing-inventory.json")));
            Inventory["hostRows"]=Hosts.Count;
            Inventory["replacedSubmissions"]=Hosts.Count(h=>Result(h)=="Replaced");
            Inventory["faultedSubmissions"]=Hosts.Count(h=>Result(h)=="Faulted");
            Inventory["rejectedSubmissions"]=Hosts.Count(h=>Result(h) is "InvalidFrame" or "StaleSequence" or "NotRunning" or "Closed");
            WriteInventory();
        }
        internal void WriteInventory()=>File.WriteAllText(Path.Combine(Root,"volume-frame-hosts-inventory.json"),Inventory.ToJsonString());
        private static string Result(JsonObject row)=>row["host"]!["submissionResult"]!.GetValue<string>();
        private static byte[] Rows(List<JsonObject> rows)=>Encoding.UTF8.GetBytes(string.Join('\n',rows.Select(r=>r.ToJsonString()))+"\n");
        private static JsonArray Pages(string name,byte[] bytes,int rows)=>JsonSerializer.SerializeToNode(new[]{new{name,bytes=bytes.Length,rows,sha256=Hash(bytes)}})!.AsArray();
    }
    private static string Hash(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes));
}
