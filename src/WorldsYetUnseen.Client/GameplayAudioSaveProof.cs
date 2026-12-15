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
        var first = Replay(Path.Combine(directory,"first-checkpoint.bin"));
        var second = Replay(Path.Combine(directory,"second-checkpoint.bin"));
        Check(first.Digest == second.Digest && first.Rows.SequenceEqual(second.Rows),
            "Repeated actual save/recreate machine sequence changed event/PCM order.");
        Console.WriteLine($"PASS: declared-slab machine audio save/recreate and presentation rebase, two repetitions, trace/PCM SHA256 {first.Digest}. Checkpoints: {directory}. Full walking/cave/native save acceptance remains open.");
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
    private sealed record Result(string Digest,Row[] Rows);
    private sealed record Row(string Boundary,long Starts,int Active,ulong BodyTick,long Energy,
        ulong EnvironmentTick,string PcmSha256);
    private static void Check(bool success,string message) { if(!success) throw new InvalidOperationException(message); }
}
