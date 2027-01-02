using System.Diagnostics;
using System.Numerics;
using Groundwork.Core;
using Groundwork.Rendering;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;
using static WorldsYetUnseen.Client.LooseBodyProofHost;

namespace WorldsYetUnseen.Client;

internal static partial class GameHost
{
    /// <summary>Hears rain on real Far Horizon terrain, under real blocks and in a dug hole, without a renderer or a sound device.</summary>
    internal static void VerifyRainAudio()
    {
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        Console.WriteLine("PASS: " + RunEditProofWorld(world => VolumeExploration.VerifyRainAudioAsync(world, cancel.Token)));
        Console.WriteLine("PASS: " + RunEditProofWorld(world => VolumeExploration.VerifyRainOnDenseGroundAsync(world, cancel.Token)));
    }
}

internal sealed partial class VolumeExploration
{
    internal static async Task<string> VerifyRainAudioAsync(WorldSafetyPorts world, CancellationToken token)
    {
        var planet = new ReferencePlanet(new Guid("87ac32eb-b206-4aa9-8a58-c066e950e678"), 351);
        using var exploration = new VolumeExploration(world, planet, null!, null, null, null, null, freeTestWorld: true,
            volumeAurora: new(FreeTestWorld: true, PreviewClouds: true, PreviewCloudLayers: true, PreviewRain: true));
        using var terrain = exploration.CreateTerrain(restore: false);
        return await exploration.HearRainAsync(terrain, planet, token).ConfigureAwait(false);
    }

    /// <summary>Away from the poles and the equator the ground lies across the grid, and a fine window has far more triangles.</summary>
    internal static async Task<string> VerifyRainOnDenseGroundAsync(WorldSafetyPorts world, CancellationToken token)
    {
        const int earlierLimit = 65_536;
        var planet = new ReferencePlanet(new Guid("87ac32eb-b206-4aa9-8a58-c066e950e678"), 351);
        using var exploration = new VolumeExploration(world, planet, null!, null, null, null, null, freeTestWorld: true,
            volumeAurora: new(FreeTestWorld: true, PreviewClouds: true, PreviewCloudLayers: true, PreviewRain: true));
        using var terrain = exploration.CreateTerrain(restore: false);
        var up = Unit(new PlanetVector(1, 1, 1));
        var foot = Scale(up, exploration.FindGroundRadius(up));
        _ = await exploration.PublishScanTerrainAsync(terrain, foot, token).ConfigureAwait(false);
        int triangles;
        using (var lease = terrain.TryRead()!)
        {
            var hits = new VolumeRayHit[16];
            triangles = lease.Raycast(Add(foot, Scale(up, 2 * RainShelter.ProbeBelow)), Add(foot, Scale(up, -RainShelter.ProbeBelow)),
                hits, VolumeQueryLimits.Default).TriangleTests;
        }
        Check(triangles > earlierLimit, $"The dense place has only {triangles} triangles.");
        var times = new List<double>();
        float exposure = 0;
        for (var tick = 0; tick < 8 * RainShelter.Columns / RainColumnsPerTick; tick++)
        {
            // Every pass over the map measures all columns again.
            if (tick % (RainShelter.Columns / RainColumnsPerTick) == 0) exploration._rainRevision = ulong.MaxValue;
            var start = Stopwatch.GetTimestamp();
            exploration.UpdateRainShelter(terrain, foot);
            exposure = exploration._rainShelter!.Exposure(foot);
            times.Add(Stopwatch.GetElapsedTime(start).TotalMicroseconds);
        }
        times.Sort();
        var top = exploration._rainShelter!.TopAbove(foot) ?? double.NaN;
        Check(Math.Abs(top) < 3, "The dense ground is unknown to the map.");
        Check(exposure > .4f, $"Rain on dense ground is silent ({exposure}).");
        // Forty metres of rock above a place stop the rain at the ground, not at a lower limit of the look.
        var deep = Scale(foot, 1 - 40 / Length(foot));
        for (var tick = 0; tick < RainShelter.Columns / RainColumnsPerTick; tick++) exploration.UpdateRainShelter(terrain, deep);
        Check(exploration._rainShelter.TopAbove(deep) is { } surface && Math.Abs(surface - 40 - top) < .1 && exploration._rainShelter.Exposure(deep) == 0,
            $"The surface far above is not in the map: {exploration._rainShelter.TopAbove(deep)}.");
        exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
        return FormattableString.Invariant($"rain among {triangles} triangles: exposure {exposure:F2}. The map takes {times[times.Count / 2]:F0} us (p95 {times[times.Count * 95 / 100]:F0} us) per tick.");
    }

