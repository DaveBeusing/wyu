using System.Numerics;
using Groundwork.Audio;
using Groundwork.Core;
using Groundwork.Platform.Windows;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;
namespace WorldsYetUnseen.Client;
internal sealed partial class VolumeExploration : IDisposable
{
    internal static bool SpatialAudioPreviewRequested { get; set; }
    private GameplayAudioRuntime? _audio;
    internal AlphaSettings AudioSettings { get; private set; } = AlphaSettings.Defaults;
    internal AlphaSettingsStore? AudioSettingsStore { get; set; }
    internal string AudioStatus => _audio?.Status ?? "Audio preview disabled";
    internal void ApplyAudioSettings(AlphaSettings value)
    {
        if (!value.IsValid) throw new ArgumentOutOfRangeException(nameof(value));
        AudioSettings = value;
        _audio?.SetLevels(value.MasterVolume, value.EffectsVolume, value.EnvironmentVolume, value.Muted);
    }
    internal void StartAudioPreview(AlphaSettings value)
    {
        ApplyAudioSettings(value);
        if (!SpatialAudioPreviewRequested) return;
        _audio = new GameplayAudioRuntime(); ApplyAudioSettings(value);
    }
    // A timed-out output stop retains its owner so Dispose can be retried safely.
    internal void StopAudioPreview() { _audio?.Dispose(); _audio = null; }
    public void Dispose() => DisposeWithWalkingBudgetSummary(StopAudioPreview);
    private void SuspendAudio() => _audio?.Suspend();
    private void ObserveWalkingAudio(VolumeStreamingCoordinator terrain, PlanetWalkState before, PlanetWalkResult result)
    {
        if (_audio is not { } audio) return;
        var after = result.State;
        var (direction, cameraUp) = WalkingView(after.Position, after.Heading);
        audio.ObserveListener(after, Vector3.Cross(direction, cameraUp));
        // Connected relief cannot infer underground enclosure from radius.
        audio.Ambience(cave is not null && !Connected ? (float)Math.Clamp((CavePlanet.Radius-Length(after.Position)-.5)/2,0,1) : 0);
        if (!audio.AdvanceStride(before.Position,after.Position,result.Grounded && result.Status==PlanetWalkStatus.Moved)) return;
        if (ReadInventory()?.Construction is { Blocks.IsEmpty: false } buildings)
        {
            var up = Unit(after.Position);
            var below = after with { Position = Subtract(after.Position, Scale(up,.04)) };
            // Any static contact or uncertainty owns support conservatively; do not
            // label a construction contact with the terrain below it.
            if (Collision(buildings).Sweep(ConstructionCollision.Body(after),ConstructionCollision.Body(below)).Status != VolumeQueryStatus.Clear) return;
        }
        if (PublishedFootstepMaterial.TryRead(terrain, _ports, _published, after.Position, after, out var material) &&
            GameplayAudioRecipes.TryFootstep(material, out var sound)) audio.Footstep(sound, after.Position);
    }
    private void ObserveCraftAudio(PlanetWalkState player,ModularCraftState craft,bool active)
    {
        var (direction, up) = WalkingView(player.Position, player.Heading);
        _audio?.ObserveCommittedCraft(player, craft, active, Vector3.Cross(direction, up));
    }
}
internal sealed class GameplayAudioRuntime : IDisposable
{
    private readonly SpatialAudioMixer mixer;
    private readonly WindowsAudioOutput? output;
    private AudioVoiceId machine, exterior, cave;
    private bool suspended=true, muted, settingsDirty, silencePending;
    private float master=1,effects=1,environment=1;
    private float stride;
    private bool observed;
    private PlanetVector lastFoot;
    private Vector3 listener;
    internal GameplayAudioRuntime(bool openDevice = true)
    {
        var clips=Enum.GetValues<GameplaySound>().Select(s=>new PcmClip(GameplayAudioRecipes.CreatePcm(s,48_000),48_000)).ToArray();
        mixer=new SpatialAudioMixer(new(32,48_000,256,256,4),clips);
        mixer.SetOutputSilenced(true);
        mixer.TrySetMasterGain(0); if (openDevice) output=new WindowsAudioOutput(mixer);
    }
    internal string Status => output is null ? "Audio offline fixture" : $"Audio preview: {output.State}; error 0x{output.LastError:X8}; queue refusals {mixer.QueueRefusals}";
    internal void SetLevels(float masterVolume,float effectsVolume,float environmentVolume,bool mute)
    {
        master=masterVolume; effects=effectsVolume; environment=environmentVolume; muted=mute; settingsDirty=true;
        mixer.SetOutputSilenced(suspended || muted);
        RetrySettings();
    }
    private void RetrySettings()
    {
        if (!settingsDirty) return;
        bool admitted=mixer.TrySetMasterGain(suspended?0:master);
        admitted=mixer.TrySetMuted(muted) && admitted;
        admitted=mixer.TrySetBusGain(0,effects) && admitted;
        admitted=mixer.TrySetBusGain(1,effects) && admitted;
        settingsDirty=!admitted;
    }
    internal void ObserveListener(PlanetWalkState player, Vector3? listenerRight = null)
    {
        RetrySuspension();
        if (silencePending || suspended && machine.Value!=0) return;
        listener=ToVector(player.Position);
        var right=listenerRight ?? Vector3.Cross(ToVector(player.Heading),Vector3.Normalize(listener));
        if(right.LengthSquared()<.000001f) right=Vector3.UnitX;
        mixer.TrySetListener(listener,right);
        if(suspended) { suspended=false; settingsDirty=true; }
        RetrySettings();
        // The retained Stop and settings precede release. Render acquires this gate
        // before its FIFO prefix, so an older prefix cannot resume the old machine.
        mixer.SetOutputSilenced(muted);
    }
    internal bool AdvanceStride(PlanetVector before,PlanetVector after,bool moved)
    {
        double dx=after.X-before.X,dy=after.Y-before.Y,dz=after.Z-before.Z;
        double distance=Math.Sqrt(dx*dx+dy*dy+dz*dz);
        bool gap=!observed || before!=lastFoot;
        observed=true; lastFoot=after;
        if(!moved || gap || distance>.2) { stride=0; return false; }
        stride+=(float)distance;
        if(stride<.65f) return false;
        stride=0; return true;
    }
    internal void Footstep(GameplaySound sound,PlanetVector p)
    {
        if (!suspended) mixer.TryPlay((int)sound,ToVector(p),12,1,0,128,false,out _);
    }
    internal void Ambience(float amount)
    {
        if (suspended) return;
        if(exterior.Value==0) mixer.TryPlay((int)GameplaySound.ExteriorAir,listener,100,1,2,32,true,out exterior);
        if(cave.Value==0) mixer.TryPlay((int)GameplaySound.CaveAir,listener,100,1,3,32,true,out cave);
        mixer.TrySetPosition(exterior,listener); mixer.TrySetPosition(cave,listener);
        var gains=GameplayAudioRecipes.CaveGains(amount);
        mixer.TrySetBusGain(2,gains.Exterior*environment); mixer.TrySetBusGain(3,gains.Cave*environment);
    }
    internal void Machine(PlanetVector p,bool active)
    {
        if(!active) { if(machine.Value!=0 && mixer.TryStop(machine)) machine=default; return; }
        if (suspended) return;
        if(machine.Value==0) mixer.TryPlay((int)GameplaySound.CraftThruster,ToVector(p),30,1,1,192,true,out machine);
        else mixer.TrySetPosition(machine,ToVector(p));
    }
    internal void Suspend()
    {
        mixer.SetOutputSilenced(true);
        suspended=true; silencePending=true;
        RetrySuspension(); stride=0; observed=false;
    }
    // Shared queue control: admission is retried once per host call, never waited on.
    // The persistent gate silences the next render without a producer retry.
    // FIFO master/Stop refusals remain pending for cleanup before safe resume.
    private void RetrySuspension()
    {
        if (silencePending && mixer.TrySetMasterGain(0)) silencePending=false;
        if (suspended) Machine(default,false);
    }
    internal bool SuspensionPending => silencePending || machine.Value!=0;
    internal void SaturateQueueProof()
    {
        if (output is not null) throw new InvalidOperationException("Offline proof only.");
        while(mixer.TrySetMuted(false)) { }
    }
    internal void ObserveCommittedCraft(PlanetWalkState player, ModularCraftState craft, bool active,
        Vector3? listenerRight = null)
    {
        ObserveListener(player, listenerRight);
        Machine(craft.Body.Anchor, active);
    }
    internal Groundwork.Audio.AudioMixerStatistics StatisticsProof()
    {
        if (output is not null) throw new InvalidOperationException("Live audio has its own render consumer.");
        return mixer.GetStatistics();
    }
    internal void RenderProof(Span<float> samples)
    {
        if (output is not null) throw new InvalidOperationException("Live audio has its own render consumer.");
        mixer.Render(samples);
    }
    public void Dispose()=>output?.Dispose();
    private static Vector3 ToVector(PlanetVector p)=>new((float)p.X,(float)p.Y,(float)p.Z);
}

