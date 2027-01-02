using System.Numerics;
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
            VerifyAmbienceQueueAdmission();
            GameplayAudioSaveProof.Verify(Path.Combine(Path.GetTempPath(), "wyu-audio-save-proof-" + Guid.NewGuid().ToString("N")));
            VerifyPublishedMaterial();
            VerifyListenerStereo();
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
            Check(!Nonzero(samples),"Full-queue suspension needed a host retry before silence");
            // Simulate a long host await: consumer-only callbacks must remain silent.
            for(int i=0;i<8;i++)
            {
                audio.RenderProof(samples);
                Check(!Nonzero(samples),"Paused callback replayed a still-pending machine");
            }
            Check(audio.SuspensionPending && audio.StatisticsProof().ActiveVoices==1,
                "Fixture did not retain the full-queue machine cleanup intent");
            audio.Suspend(); audio.RenderProof(samples);
            Check(!audio.SuspensionPending && !Nonzero(samples),"Retained suspension did not retry after bounded queue drain");
            audio.ObserveListener(player); audio.Machine(new(3,4096,0),true); audio.RenderProof(samples);
            Check(Nonzero(samples),"Safe resume did not restore committed machine playback");
            audio.SetLevels(1,1,1,true); audio.Suspend(); audio.RenderProof(samples);
            audio.ObserveListener(player); audio.Machine(new(3,4096,0),true); audio.RenderProof(samples);
            Check(!Nonzero(samples),"Resume bypassed retained user mute");
            audio.SetLevels(1,1,1,false); audio.RenderProof(samples);
            Check(Nonzero(samples),"Explicit user unmute did not restore resumed playback");
            VerifyStrideGaps();
            VerifyActions(player);
            GameHost.VerifyGameplayActionAudio();
            VerifyRain(player);
            VerifyThunder(player);
            VerifyWind(player);
            VerifyEngine();
            GameHost.VerifyRainAudio();
            GameHost.VerifySnowfall();
            Console.WriteLine("PASS: CPU-only game audio mixer command fixture: original PCM, mute, suspension, machinery, canonical stride and discontinuity guards. Native/publication/save acceptance remains open.");
            return 0;
        }
        catch(Exception error) { Console.Error.WriteLine(error); return 1; }
    }
    private static void VerifyAmbienceQueueAdmission()
    {
        var player = new PlanetWalkState(new(0,4096,0),new(1,0,0),default);
        var samples = new float[512];
        // Leave each short queue suffix available, including admission of only
        // one loop. Environment volume zero must apply before either loop sounds.
        for (int available = 0; available <= 6; available++)
        {
            using var audio = new GameplayAudioRuntime(openDevice:false);
            audio.SetLevels(1,1,0,false);
            audio.ObserveListener(player,Vector3.UnitX);
            audio.RenderProof(samples);
            for (int i=available;i<256;i++) audio.ObserveListener(player,Vector3.UnitX);
            audio.Ambience(0);
            audio.RenderProof(samples);
            Check(!Nonzero(samples),$"Queue suffix {available} started ambience before its environment level");
            audio.ObserveListener(player,Vector3.UnitX);
            audio.Ambience(0);
            audio.RenderProof(samples);
            Check(!Nonzero(samples) && audio.StatisticsProof() is { StartedVoices: 2, ActiveVoices: 2 },
                $"Queue suffix {available} failed to recover exactly two silent ambience loops");
            audio.SetLevels(1,1,1,false);
            audio.Ambience(1);
            audio.RenderProof(samples);
            Check(Nonzero(samples) && audio.StatisticsProof() is { StartedVoices: 2, ActiveVoices: 2 },
                "Restored cave ambience was silent or restarted its loops");
        }
    }
    private static void VerifyStrideGaps()
    {
        Check(StepAfterGap(6),"A short loss of contact swallowed the step");
        Check(!StepAfterGap(7),"A fall counted towards the next step");
        // Nine grounded moves of 7 cm, a gap in the air, then one more: 0.70 m in all.
        static bool StepAfterGap(int gap)
        {
            using var audio=new GameplayAudioRuntime(openDevice:false);
            bool stepped=false;
            for(int i=0;i<11+gap;i++)
                stepped=audio.AdvanceStride(new(i*.07,4096,0),new((i+1)*.07,4096,0),true,i<10 || i>=10+gap);
            return stepped;
        }
    }
    private static void VerifyActions(PlanetWalkState player)
    {
        using var audio=new GameplayAudioRuntime(openDevice:false);
        var samples=new float[512];
        audio.SetLevels(1,1,1,false); audio.ObserveListener(player); audio.RenderProof(samples);
        for(int i=0;i<8;i++) Check(audio.QueueAction(GameplaySound.TerrainDig,player.Position),"Action refused below its bound");
        Check(!audio.QueueAction(GameplaySound.TerrainDig,player.Position) && audio.PendingActions==8,"Action bound changed");
        audio.DiscardActions(); audio.ObserveListener(player); audio.RenderProof(samples);
        Check(!Nonzero(samples) && audio.StatisticsProof().StartedVoices==0,"Discarded action was played");
        Check(audio.QueueAction(GameplaySound.TerrainDig,player.Position) && audio.QueueAction(GameplaySound.BlockPlace,player.Position),"Action refused");
        audio.SaturateQueueProof(); audio.ObserveListener(player);
        Check(audio.PendingActions==2,"Full command queue lost an action");
        audio.RenderProof(samples); audio.ObserveListener(player); audio.RenderProof(samples);
        Check(audio.PendingActions==0 && audio.StatisticsProof().StartedVoices==2 && Nonzero(samples),"Kept actions were not played exactly once");
        for(int i=0;i<60;i++) { audio.ObserveListener(player); audio.RenderProof(samples); }
        Check(audio.StatisticsProof() is { StartedVoices: 2, ActiveVoices: 0 },"Action repeated or never ended");
        try { audio.QueueAction(GameplaySound.CaveAir,player.Position); }
        catch(ArgumentOutOfRangeException) { return; }
        throw new InvalidOperationException("A loop was accepted as an action");
    }
    private static void VerifyRain(PlanetWalkState player)
    {
        using var audio=new GameplayAudioRuntime(openDevice:false);
        var samples=new float[512];
        audio.SetLevels(1,1,1,false); audio.ObserveListener(player); audio.Rain(0); audio.RenderProof(samples);
        Check(!Nonzero(samples) && audio.StatisticsProof().StartedVoices==0,"Dry weather started a rain voice");
        for(int i=0;i<4;i++) { audio.Rain(.5f); audio.RenderProof(samples); }
        Check(Nonzero(samples) && audio.StatisticsProof().StartedVoices==2,"Rain did not start its two loops once");
        audio.SetLevels(1,1,0,false); audio.Rain(.5f); audio.RenderProof(samples); audio.RenderProof(samples);
        Check(!Nonzero(samples),"Rain ignored the environment level");
        audio.SetLevels(1,1,1,false); audio.Rain(.5f); audio.RenderProof(samples); audio.RenderProof(samples);
        Check(Nonzero(samples),"Rain did not return with the environment level");
        // A refused silence must be sent again instead of leaving the rain on.
        audio.SaturateQueueProof(); audio.Rain(0);
        for(int i=0;i<2;i++) { audio.RenderProof(samples); audio.Rain(0); }
        audio.RenderProof(samples); audio.RenderProof(samples);
        Check(!Nonzero(samples),"Rain kept sounding after a full queue");
    }
    private static void VerifyThunder(PlanetWalkState player)
    {
        var samples=new float[512];
        var source=new PlanetVector(300,4096,0);
        var clap=new ThunderClap(new(0,1,source,source),source,300);
        using(var audio=new GameplayAudioRuntime(openDevice:false))
        {
            audio.SetLevels(1,1,1,false); audio.Thunder(clap,Thunder.Mix(300,0)); audio.RenderProof(samples);
            Check(audio.StatisticsProof().StartedVoices==0,"Thunder sounds during a pause");
            audio.ObserveListener(player,Vector3.UnitX); audio.Thunder(clap,Thunder.Mix(300,0));
            // The roll swells within a tenth of a second.
            for(int i=0;i<30;i++) audio.RenderProof(samples);
            Check(audio.StatisticsProof().StartedVoices==3 && Energy(samples,1)>Energy(samples,0)*4,"Thunder does not come from its bolt");
            audio.SetLevels(1,1,0,false); audio.RenderProof(samples);
            Check(!Nonzero(samples),"Thunder ignored the environment level");
        }
        using(var audio=new GameplayAudioRuntime(openDevice:false))
        {
            audio.SetLevels(1,1,1,false); audio.ObserveListener(player); audio.Thunder(clap,Thunder.Mix(300,1)); audio.RenderProof(samples);
            Check(audio.StatisticsProof().StartedVoices==1,"Thunder is sharp in a cave");
        }
    }
    private static void VerifyWind(PlanetWalkState player)
    {
        using var audio=new GameplayAudioRuntime(openDevice:false);
        var samples=new float[512];
        audio.SetLevels(1,1,1,false); audio.Wind(.5f); audio.ObserveListener(player); audio.Wind(0); audio.RenderProof(samples);
        Check(!Nonzero(samples) && audio.StatisticsProof().StartedVoices==0,"Calm air or a pause started a wind voice");
        double weak=Level(.2f), strong=Level(1);
        Check(audio.StatisticsProof().StartedVoices==2 && strong>10*weak && weak>0,"The wind does not follow its strength");
        audio.SaturateQueueProof(); audio.Wind(0);
        for(int i=0;i<2;i++) { audio.RenderProof(samples); audio.Wind(0); }
        audio.RenderProof(samples); audio.RenderProof(samples);
        Check(!Nonzero(samples),"Wind kept sounding after a full queue");

        double Level(float level)
        {
            double sum=0;
            for(int i=0;i<40;i++) { audio.Wind(level); audio.RenderProof(samples); sum+=Energy(samples,0); }
            return sum;
        }
    }
    // The whole planned flight without terrain, heard from the cabin.
    private static void VerifyEngine()
    {
        var radius=(double)ReferencePlanet.RadiusMeters;
        var pad=new PlanetVector(0,radius+20,0);
        var flight=new ProceduralFlight(radius,pad,new(1,0,0),160);
        using var audio=new GameplayAudioRuntime(openDevice:false);
        var samples=new float[512];
        audio.SetLevels(1,1,1,false); audio.ObserveListener(new(pad,new(1,0,0),default));
        audio.Rain(1); audio.Wind(1); audio.RenderProof(samples);
        audio.Cabin(); audio.RenderProof(samples); audio.RenderProof(samples);
        Check(!Nonzero(samples),"Rain and wind reach into the cabin");
        float hover=0, highest=0, thin=1;
        while(flight.Phase!=ProceduralFlightPhase.Landed)
        {
            var next=flight.Propose();
            if(flight.Phase==ProceduralFlightPhase.FinalApproach && FlightVector.Length(next.Position)<=FlightVector.Length(pad))
                next=next with { Position=pad, Grounded=true };
            var orbiting=flight.Phase==ProceduralFlightPhase.Orbit;
            flight.Accept(next);
            Check(!orbiting || flight.Throttle==0,"The engine burns while the craft coasts");
            highest=Math.Max(highest,flight.Throttle);
            if(flight.Phase==ProceduralFlightPhase.FinalApproach) hover=flight.Throttle;
            var pressure=CraftExhaust.AirPressure(FlightVector.Length(flight.State.Position)-radius,radius);
            thin=Math.Min(thin,pressure);
            if(flight.Tick%12!=0) continue;
            audio.Engine(CraftExhaust.Sound(flight.Throttle,pressure)); audio.RenderProof(samples); audio.RenderProof(samples);
            Check(Nonzero(samples)==flight.Throttle>0,$"The engine does not sound like its thrust in {flight.Phase} at tick {flight.Tick}");
        }
        Check(flight.Throttle==0 && hover is >.2f and <.5f && highest<=1 && thin<.01f,$"Thrust {hover} above the pad, {highest} at most, air {thin} in orbit");
        audio.Engine(default); audio.RenderProof(samples); audio.RenderProof(samples);
        Check(!Nonzero(samples) && audio.StatisticsProof().StartedVoices==6,"The engine keeps running after the touchdown");
        Console.WriteLine(FormattableString.Invariant($"PASS: engine of a flight of {flight.Tick/60} s: {hover:F2} of the thrust above the pad, {highest:F2} at most, silent in orbit and on the ground."));
    }
    private static void VerifyListenerStereo()
    {
        var player=new PlanetWalkState(new(0,4096,0),new(1,0,0),default);
        var emitter=new PlanetVector(3,4096,0);
        Span<float> facingRight=stackalloc float[512];
        Span<float> facingLeft=stackalloc float[512];
        // Independent, fresh owners prevent earlier ambience or one-shots from
        // masking the channel swap. Only one positioned source plays in each.
        using(var audio=new GameplayAudioRuntime(openDevice:false))
        {
            audio.ObserveListener(player,Vector3.UnitX);
            audio.Footstep(GameplaySound.BasaltFootstep,emitter);
            audio.RenderProof(facingRight);
        }
        using(var audio=new GameplayAudioRuntime(openDevice:false))
        {
            audio.ObserveListener(player,-Vector3.UnitX);
            audio.Footstep(GameplaySound.BasaltFootstep,emitter);
            audio.RenderProof(facingLeft);
        }
        double rightRight=Energy(facingRight,1),rightLeft=Energy(facingRight,0);
        double leftRight=Energy(facingLeft,1),leftLeft=Energy(facingLeft,0);
        Check(rightRight>0 && leftLeft>0 && rightRight>rightLeft*4 && leftLeft>leftRight*4,
            "Opposite view-right vectors did not reverse positioned stereo dominance");
        Check(Math.Abs(rightRight-leftLeft)<1e-12 && Math.Abs(rightLeft-leftRight)<1e-12,
            "Opposite view-right vectors did not swap L/R energy");
    }
    private static double Energy(ReadOnlySpan<float> samples,int channel)
    {
        double result=0;
        for(int i=channel;i<samples.Length;i+=2) result+=(double)samples[i]*samples[i];
        return result;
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
