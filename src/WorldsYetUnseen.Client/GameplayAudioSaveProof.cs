using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

// Declared normal slab only. This is a real whole-game codec/Core recreation and
// committed-machine binding proof, not native VolumeWorldSlot/F5 or cave traversal.
internal static class GameplayAudioSaveProof
{
    internal static void Verify(string directory)
    {
        if (Directory.Exists(directory) || File.Exists(directory))
            throw new InvalidOperationException("Fresh audio save proof directory required.");
        Directory.CreateDirectory(directory);
        VerifyCombinedRoute(directory);
        var first = Replay(Path.Combine(directory,"first-checkpoint.bin"));
        var second = Replay(Path.Combine(directory,"second-checkpoint.bin"));
        Check(first.Digest == second.Digest && first.Rows.SequenceEqual(second.Rows),
            "Repeated actual save/recreate machine sequence changed event/PCM order.");
        Console.WriteLine($"PASS: declared-slab machine audio save/recreate and presentation rebase, two repetitions, trace/PCM SHA256 {first.Digest}. Checkpoints: {directory}. Full walking/cave/native save acceptance remains open.");
    }

    // Canonical offline entrance envelope, not physical cave traversal or listening.
    // The material fixture publishes real mesh materials; the machine fixture is a
    // real complete-checkpoint owner. Their independent fixture worlds are explicit.
    private static void VerifyCombinedRoute(string directory)
    {
        using var terrain = new LooseBodyProofHost();
        ModularCraftProofHost craft = new();
        try
        {
            var original = craft.State;
            var first = CombinedRoute(terrain, craft);
            Check(terrain.Terrain.View.Frame.TryRebase(new(32,0,16), out var terrainFrame), "Combined terrain rebase refused");
            Check(craft.Terrain.View.Frame.TryRebase(new(32,0,16), out var craftFrame), "Combined craft rebase refused");
            terrain.RebaseInspection(terrainFrame); craft.Rebase(craftFrame);
            Check(craft.State == original, "Combined route rebase changed canonical machine");
            var rebased = CombinedRoute(terrain, craft);
            craft = craft.SaveAndRecreate(Path.Combine(directory,"combined-route-checkpoint.bin"));
            Check(craft.State == original, "Combined route checkpoint changed canonical machine");
            var continued = CombinedRoute(terrain, craft);
            Check(first.SequenceEqual(rebased) && first.SequenceEqual(continued),
                "Combined material/machine/entrance event order or PCM changed after rebase/continue");
            File.WriteAllText(Path.Combine(directory,"combined-route.json"), JsonSerializer.Serialize(new
            {
                scope = "Offline published-material slab plus separately saved canonical machine and caller-owned cave envelope; no physical cave/walking/installed/hearing claim",
                first, rebased, continued,
            }));
            Console.WriteLine("PASS: combined offline material/machine/cave-envelope trace, exact ordered events and PCM repeated after actual rebase and complete machine Save/Continue.");
        }
        finally { craft.Dispose(); }
    }