internal static class PublishedFootstepMaterial
{
    // The nullable player supports fixture worlds without a player; the live caller
    // always supplies its exact committed walking result. No terrain work is admitted.
    internal static bool TryRead(VolumeStreamingCoordinator terrain, WorldPublicationPorts ports,
        VolumePublicationInfo expected, PlanetVector foot, PlanetWalkState? player, out ushort material,
        VolumeQueryLimits? limits = null)
    {
        material = 0;
        var cut = ports.Committed.Read();
        if (cut.Root is not VolumeWorldRoot root || root.Terrain != expected || root.Player != player ||
            player is { } pose && pose.Position != foot) return false;
        double radius = Math.Sqrt(foot.X*foot.X + foot.Y*foot.Y + foot.Z*foot.Z);
        if (!double.IsFinite(radius) || radius < 1) return false;
        using var lease = terrain.TryRead();
        if (lease is null || lease.Info != expected || terrain.Statistics.MovementHeld ||
            terrain.Statistics.Stopped || terrain.View != expected.View) return false;
        var up = new PlanetVector(foot.X/radius, foot.Y/radius, foot.Z/radius);
        Span<VolumeRayHit> hits = stackalloc VolumeRayHit[8];
        var queryLimits = limits ?? new VolumeQueryLimits(65_536,64);
        var probe = lease.Raycast(new(foot.X+up.X*.04,foot.Y+up.Y*.04,foot.Z+up.Z*.04),
            new(foot.X-up.X*.04,foot.Y-up.Y*.04,foot.Z-up.Z*.04),hits,queryLimits);
        var current = ports.Committed.Read();
        if(probe.Status != VolumeQueryStatus.Contact || probe.Count == 0 || probe.Terrain != expected ||
            !ReferenceEquals(cut.Root,current.Root) || cut.Stamp != current.Stamp) return false;
        var hit = hits[0];
        double dx=hit.Position.X-foot.X, dy=hit.Position.Y-foot.Y, dz=hit.Position.Z-foot.Z;
        if(hit.Normal.X*up.X+hit.Normal.Y*up.Y+hit.Normal.Z*up.Z < .7071067811865476 ||
            dx*dx+dy*dy+dz*dz > .041*.041) return false;
        material = hit.Material;
        return true;
    }
}