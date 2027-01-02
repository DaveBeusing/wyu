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
    private GameplayAudioEvidence? _audioEvidence;
    internal AlphaSettings AudioSettings { get; private set; } = AlphaSettings.Defaults;
    private KeyBindings Keys => AudioSettings.KeyMap;
    internal AlphaSettingsStore? AudioSettingsStore { get; set; }
    internal string AudioStatus => _audio?.Status ?? "Audio preview disabled";
    internal void ApplyAudioSettings(AlphaSettings value)
    {
        if (!value.IsValid) throw new ArgumentOutOfRangeException(nameof(value));
        AudioSettings = value;
        if (overlay is not null)
            overlay.Look = value.Look;
        _audio?.SetLevels(value.MasterVolume, value.EffectsVolume, value.EnvironmentVolume, value.Muted);
    }
    internal void StartAudioPreview(AlphaSettings value)
    {
        ApplyAudioSettings(value);
        if (!SpatialAudioPreviewRequested) return;
        string? evidenceRoot = Environment.GetEnvironmentVariable(GameplayAudioEvidence.OutputVariable);
        _audioEvidence = string.IsNullOrEmpty(evidenceRoot) ? null : GameplayAudioEvidence.CreateIfRequested(evidenceRoot, () => _tick);
        _audio = new GameplayAudioRuntime(evidence: _audioEvidence); ApplyAudioSettings(value);
    }
    // A timed-out output stop retains its owner so Dispose can be retried safely.
    internal void StopAudioPreview() { _audio?.Dispose(); _audio = null; _audioEvidence = null; }
    public void Dispose() => DisposeWithWalkingBudgetSummary(StopAudioPreview);
    private void SuspendAudio() => _audio?.Suspend();
    // The player left the running world. An action confirmed before that must not sound on return.
    private void PauseAudio()
    {
        _audio?.DiscardActions();
        SuspendAudio();
    }
    private void ObserveTerrainEditAudio(TerrainPublicationOutcome outcome, VolumeBrushOperation operation, LatticeCoordinate center)
    {
        if (outcome != TerrainPublicationOutcome.Presented) return;
        var cell = Descriptor.CellSizeMeters;
        _audio?.QueueAction(operation == VolumeBrushOperation.Add ? GameplaySound.TerrainFill : GameplaySound.TerrainDig,
            new(center.X * cell, center.Y * cell, center.Z * cell));
    }
    private void ObserveConstructionAudio(in BuildCommand committed)
    {
        if (committed.Target is { } placed)
            _audio?.QueueAction(GameplaySound.BlockPlace, placed.Box.Center);
        else if (committed.Base.Construction.TryGetBlock(committed.RemoveId, out var block) &&
            committed.Base.Construction.TryGetAnchor(block.AnchorId, out var anchor))
            _audio?.QueueAction(GameplaySound.BlockDismantle, block.Box(anchor).Center);
        else if (_outposts?.Find(committed.RemoveId) is { } old)
            _audio?.QueueAction(GameplaySound.BlockDismantle, old.Site.Plan.Parts[old.Part].Box(old.Site.Frame).Center);
    }
    private void ObserveWalkingAudio(VolumeStreamingCoordinator terrain, PlanetWalkState before, PlanetWalkResult result)
    {
        if (_audio is not { } audio) return;
        var audioObservation = _audioEvidence?.BeginAudioUpdate() ?? default;
        try
        {
            var after = result.State;
            var (direction, cameraUp) = WalkingView(after.Position, after.Heading);
            audio.ObserveListener(after, Vector3.Cross(direction, cameraUp));
            // Below the surface the wind is gone, as in a cave.
            audio.Engine(default);
            audio.Ambience(cave?.Enclosure(after.Position) ?? (IsUnderWater(after.Position) ? 1 : 0));
            if (RainEnabled) audio.Rain(_rainLevel);
            audio.Wind(_windLevel);
            ObserveThunder(audio, after.Position);
            if (!audio.AdvanceStride(before.Position,after.Position,result.Status==PlanetWalkStatus.Moved,result.Grounded)) return;
            if (Obstacles(ReadInventory()?.Construction) is { } buildings)
            {
                var up = Unit(after.Position);
                var below = after with { Position = Subtract(after.Position, Scale(up,.04)) };
                // Any static contact or uncertainty owns support conservatively; do not
                // label a construction contact with the terrain below it.
                if (buildings.Sweep(ConstructionCollision.Body(after),ConstructionCollision.Body(below)).Status != VolumeQueryStatus.Clear) return;
            }
            if (PublishedFootstepMaterial.TryRead(terrain, _ports, _published, after.Position, after, out var material) &&
                (cave is null ? GameplayAudioRecipes.TryFootstep(material, out var sound) : CavePlanet.TryFootstep(material, out sound)))
                audio.Footstep(WaterDepth(after.Position) > .03 ? GameplaySound.WadeFootstep :
                    reference is not null && ReferenceSnowfall.Covers(reference, after.Position) ? GameplaySound.SnowFootstep : sound, after.Position);
        }
        finally { _audioEvidence?.EndAudioUpdate(audioObservation); }
    }

    private void ObserveCraftAudio(PlanetWalkState player,ModularCraftState craft,bool active)
    {
        var (direction, up) = WalkingView(player.Position, player.Heading);
        if (_audio is not { } audio) return;
        var audioObservation = _audioEvidence?.BeginAudioUpdate() ?? default;
        try
        {
            audio.ObserveCommittedCraft(player, craft, active, Vector3.Cross(direction, up));
            audio.Engine(default);
            if (RainEnabled) audio.Rain(_rainLevel);
            audio.Wind(_windLevel);
            ObserveThunder(audio, player.Position);
        }
        finally { _audioEvidence?.EndAudioUpdate(audioObservation); }
    }
}
internal sealed class GameplayAudioRuntime : IDisposable
{
    private readonly SpatialAudioMixer mixer;
    private readonly WindowsAudioOutput? output;
    private readonly GameplayAudioEvidence? evidence;
    private AudioVoiceId machine, exterior, cave, rainWash, rainPatter, windLow, windHigh, engineRumble, engineRoar;
    private const int RainBus = 4, ThunderBus = 5, WindLowBus = 6, WindHighBus = 7, RumbleBus = 8, RoarBus = 9;
    private bool rainAudible, windAudible, engineAudible;
    private const int ActionCapacity = 8;
    private readonly (GameplaySound Sound, PlanetVector Position)[] actions = new (GameplaySound, PlanetVector)[ActionCapacity];
    private int actionCount;
    private bool suspended=true, muted, settingsDirty, silencePending;
    private float master=1,effects=1,environment=1;
    // Uneven rock breaks contact for a few ticks between two steps. A longer gap is a fall.
    private const int StrideAirTicks = 6;
    private float stride;
    private int airTicks;
    private bool observed;
    private PlanetVector lastFoot;
    private Vector3 listener;
    internal GameplayAudioRuntime(bool openDevice = true, GameplayAudioEvidence? evidence = null)
    {
        this.evidence = evidence;
        var clips=Enum.GetValues<GameplaySound>().Select(s=>new PcmClip(GameplayAudioRecipes.CreatePcm(s,48_000),48_000)).ToArray();
        mixer=new SpatialAudioMixer(new(32,48_000,256,256,RoarBus + 1),clips);
        mixer.SetOutputSilenced(true);
        mixer.TrySetMasterGain(0); if (openDevice) output=new WindowsAudioOutput(mixer);
    }
    internal string Status => output is null ? "Audio offline fixture" : $"Audio preview: {output.State}; error 0x{output.LastError:X8}; queue refusals {mixer.QueueRefusals}";
    internal void SetLevels(float masterVolume,float effectsVolume,float environmentVolume,bool mute)
    {
        master=masterVolume; effects=effectsVolume; environment=environmentVolume; muted=mute; settingsDirty=true;
        mixer.SetOutputSilenced(suspended || muted);
        RetrySettings();
        ObserveOutput();
    }
    private void RetrySettings()
    {
        if (!settingsDirty) return;
        bool admitted=mixer.TrySetMasterGain(suspended?0:master);
        admitted=mixer.TrySetMuted(muted) && admitted;
        admitted=mixer.TrySetBusGain(0,effects) && admitted;
        admitted=mixer.TrySetBusGain(1,effects) && admitted;
        admitted=mixer.TrySetBusGain(ThunderBus,environment) && admitted;
        settingsDirty=!admitted;
        evidence?.Observe(AudioCommandKind.Levels, admitted, x: muted ? 1 : 0,
            y: suspended ? 1 : 0, first: suspended ? 0 : master, second: effects, third: environment);
    }
    internal void ObserveListener(PlanetWalkState player, Vector3? listenerRight = null)
    {
        RetrySuspension();
        if (silencePending || suspended && machine.Value!=0) return;
        listener=ToVector(player.Position);
        var right=listenerRight ?? Vector3.Cross(ToVector(player.Heading),Vector3.Normalize(listener));
        if(right.LengthSquared()<.000001f) right=Vector3.UnitX;
        bool listenerAdmitted = mixer.TrySetListener(listener,right);
        evidence?.Observe(AudioCommandKind.Listener, listenerAdmitted, x: player.Position.X,
            y: player.Position.Y, z: player.Position.Z, first: right.X, second: right.Y, third: right.Z);
        if(suspended) { suspended=false; settingsDirty=true; }
        RetrySettings();
        // The retained Stop and settings precede release. Render acquires this gate
        // before its FIFO prefix, so an older prefix cannot resume the old machine.
        mixer.SetOutputSilenced(muted);
        PlayActions();
        ObserveOutput();
    }
    internal bool AdvanceStride(PlanetVector before,PlanetVector after,bool moved,bool grounded=true)
    {
        double dx=after.X-before.X,dy=after.Y-before.Y,dz=after.Z-before.Z;
        double distance=Math.Sqrt(dx*dx+dy*dy+dz*dz);
        bool gap=!observed || before!=lastFoot;
        observed=true; lastFoot=after;
        if(!moved || gap || distance>.2) { stride=0; airTicks=0; return false; }
        if(!grounded)
        {
            if(++airTicks>StrideAirTicks) stride=0;
            return false;
        }
        airTicks=0;
        stride+=(float)distance;
        if(stride<.65f) return false;
        stride=0; return true;
    }
    internal void Footstep(GameplaySound sound,PlanetVector p)
    {
        if (!suspended)
        {
            bool admitted = mixer.TryPlay((int)sound,ToVector(p),12,1,0,128,false,out _);
            evidence?.Observe(AudioCommandKind.Footstep, admitted, (int)sound, p.X, p.Y, p.Z);
        }
    }
    /// <summary>
    /// Keeps a confirmed action until the next audible tick. An edit or a build holds movement, and
    /// with it the sound, until its frame is visible. Playing earlier would swallow the start.
    /// </summary>
    internal bool QueueAction(GameplaySound sound, PlanetVector position)
    {
        if (GameplayAudioRecipes.Describe(sound).Bus != GameplayAudioBus.Actions)
            throw new ArgumentOutOfRangeException(nameof(sound));
        if (actionCount == ActionCapacity)
        {
            evidence?.Observe(AudioCommandKind.Action, false, (int)sound, position.X, position.Y, position.Z);
            return false;
        }
        actions[actionCount++] = (sound, position);
        return true;
    }
    internal int PendingActions => actionCount;
    internal void DiscardActions() => actionCount = 0;
    private void PlayActions()
    {
        int played = 0;
        // A full command queue keeps the rest, in order, for the next tick.
        while (played < actionCount && mixer.TryPlay((int)actions[played].Sound, ToVector(actions[played].Position),
            24, 1, 0, 160, false, out _))
        {
            var (sound, p) = actions[played++];
            evidence?.Observe(AudioCommandKind.Action, true, (int)sound, p.X, p.Y, p.Z);
        }
        actions.AsSpan(played, actionCount - played).CopyTo(actions);
        actionCount -= played;
    }
    internal void Ambience(float amount)
    {
        if (suspended) return;
        var gains=GameplayAudioRecipes.CaveGains(amount);
        bool exteriorAdmitted = mixer.TrySetBusGain(2,gains.Exterior*environment);
        bool caveAdmitted = mixer.TrySetBusGain(3,gains.Cave*environment);
        evidence?.Observe(AudioCommandKind.Ambience, exteriorAdmitted && caveAdmitted,
            first: gains.Exterior*environment, second: gains.Cave*environment);
        // A loop must never start at the mixer's default bus gain when a full
        // queue refuses its level. The next host update retries without waiting.
        if (!exteriorAdmitted || !caveAdmitted) return;
        if(exterior.Value==0) mixer.TryPlay((int)GameplaySound.ExteriorAir,listener,100,1,2,32,true,out exterior);
        if(cave.Value==0) mixer.TryPlay((int)GameplaySound.CaveAir,listener,100,1,3,32,true,out cave);
        mixer.TrySetPosition(exterior,listener); mixer.TrySetPosition(cave,listener);
    }
    /// <summary>Rain around the listener. Without rain it starts no voice and sends no command.</summary>
    internal void Rain(float level)
    {
        if (suspended || level <= 0 && !rainAudible) return;
        bool admitted = mixer.TrySetBusGain(RainBus, level * environment);
        // A refused gain keeps the last one, so silence has to be sent again.
        rainAudible = level > 0 || !admitted;
        if (level > 0)
        {
            if (rainWash.Value == 0) mixer.TryPlay((int)GameplaySound.RainWash, listener, 100, 1, RainBus, 32, true, out rainWash);
            if (rainPatter.Value == 0) mixer.TryPlay((int)GameplaySound.RainPatter, listener, 100, 1, RainBus, 32, true, out rainPatter);
            mixer.TrySetPosition(rainWash, listener);
            mixer.TrySetPosition(rainPatter, listener);
        }
        evidence?.Observe(AudioCommandKind.Rain, admitted, first: level * environment);
    }
    /// <summary>Wind around the listener. A strong wind gets higher as well as louder. Calm air starts no voice and sends no command.</summary>
    internal void Wind(float level)
    {
        if (suspended || level <= 0 && !windAudible) return;
        bool low = mixer.TrySetBusGain(WindLowBus, level * environment);
        bool high = mixer.TrySetBusGain(WindHighBus, level * level * environment);
        // A refused gain keeps the last one, so silence has to be sent again.
        windAudible = level > 0 || !low || !high;
        // A loop must never start at the gain of a bus that refused its level.
        if (level > 0 && low && high)
        {
            if (windLow.Value == 0) mixer.TryPlay((int)GameplaySound.WindLow, listener, 100, 1, WindLowBus, 32, true, out windLow);
            if (windHigh.Value == 0) mixer.TryPlay((int)GameplaySound.WindHigh, listener, 100, 1, WindHighBus, 32, true, out windHigh);
            mixer.TrySetPosition(windLow, listener);
            mixer.TrySetPosition(windHigh, listener);
        }
        evidence?.Observe(AudioCommandKind.Wind, low && high, first: level * environment);
    }
    /// <summary>The main engine around the crew. Silence starts no voice and sends no command.</summary>
    internal void Engine(EngineMix mix)
    {
        bool running = mix.Rumble > 0 || mix.Roar > 0;
        if (suspended || !running && !engineAudible) return;
        bool rumble = mixer.TrySetBusGain(RumbleBus, mix.Rumble * effects);
        bool roar = mixer.TrySetBusGain(RoarBus, mix.Roar * effects);
        // A refused gain keeps the last one, so silence has to be sent again.
        engineAudible = running || !rumble || !roar;
        if (running && rumble && roar)
        {
            if (engineRumble.Value == 0) mixer.TryPlay((int)GameplaySound.EngineRumble, listener, 100, 1, RumbleBus, 192, true, out engineRumble);
            if (engineRoar.Value == 0) mixer.TryPlay((int)GameplaySound.EngineRoar, listener, 100, 1, RoarBus, 192, true, out engineRoar);
            mixer.TrySetPosition(engineRumble, listener);
            mixer.TrySetPosition(engineRoar, listener);
        }
        evidence?.Observe(AudioCommandKind.Engine, rumble && roar, first: mix.Rumble * effects, second: mix.Roar * effects);
    }
    /// <summary>The cabin of a flying craft. It keeps out air, rain and wind, which return with the first step on the ground.</summary>
    internal void Cabin()
    {
        if (suspended) return;
        mixer.TrySetBusGain(2, 0);
        mixer.TrySetBusGain(3, 0);
        Rain(0);
        Wind(0);
    }
    /// <summary>Plays the thunder of one bolt from its direction. The mix already holds the loss over the distance.</summary>
    internal void Thunder(in ThunderClap clap, in ThunderMix mix)
    {
        if (suspended) return;
        var direction = Vector3.Normalize(ToVector(clap.Source) - listener);
        // So close to the listener the mixer takes nothing away, and the direction stays when the player walks on.
        var source = float.IsFinite(direction.X) ? listener + direction : listener;
        Play(GameplaySound.ThunderCrack, mix.Crack);
        Play(GameplaySound.ThunderRoll, mix.Roll);
        Play(GameplaySound.ThunderRumble, mix.Rumble);

        void Play(GameplaySound sound, float gain)
        {
            if (gain <= 0) return;
            bool admitted = mixer.TryPlay((int)sound, source, 10_000, gain, ThunderBus, 176, false, out _);
            evidence?.Observe(AudioCommandKind.Thunder, admitted, (int)sound, source.X, source.Y, source.Z, gain);
        }
    }
    internal void Machine(PlanetVector p,bool active)
    {
        if(!active)
        {
            if(machine.Value!=0)
            {
                bool admitted = mixer.TryStop(machine);
                if (admitted) machine=default;
                evidence?.Observe(AudioCommandKind.MachineStop, admitted);
            }
            return;
        }
        if (suspended) return;
        if(machine.Value==0)
        {
            bool admitted = mixer.TryPlay((int)GameplaySound.CraftThruster,ToVector(p),30,1,1,192,true,out machine);
            evidence?.Observe(AudioCommandKind.MachineStart, admitted, (int)GameplaySound.CraftThruster, p.X, p.Y, p.Z);
        }
        else
        {
            bool admitted = mixer.TrySetPosition(machine,ToVector(p));
            evidence?.Observe(AudioCommandKind.MachinePosition, admitted, x: p.X, y: p.Y, z: p.Z);
        }
    }
    internal void Suspend()
    {
        mixer.SetOutputSilenced(true);
        suspended=true; silencePending=true;
        RetrySuspension(); stride=0; observed=false;
        evidence?.Observe(AudioCommandKind.Suspend, true);
        ObserveOutput();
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
    private void ObserveOutput()
    {
        if (output is not null) evidence?.ObserveOutputState((int)output.State, output.LastError, mixer.QueueRefusals);
    }
    public void Dispose()
    {
        output?.Dispose();
        if (evidence is null) return;
        // Timing belongs to the audio owner until its successful stop. A timeout above
        // leaves this instance retained and exports no final timing or mixer voices.
        var timing = output?.Timing ?? default;
        if (!evidence.Complete(new(output is not null, output?.State.ToString() ?? "Stopped",
            output?.LastError ?? 0, mixer.QueueRefusals, timing.Callbacks, timing.PeriodMicroseconds,
            timing.FillP50, timing.FillP99, timing.FillMaximum, timing.WakeIntervalP50,
            timing.WakeIntervalP99, timing.WakeIntervalMaximum, timing.EmptyBufferWakes, timing.MultimediaPriority),
            typeof(GameplayAudioRuntime).Assembly, typeof(GameplayAudioRecipes).Assembly,
            typeof(SpatialAudioMixer).Assembly, typeof(WindowsAudioOutput).Assembly))
            Console.Error.WriteLine($"Audio evidence could not be published: {evidence.PublicationError}");
    }
    private static Vector3 ToVector(PlanetVector p)=>new((float)p.X,(float)p.Y,(float)p.Z);
}

internal static class PublishedFootstepMaterial
{
    // On a slope the round body rests beside the foot point, which then hangs above the ground.
    // This is that height on the steepest walkable ground (45 degrees), with the 2 cm support reach.
    private const double Reach = PlanetSurfaceWalker.BodyRadius * 0.41421356237309515 + 0.02 * 1.4142135623730951;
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
        // The limit counts every triangle of the window, also those that the hierarchy skips.
        var queryLimits = limits ?? VolumeQueryLimits.Default;
        var probe = lease.Raycast(new(foot.X+up.X*.04,foot.Y+up.Y*.04,foot.Z+up.Z*.04),
            new(foot.X-up.X*Reach,foot.Y-up.Y*Reach,foot.Z-up.Z*Reach),hits,queryLimits);
        var current = ports.Committed.Read();
        if(probe.Status != VolumeQueryStatus.Contact || probe.Count == 0 || probe.Terrain != expected ||
            !ReferenceEquals(cut.Root,current.Root) || cut.Stamp != current.Stamp) return false;
        var hit = hits[0];
        double dx=hit.Position.X-foot.X, dy=hit.Position.Y-foot.Y, dz=hit.Position.Z-foot.Z;
        if(hit.Normal.X*up.X+hit.Normal.Y*up.Y+hit.Normal.Z*up.Z < .7071067811865476 ||
            dx*dx+dy*dy+dz*dz > (Reach+.001)*(Reach+.001)) return false;
        material = hit.Material;
        return true;
    }
}