    private static CombinedRow[] CombinedRoute(LooseBodyProofHost terrain, ModularCraftProofHost craft)
    {
        using var audio = new GameplayAudioRuntime(openDevice:false);
        var rows = new List<CombinedRow>();
        var player = new PlanetWalkState(new(0,0,16),new(1,0,0),default);
        audio.ObserveListener(player,Vector3.UnitX);
        foreach (ushort material in new ushort[] { 1, 2 })
        {
            terrain.ReplaceTerrain(16,material:material);
            var cut = terrain.World.Publication.Committed.Read();
            var info = ((VolumeWorldRoot)cut.Root).Terrain;
            long sampled = terrain.SourceSamples;
            Check(PublishedFootstepMaterial.TryRead(terrain.Terrain,terrain.World.Publication,info,
                player.Position,null,out var actual) && actual == material &&
                GameplayAudioRecipes.TryFootstep(actual,out _), "Combined route published material missing");
            Check(terrain.SourceSamples == sampled && ReferenceEquals(cut.Root,terrain.World.Publication.Committed.Read().Root),
                "Combined route audio requested terrain or changed publication");
            _ = GameplayAudioRecipes.TryFootstep(actual,out var sound);
            audio.Footstep(sound,player.Position);
            Capture(material == 1 ? "basalt-step" : "ochre-step",material,material);
        }
        audio.ObserveCommittedCraft(player,craft.State,true,Vector3.UnitX);
        Capture("machine-start",3,3);
        audio.ObserveCommittedCraft(player,craft.State,true,Vector3.UnitX);
        Capture("machine-update-no-restart",3,3);
        audio.ObserveCommittedCraft(player,craft.State,false,Vector3.UnitX);
        Capture("machine-stop",3,2);
        // A confirmed action stays silent while its frame holds the world, then sounds once.
        var actions = new[] { GameplaySound.TerrainDig, GameplaySound.TerrainFill, GameplaySound.BlockPlace, GameplaySound.BlockDismantle };
        for (int i=0;i<actions.Length;i++)
        {
            Check(audio.QueueAction(actions[i],new(3,0,16)), "Combined route action refused");
            audio.Suspend();
            var held = new float[512]; audio.RenderProof(held);
            Check(held.All(x=>x==0) && audio.PendingActions == 1 && audio.StatisticsProof().StartedVoices == 3+i, "Held action was lost or audible");
            audio.ObserveListener(player,Vector3.UnitX);
            Capture($"action-{actions[i]}",4+i,null);
            audio.ObserveListener(player,Vector3.UnitX);
            Check(audio.PendingActions == 0, "Combined route action repeated");
        }
        // Expire both one-shots before measuring the isolated transition envelope.
        var drain = new float[512];
        for (int i=0;i<60;i++) audio.RenderProof(drain);
        Check(audio.StatisticsProof().ActiveVoices == 0 && drain.All(x=>x==0), "Combined route voices did not expire");

        using var exterior = new GameplayAudioRuntime(openDevice:false);
        using var interior = new GameplayAudioRuntime(openDevice:false);
        exterior.ObserveListener(player,Vector3.UnitX); interior.ObserveListener(player,Vector3.UnitX);
        exterior.Ambience(0); interior.Ambience(1);
        var outside = new float[512]; var inside = new float[512]; var mixed = new float[512];
        foreach (float amount in new float[] { 0, .25f, .5f, .75f, 1, 1, .5f, 0 })
        {
            audio.Ambience(amount);
            audio.RenderProof(mixed); exterior.RenderProof(outside); interior.RenderProof(inside);
            Check(outside.Any(x=>x!=0) && inside.Any(x=>x!=0), "Combined route envelope reference is silent");
            for(int i=0;i<mixed.Length;i++)
                Check(Math.Abs(mixed[i]-((1-amount)*outside[i]+amount*inside[i])) < 1e-7f,
                    "Actual ambience mix differs from complementary entrance envelope");
            var stats=audio.StatisticsProof();
            Check(stats.StartedVoices == 9 && stats.ActiveVoices == 2, "Cave transition restarted or duplicated loops");
            rows.Add(new(FormattableString.Invariant($"cave-envelope-{amount}"),stats.StartedVoices,stats.ActiveVoices,
                Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(mixed.AsSpan())))));
        }
        string[] expected = ["basalt-step","ochre-step","machine-start","machine-update-no-restart","machine-stop",
            "action-TerrainDig","action-TerrainFill","action-BlockPlace","action-BlockDismantle",
            "cave-envelope-0","cave-envelope-0.25","cave-envelope-0.5","cave-envelope-0.75","cave-envelope-1","cave-envelope-1","cave-envelope-0.5","cave-envelope-0"];
        Check(rows.Select(x=>x.Boundary).SequenceEqual(expected), "Combined route event order changed");
        return rows.ToArray();

        void Capture(string name,long starts,int? active)
        {
            var samples=new float[512]; audio.RenderProof(samples);
            var stats=audio.StatisticsProof();
            Check(stats.StartedVoices==starts && (active is null || stats.ActiveVoices==active),$"Combined event count changed: {name}");
            Check(samples.Any(x=>x!=0),$"Combined event is silent: {name}");
            rows.Add(new(name,stats.StartedVoices,stats.ActiveVoices,
                Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(samples.AsSpan())))));
        }
    }

    private static Result Replay(string checkpointPath)
    {
        ModularCraftProofHost host = new();
        GameplayAudioRuntime? audioOwner = null;
        try
        {
        GameplayAudioRuntime audio = new(openDevice:false);
        audioOwner = audio;
        var rows = new List<Row>();
        // Metadata-only parked listener; this fixture has no walking avatar.
        var player = new PlanetWalkState(new(0,-3,18),new(1,0,0),default);
            audio.ObserveCommittedCraft(player,host.State,false,Vector3.UnitY);
            Observe("fresh-owner",0,0);
            Step("accepted-forward",ModularCraftCommand.Forward,true,1,1);
            Step("rejected-forward",ModularCraftCommand.Forward,false,1,0,reject:true);
            Step("accepted-restart",ModularCraftCommand.Forward,true,2,1);
            Step("paused",ModularCraftCommand.Forward,false,2,0,paused:true);
            var beforeRebase = host.State;
            if(!host.Terrain.View.Frame.TryRebase(new(32,0,16),out var frame))
                throw new InvalidOperationException("Actual presentation rebase refused.");
            host.Rebase(frame);
            Check(host.Terrain.View.Frame==frame && host.State==beforeRebase,
                "Actual rebase changed committed canonical craft.");
            Observe("actual-rebase",2,0);
            Step("accepted-after-rebase",ModularCraftCommand.Forward,true,3,1);
            audio.Suspend(); Observe("save-suspended",3,0);
            var saved = host.State;
            ulong savedClock = host.CheckpointEnvironmentTick;
            long savedDebit = host.AcceptedDebit;
            host = host.SaveAndRecreate(checkpointPath);
            // Existing helper also validates the real complete inventory/construction/
            // landing/craft envelope and persisted clock, body and energy byte parity.
            Check(host.State==saved && host.CheckpointEnvironmentTick==savedClock && host.AcceptedDebit==savedDebit,
                "Real checkpoint continuation changed committed machine state.");
            audio.Dispose(); audio = new GameplayAudioRuntime(openDevice:false); audioOwner = audio;
            audio.ObserveCommittedCraft(player,host.State,false,Vector3.UnitY);
            Observe("restored-no-actuation",0,0);
            Step("accepted-after-continue",ModularCraftCommand.Forward,true,1,1);
            Step("released-command",ModularCraftCommand.None,true,1,0);
            Step("rejected-after-continue",ModularCraftCommand.Forward,false,1,0,reject:true);
            return new(Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(rows))),rows.ToArray());

        void Step(string name,ModularCraftCommand command,bool expectedAccepted,long starts,int active,
            bool paused=false,bool reject=false)
        {
            long beforeDebit = host.AcceptedDebit;
            bool accepted = host.Advance(command,new(0,0,-1),paused,reject);
            Check(accepted==expectedAccepted,$"Unexpected Core adoption in {name}: {host.LastReason}");
            if(accepted)
                audio.ObserveCommittedCraft(player,host.State,
                    command!=ModularCraftCommand.None && host.AcceptedDebit>beforeDebit,Vector3.UnitY);
            else audio.Suspend();
            Observe(name,starts,active);
        }
        void Observe(string name,long started,int active)
        {
            // A sole quiescent consumer boundary, never concurrent with an endpoint.
            var samples = new float[512];
            audio.RenderProof(samples);
            var stats = audio.StatisticsProof();
            Check(stats.StartedVoices==started && stats.ActiveVoices==active,$"Machine ordering changed at {name}");
            if(active==0) Check(samples.All(value=>value==0),$"Silent lifecycle boundary emitted stale PCM at {name}");
            else Check(samples.Any(value=>value!=0),$"Active machine was silent at {name}");
            Check(host.State.EnergyMilliJoules==ModularCraftFixture.MaximumEnergyMilliJoules-host.AcceptedDebit,
                "Committed energy/debit ledger diverged.");
            rows.Add(new(name,stats.StartedVoices,stats.ActiveVoices,host.State.Body.Tick,
                host.State.EnergyMilliJoules,host.CheckpointEnvironmentTick,
                Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(samples.AsSpan())))));
        }
        }
        finally
        {
            try { audioOwner?.Dispose(); }
            finally { host.Dispose(); }
        }
    }
    private sealed record CombinedRow(string Boundary,long Starts,int Active,string PcmSha256);
    private sealed record Result(string Digest,Row[] Rows);
    private sealed record Row(string Boundary,long Starts,int Active,ulong BodyTick,long Energy,
        ulong EnvironmentTick,string PcmSha256);
    private static void Check(bool success,string message) { if(!success) throw new InvalidOperationException(message); }
}
