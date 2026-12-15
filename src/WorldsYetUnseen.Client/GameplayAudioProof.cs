using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
namespace WorldsYetUnseen.Client;

// CPU fixture only: exercises the game command owner against the real mixer,
// never opens an endpoint or substitutes for published terrain/native acceptance.
internal static class GameplayAudioProof
{
    internal static int Run()
    {
        try
        {
            VerifyPublishedMaterial();
            using var audio = new GameplayAudioRuntime(openDevice: false);
            audio.SetLevels(1,1,1,false);
            var player=new PlanetWalkState(new(0,4096,0),new(1,0,0),default);
            audio.ObserveListener(player);
            Span<float> samples=stackalloc float[512];
            audio.Footstep(GameplaySound.BasaltFootstep,player.Position);
            audio.RenderProof(samples);
            Check(Nonzero(samples),"Resident published-material recipe did not reach mixer");
            audio.SetLevels(1,1,1,true); audio.RenderProof(samples);
            Check(!Nonzero(samples),"Mute did not silence active game sound");
            audio.SetLevels(1,1,1,false);
            audio.Suspend(); audio.RenderProof(samples);
            Check(!Nonzero(samples),"Suspended game audio remained audible");
            for(int i=0;i<32;i++) audio.RenderProof(samples); // Expire the original one-shot while suspended.
            audio.ObserveListener(player);
            audio.Machine(new(3,4096,0),true); audio.RenderProof(samples);
            Check(Nonzero(samples),"Committed machinery fixture did not mix");
            audio.Machine(default,false); audio.RenderProof(samples);
            Check(!Nonzero(samples),"Stopped machinery continued playing");
            audio.Suspend(); audio.RenderProof(samples);
            Check(!Nonzero(samples),"Stop/pause did not remain silent");
            Check(!audio.AdvanceStride(player.Position,new(.07,4096,0),true),"Resume replayed a footstep");
            int steps=0;
            for(int i=1;i<=20;i++) if(audio.AdvanceStride(new(i*.07,4096,0),new((i+1)*.07,4096,0),true)) steps++;
            Check(steps==2,"Canonical distance cadence changed");
            Check(!audio.AdvanceStride(player.Position,new(100,4096,0),true),"Teleport accumulated footsteps");
            Check(!audio.AdvanceStride(player.Position,new(.07,4096,0),false),"Held movement emitted footsteps");
            audio.ObserveListener(player); audio.Machine(new(3,4096,0),true); audio.RenderProof(samples);
            audio.SaturateQueueProof(); audio.Suspend();
            Check(audio.SuspensionPending,"Full queue silently discarded suspension");
            audio.ObserveListener(player); audio.Ambience(0); audio.Machine(new(3,4096,0),true);
            Check(audio.SuspensionPending,"Resume bypassed retained silence on a full queue");
            audio.RenderProof(samples); // Sole consumer makes room; no producer wait/spin.
            audio.Suspend(); audio.RenderProof(samples);
            Check(!audio.SuspensionPending && !Nonzero(samples),"Retained suspension did not retry after bounded queue drain");
            Console.WriteLine("PASS: CPU-only game audio mixer command fixture: original PCM, mute, suspension, machinery, canonical stride and discontinuity guards. Native/publication/save acceptance remains open.");
            return 0;
        }
        catch(Exception error) { Console.Error.WriteLine(error); return 1; }
    }
    private static void VerifyPublishedMaterial()
    {
        using var host = new LooseBodyProofHost();
        var terrain = host.Terrain;
        var ports = host.World.Publication;
        var before = ports.Committed.Read();
        var info = ((VolumeWorldRoot)before.Root).Terrain;
        long samples = host.SourceSamples;
        var foot = new PlanetVector(0,0,16);
        Check(PublishedFootstepMaterial.TryRead(terrain,ports,info,foot,null,out var basalt) && basalt == 1,"Published basalt not observed");
        Check(!PublishedFootstepMaterial.TryRead(terrain,ports,info,new(0,0,17),null,out _),"Raised static support borrowed terrain material");
        Check(!PublishedFootstepMaterial.TryRead(terrain,ports,info,foot,new PlanetWalkState(foot,new(1,0,0),default),out _),"Uncommitted player pose authorized audio");
        Check(!PublishedFootstepMaterial.TryRead(terrain,ports,info with { TerrainRevision=info.TerrainRevision+1 },foot,null,out _),"Stale revision authorized audio");
        Check(!PublishedFootstepMaterial.TryRead(terrain,ports,info,foot,null,out _,new VolumeQueryLimits(1,64)),"Exhausted audio query authorized material");
        Check(host.SourceSamples==samples && ReferenceEquals(before.Root,ports.Committed.Read().Root),"Audio probe requested terrain or changed root");
        if(!terrain.View.Frame.TryRebase(new(32,0,16),out var frame)) throw new InvalidOperationException("Audio rebase fixture refused");
        host.RebaseInspection(frame);
        info=((VolumeWorldRoot)ports.Committed.Read().Root).Terrain;
        Check(PublishedFootstepMaterial.TryRead(terrain,ports,info,foot,null,out var rebased) && rebased==basalt,"Canonical material changed after rebase");
        host.ReplaceTerrain(16,material:2);
        info=((VolumeWorldRoot)ports.Committed.Read().Root).Terrain;
        Check(PublishedFootstepMaterial.TryRead(terrain,ports,info,foot,null,out var ochre) && ochre==2,"Published material replacement not observed");
        terrain.Stop();
        Check(!PublishedFootstepMaterial.TryRead(terrain,ports,info,foot,null,out _),"Stopped terrain authorized material");
    }
    private static bool Nonzero(ReadOnlySpan<float> samples) { foreach(float value in samples) if(value!=0) return true; return false; }
    private static void Check(bool success,string message) { if(!success) throw new InvalidOperationException(message); }
}