    private double FindGroundRadius(PlanetVector up)
    {
        for (var radius = ReferencePlanet.RadiusMeters + 256; radius > ReferencePlanet.RadiusMeters - 256; radius--)
            if (Field.SampleDensity(Descriptor.SampleAt(Scale(up, radius)).Vertex) < 0)
                return radius + 1;
        throw new InvalidOperationException("The direction has no ground.");
    }

    private async Task<string> HearRainAsync(VolumeStreamingCoordinator terrain, ReferencePlanet world, CancellationToken token)
    {
        // Wet ground stays after the rain, so it has checks of its own below.
        _wetGround = false;
        var state = new PlanetWalkState(world.FindSpawnCandidates().First(), East, default);
        var begin = await PublishScanTerrainAsync(terrain, state.Position, token).ConfigureAwait(false);
        using var audio = _audio = new GameplayAudioRuntime(openDevice: false);
        audio.SetLevels(1, 1, 1, false);
        var samples = new float[512];

        _environmentTick = Weather(rain: false);
        Hear(120);
        Check(_rainLevel == 0 && _rainShelter is null && audio.StatisticsProof().StartedVoices == 0, "Dry weather starts rain or its map.");
        Check(See() is null, "Dry weather draws rain.");
        _environmentTick = Weather(rain: true);
        var generations = terrain.Statistics.Generations;
        var first = Hear(90);
        var open = _rainLevel;
        Check(first <= RainLevelStep && open > .4f && Loud() && audio.StatisticsProof().StartedVoices == 2, $"Rain in the open is silent or starts at once ({first}, {open}).");
        Check(terrain.Statistics.Generations == generations, "Rain requested terrain.");
        Check(_rainShelter!.TopAbove(state.Position) is { } ground && Math.Abs(ground) < .5, "The ground under the player is not the highest surface.");

        Check(WindShelter(terrain, state.Position) == 1, "The open ground keeps the wind off.");

        // The picture takes the strength of the sound and the same map.
        var visible = See();
        Check(visible is { } seen && seen.Strength == _rainFall && seen.Strength == ReferenceRain.Strength(_opticalWeather!, Descriptor, state.Position, _environmentTick, 0),
            "The picture has another rain than the sound.");
        var drawn = visible!.Value;
        Check(Top() is { } bare && Math.Abs(drawn.EyeMeters.Z - bare - 1.65f) < .5f, "The drops do not end on the ground.");
        var (day, night) = (See(tick: 9_000)!.Value.Light, See(tick: 27_000)!.Value.Light);
        Check(day.X is > .2f and < .6f && night.X is > .005f and < .05f, $"Drops have the wrong light by day ({day}) or at night ({night}).");
        Check(ReferenceEquals(See()!.Value.Ground, drawn.Ground), "Every frame makes a new height map.");
        Check(See(fraction: .5)!.Value.Seconds - drawn.Seconds is > .008 and < .009, "The drops do not follow the weather clock.");

        // A flight rests the rain while the weather goes on. The landing takes the new weather at once.
        foreach (var toRain in new[] { false, true })
        {
            _environmentTick = Weather(rain: !toRain);
            Hear(90);
            Check(See() is null == toRain, "The weather before the landing is wrong.");
            _environmentTick = Weather(rain: toRain);
            Check(See() is null, "The first picture after a landing has the rain of the start.");
            ObserveRain(terrain, state.Position);
            Check((See()?.Strength ?? 0) == ReferenceRain.Strength(_opticalWeather!, Descriptor, state.Position, _environmentTick, 0) &&
                _rainLevel <= RainLevelStep, "The landing keeps the rain of the start.");
        }
        Hear(90);

        // Dig below the feet. The hole must show in the map without any other change.
        var up = Unit(state.Position);
        var center = Descriptor.SampleAt(Subtract(state.Position, up)).Vertex;
        (_, begin) = await ExecuteLocalEditCpuStep(terrain, reuse: true, begin, state.Position, center,
            VolumeBrushOperation.Remove, false, Add(state.Position, up), Subtract(state.Position, Scale(up, 40)), token).ConfigureAwait(false);
        Hear(90);
        Check(_rainShelter.TopAbove(state.Position) < -.5, $"The dug hole is not in the map: {_rainShelter.TopAbove(state.Position)}.");

        // A roof of real blocks, 5 metres wide and well above the player, then the largest building the game allows.
        await BuildAsync(400).ConfigureAwait(false);
        Hear(180);
        var hut = _rainLevel;
        Check(!ReferenceEquals(See()!.Value.Ground, drawn.Ground) && Top() > See()!.Value.EyeMeters.Z, "It rains through the roof in the picture.");
        Check(_rainShelter.TopAbove(state.Position) is > 2 and < 4 && hut < .75f * open, $"The roof keeps no rain off: {_rainShelter.TopAbove(state.Position)}, {open} became {hut}.");
        // Buildings count up to the full height of the look, also above the loaded terrain.
        foreach (var height in new[] { 30.0, 90.0 })
        {
            await BuildAsync(400, height).ConfigureAwait(false);
            Hear(180);
            Check(_rainShelter.TopAbove(state.Position) is { } high && Math.Abs(high - height) < 1.5 && Math.Abs(_rainLevel - hut) < .05f &&
                Top() > See()!.Value.EyeMeters.Z, $"Rain falls through a roof {height} metres up: {_rainShelter.TopAbove(state.Position)}, {_rainLevel}.");
        }
        await BuildAsync(400).ConfigureAwait(false);
        Hear(180);
        var usual = Measure();
        await BuildAsync(ConstructionState.MaximumBlocks).ConfigureAwait(false);
        var full = Measure();

        audio.Suspend();
        audio.RenderProof(samples);
        Check(!Loud(), "Rain sounds during a pause.");
        _environmentTick = Weather(rain: false);
        Hear(120);
        Check(_rainLevel == 0 && !Loud() && See() is null, "Rain stays after the shower.");

        // Wet ground outlasts the shower in the picture alone. A roof over the whole map keeps it dry.
        _wetGround = true;
        _environmentTick = Weather(rain: true);
        Hear(90);
        Check(See() is { Strength: > .6f, GroundWet: > 0 }, "Rain leaves the ground dry.");
        while (ReferenceRain.Strength(_opticalWeather!, Descriptor, state.Position, _environmentTick, 0) > 0) _environmentTick += 60;
        Hear(90);
        Check(_rainLevel == 0 && !Loud() && See() is { Strength: 0, GroundWet: > .1f }, $"The ground dries with the last drop ({_groundWet}).");
        // The player is put somewhere else. The ground there follows from its own weather, not from the shower here.
        _groundWet = 1;
        _rainFoot = Scale(_rainFoot, 1.1);
        ObserveRain(terrain, state.Position);
        Check(_groundWet == ReferenceWetGround.Evaluate(_opticalWeather!, world, state.Position, _environmentTick), "A jump keeps the wet ground of the old place.");
        // At the mouth of a cave the land turns wet over two seconds.
        (_groundLook, _groundOpen, _groundOpenTarget) = (_environmentTick - 2 * GroundLookTicks, 0, 1);
        FollowOpenGround(state.Position);
        Check(_groundOpen == GroundOpenStep, $"The land turns wet at once ({_groundOpen}).");
        Check(OpenGround([float.NaN, 9, 12], 2) == 0 && OpenGround(new float[RainShelter.Columns], 2) == 1, "A cave has wet ground.");
        _wetGround = false;
        _environmentTick = Weather(rain: false);
        Hear(120);
        Check(See() is null, "Wet ground shows without its switch.");

        // The picture needs no sound device.
        _audio = null;
        _environmentTick = Weather(rain: true);
        _rainStrength = null;
        ObserveRain(terrain, state.Position);
        Check(See() is { Strength: > .6f } && _rainLevel == 0, "Rain without sound is invisible.");
        HearThunder();
        var wind = HearWind();
        Finish(await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
        return FormattableString.Invariant($"rain on Far Horizon: level {open:F2} in the open, {hut:F2} under a roof, silent in dry weather and pauses. The map takes {usual} per tick, {full} with {ConstructionState.MaximumBlocks} blocks. Wind takes {wind}.");

        // The roof over the player and the rock below keep the wind off. Returns the cost of a tick.
        string HearWind()
        {
            using var mixer = _audio = new GameplayAudioRuntime(openDevice: false);
            Check(WindShelter(terrain, state.Position) is > 0 and < .5f && WindShelter(terrain, Subtract(state.Position, Scale(up, 40))) == 0,
                "Roof and rock do not keep the wind off.");
            var (times, reads, roofs) = (new List<double>(), new List<double>(), new List<double>());
            var committed = _tick;
            for (var pass = 0; pass < 1_200; pass++)
            {
                _environmentTick++;
                _tick++;
                var start = Stopwatch.GetTimestamp();
                ObserveWind(terrain, state.Position);
                (_tick % WindTicks == WindTicks / 2 ? roofs : _tick % WindTicks == 0 ? reads : times).Add(Stopwatch.GetElapsedTime(start).TotalMicroseconds);
            }
            _tick = committed;
            Check(_windLevel is > 0 and < .5f, $"The wind under the roof is {_windLevel}.");
            _audio = null;
            times.Sort();
            reads.Sort();
            roofs.Sort();
            return FormattableString.Invariant($"{times[times.Count / 2]:F1} us per tick, {reads[reads.Count / 2]:F0} us (p95 {reads[reads.Count * 95 / 100]:F0} us) for the weather and {roofs[roofs.Count / 2]:F0} us (p95 {roofs[roofs.Count * 95 / 100]:F0} us) for the roof once in {WindTicks} ticks");
        }

        // The thunder that the rules promise for this place reaches the mixer at its tick.
        void HearThunder()
        {
            var rules = new Thunder(new(world), background: false);
            var tick = Weather(rain: true);
            while (rules.Update(tick, state.Position) is null)
                Check(++tick < 7200 * 60, "This world has no thunder.");
            using var mixer = new GameplayAudioRuntime(openDevice: false);
            mixer.SetLevels(1, 1, 1, false);
            mixer.ObserveListener(state);
            for (_environmentTick = tick - 20; _environmentTick <= tick; _environmentTick++)
            {
                Check(mixer.StatisticsProof().StartedVoices == 0, "Thunder comes too early.");
                ObserveThunder(mixer, state.Position);
                SpinWait.SpinUntil(() => !_thunder!.Searching);
                mixer.RenderProof(samples);
            }
            Check(mixer.StatisticsProof().StartedVoices is >= 1 and <= 3, "Thunder is silent.");
        }

        // Every tick measures new columns, as if the ground changed all the time.
        string Measure()
        {
            var times = new List<double>();
            for (var pass = 0; pass < 8; pass++)
            {
                _rainVersion++;
                for (var tick = 0; tick < 36; tick++)
                {
                    var start = Stopwatch.GetTimestamp();
                    UpdateRainShelter(terrain, state.Position);
                    _ = _rainShelter.Exposure(state.Position);
                    times.Add(Stopwatch.GetElapsedTime(start).TotalMicroseconds);
                }
            }
            times.Sort();
            return FormattableString.Invariant($"{times[times.Count / 2]:F0} us (p95 {times[times.Count * 95 / 100]:F0} us)");
        }

        ulong Weather(bool rain)
        {
            for (var tick = ReferenceWeather.InitialTick; tick < 7200 * 60; tick += 30)
                if (ReferenceRain.Strength(_opticalWeather!, Descriptor, state.Position, tick, 0) is var strength && (rain ? strength > .6f : strength == 0))
                    return tick;
            throw new InvalidOperationException("The rain route has no such weather.");
        }

        RenderRain? See(ulong? tick = null, double fraction = 0)
        {
            _previewTime = tick;
            var camera = Camera(terrain.View, state.Position, state.Heading, (_environmentTick, fraction));
            _previewTime = null;
            Check(new RenderFrame(1, Sky) { Scene = new(Matrix4x4.Identity, Vector4.One, Matrix4x4.Identity, 1, .1f, 100) { Rain = camera.Rain } }.IsValid,
                "The renderer refuses the rain.");
            return camera.Rain;
        }

        // Height at which the picture ends the rain in the column of the camera.
        float Top()
        {
            var tops = new float[RainShelter.Columns];
            var (x, y) = _rainShelter!.ReadTops(tops);
            var eye = See()!.Value.EyeMeters;
            return tops[((int)MathF.Floor(eye.Y) - y) * RainShelter.Width + (int)MathF.Floor(eye.X) - x];
        }

        // Returns the first level. The clock stands still, so only the place decides.
        float Hear(int ticks)
        {
            _rainStrength = null;
            float? before = null;
            for (var tick = 0; tick < ticks; tick++)
            {
                audio.ObserveListener(state);
                ObserveRain(terrain, state.Position);
                audio.Rain(_rainLevel);
                before ??= _rainLevel;
                audio.RenderProof(samples);
            }
            return before!.Value;
        }

        bool Loud() => samples.Any(static sample => sample != 0);

        async Task BuildAsync(int count, double height = 2.6)
        {
            Check(ConstructionAnchor.TryCreate(Add(state.Position, Scale(up, height)), out var draft), "The roof has no anchor.");
            var anchor = draft with { Id = 1 };
            var previous = ReadInventory()!;
            var side = (int)Math.Ceiling(Math.Sqrt(count));
            // Which grid axis points up depends on the place, so the slab spans the other two.
            var blocks = Enumerable.Range(0, count).Select(i => Slab(anchor, i, side)).ToArray();
            var construction = new ConstructionState(previous.Construction.Revision + 1, (uint)count + 2, [anchor], [.. blocks]);
            Check(construction.IsValid(), "The roof is invalid.");
            var cut = await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false);
            Check(CommitInventoryRoot(cut, previous, previous with { Construction = construction }, token), "The roof was refused.");
            _ = await BeginAsync(token).ConfigureAwait(false);
        }

        ConstructionBlock Slab(ConstructionAnchor anchor, int index, int side)
        {
            var (a, b) = ((short)(index % side - side / 2), (short)(index / side - side / 2));
            var frame = anchor.Frame;
            var (x, y, z) = (Math.Abs(Dot(frame.XAxis, up)), Math.Abs(Dot(frame.YAxis, up)), Math.Abs(Dot(frame.ZAxis, up)));
            var (px, py, pz) = x > y && x > z ? ((short)0, a, b) : y > z ? (a, (short)0, b) : (a, b, (short)0);
            return new((uint)index + 2, anchor.Id, px, py, pz, ConstructionBlockType.Cube, 0);
        }
    }
}
