using Groundwork.Core;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;
using static WorldsYetUnseen.Client.LooseBodyProofHost;

namespace WorldsYetUnseen.Client;

internal static partial class GameHost
{
    /// <summary>Walks into a real cave with audible feedback and commits real blocks, without a renderer or a sound device.</summary>
    internal static void VerifyGameplayActionAudio()
    {
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        Console.WriteLine("PASS: " + RunEditProofWorld(world => VolumeExploration.VerifyStepsOnDenseGroundAsync(world, cancel.Token)));
        foreach (var connected in new[] { false, true })
        {
            var first = Run();
            Check(first.SequenceEqual(Run()), "A repeated cave route changed its sounds.");
            Console.WriteLine($"PASS: {(connected ? CavePlanet.ConnectedName : CavePlanet.Name)} walk into the cave, two repetitions: {string.Join(", ", first)}.");

            string[] Run() => RunEditProofWorld(world => VolumeExploration.VerifyActionAudioAsync(world, connected, cancel.Token),
                initialState: id => new CaveInventory(id, InventoryOperations.Acquire(InventoryOperations.Equip(
                    InventoryState.Empty with { Carried = [new(0, InventoryItem.Tool, 1)] }, 0).State, [new(InventoryItem.Stone, 2)]).State));
        }
    }
}

internal sealed partial class VolumeExploration
{
    internal static async Task<string[]> VerifyActionAudioAsync(WorldSafetyPorts world, bool connected, CancellationToken token)
    {
        using var exploration = new VolumeExploration(world, null, null!, null, null, null, null, freeTestWorld: true)
        {
            UnsavedCave = new(new Guid("0d6fd1b4-7a55-4a5e-9f0c-3c1f3a0f5a11"), CavePlanet.Seed, connected)
        };
        using var terrain = exploration.CreateTerrain(restore: false);
        return await exploration.WalkIntoCaveWithAudioAsync(terrain, token).ConfigureAwait(false);
    }

    /// <summary>Away from the poles and the equator the ground lies across the grid. With sky effects the whole window is
    /// fine there and has far more triangles than at the start.</summary>
    internal static async Task<string> VerifyStepsOnDenseGroundAsync(WorldSafetyPorts world, CancellationToken token)
    {
        const int earlierLimit = 65_536;
        var planet = new ReferencePlanet(new Guid("87ac32eb-b206-4aa9-8a58-c066e950e678"), 351);
        using var exploration = new VolumeExploration(world, planet, null!, null, null, null, null, freeTestWorld: true,
            volumeAurora: new(FreeTestWorld: true, PreviewClouds: true));
        using var terrain = exploration.CreateTerrain(restore: false);
        var up = Unit(new PlanetVector(1, 1, 1));
        var radius = ReferencePlanet.RadiusMeters + 256;
        while (exploration.Field.SampleDensity(exploration.Descriptor.SampleAt(Scale(up, radius)).Vertex) >= 0)
            Check(--radius > ReferencePlanet.RadiusMeters - 256, "The dense place has no ground.");
        _ = await exploration.PublishScanTerrainAsync(terrain, Scale(up, radius), token).ConfigureAwait(false);
        PlanetVector foot;
        int triangles;
        using (var lease = terrain.TryRead()!)
        {
            var hits = new VolumeRayHit[16];
            var ground = lease.Raycast(Scale(up, radius + 8), Scale(up, radius - 8), hits, VolumeQueryLimits.Default);
            Check(ground.Status == VolumeQueryStatus.Contact, $"The dense place has no ground: {ground.Status}.");
            (foot, triangles) = (hits[0].Position, ground.TriangleTests);
        }
        Check(triangles > earlierLimit, $"The dense place has only {triangles} triangles.");
        Check(PublishedFootstepMaterial.TryRead(terrain, exploration._ports, exploration._published, foot, null, out var material) &&
            GameplayAudioRecipes.TryFootstep(material, out _), $"Steps among {triangles} triangles are silent.");
        exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
        return FormattableString.Invariant($"steps sound among {triangles} triangles.");
    }

    private async Task<string[]> WalkIntoCaveWithAudioAsync(VolumeStreamingCoordinator terrain, CancellationToken token)
    {
        var events = new List<string>();
        var samples = new float[512];
        PlanetWalkState? spawn = null;
        foreach (var probe in CaveTerrain.Probes())
        {
            await PublishAsync(probe, CavePlanet.Heading).ConfigureAwait(false);
            using var lease = terrain.TryRead() ?? throw new InvalidOperationException("Audio route terrain is not published.");
            spawn = CaveTerrain.TryConfirm(lease, probe);
            if (spawn is not null) break;
        }
        var state = spawn ?? throw new InvalidOperationException("Audio route has no cave spawn.");
        using var audio = _audio = new GameplayAudioRuntime(openDevice: false);
        audio.SetLevels(1, 1, 1, false);

        // Away from the mouth and back to it.
        await StepsAsync(2, _ => (-1, 0), 120).ConfigureAwait(false);
        await StepsAsync(2, _ => (1, 0), 120).ConfigureAwait(false);
        Check(events.All(name => name == "step on rock 21"), "The surface of the cave world has the wrong steps.");
        Check(cave!.Enclosure(state.Position) == 0, "The surface beside the cave mouth sounds like a cave.");
        var largest = 0f;
        var before = cave.Enclosure(state.Position);
        var step = 0;
        for (; step < 480 && !HasCaveRoof(terrain, state); step++)
        {
            await WalkAsync(1).ConfigureAwait(false);
            var after = cave.Enclosure(state.Position);
            largest = Math.Max(largest, Math.Abs(after - before));
            before = after;
        }
        Check(HasCaveRoof(terrain, state) && before == 1, $"The cave below its roof does not sound like one ({before}).");
        Check(largest < 0.2f, $"The way into the cave jumps by {largest} in one step.");
        events.Add($"cave after {step} steps");

        // Every refused outcome stays silent. The accepted one sounds once, in order.
        var center = Descriptor.SampleAt(state.Position).Vertex;
        foreach (var outcome in Enum.GetValues<TerrainPublicationOutcome>())
            foreach (var operation in new[] { VolumeBrushOperation.Remove, VolumeBrushOperation.Add })
            {
                ObserveTerrainEditAudio(outcome, operation, center);
                Check(audio.PendingActions == (outcome == TerrainPublicationOutcome.Presented ? 1 : 0), $"Terrain edit {outcome} has the wrong sound.");
                if (audio.PendingActions == 1) await HearAsync(operation == VolumeBrushOperation.Add ? "fill" : "dig").ConfigureAwait(false);
            }

        var place = FreeBlock(input: 1);
        await CommitConstructionAsync(terrain, place, token).ConfigureAwait(false);
        await HearAsync("place").ConfigureAwait(false);
        await CommitConstructionAsync(terrain, place, token).ConfigureAwait(false);
        await SilentAsync("a repeated command").ConfigureAwait(false);
        await CommitConstructionAsync(terrain, place with { Input = 2 }, token).ConfigureAwait(false);
        await SilentAsync("an outdated placement").ConfigureAwait(false);

        var built = ReadInventory()!;
        var target = built.Construction.Blocks.Single();
        var remove = new BuildCommand(_buildSession, 3, built, _published, null, target.Id, false);
        _pitch = -1.5f;
        await CommitConstructionAsync(terrain, remove, token).ConfigureAwait(false);
        await SilentAsync("a block out of view").ConfigureAwait(false);
        AimAtBlock();
        await CommitConstructionAsync(terrain, remove with { Input = 4 }, token).ConfigureAwait(false);
        Check(ReadInventory()!.Construction.Blocks.IsEmpty, $"Audio route kept its block: {CurrentNotice}");
        await HearAsync("dismantle").ConfigureAwait(false);

        // A pause between the action and its sound drops it.
        ObserveTerrainEditAudio(TerrainPublicationOutcome.Presented, VolumeBrushOperation.Remove, center);
        PauseAudio();
        await SilentAsync("an action before a pause").ConfigureAwait(false);

        // Uneven cave ground breaks contact all the time. Steps must sound there too.
        await StepsAsync(2, tick => Math.SinCos(tick / 40 * 2.4) is var turn ? (turn.Cos, turn.Sin) : default, 900).ConfigureAwait(false);
        Check(events[^1] is "step on rock 22" or "step on rock 26", $"The cave floor has the wrong steps: {events[^1]}");
        return [.. events];

        async Task StepsAsync(int count, Func<int, (double Forward, double Right)> route, int limit)
        {
            for (var tick = 0; count > 0; tick++)
            {
                Check(tick < limit, "Walking on cave rock makes no sound.");
                var started = audio.StatisticsProof().StartedVoices;
                var (forward, right) = route(tick);
                await WalkAsync(forward, right).ConfigureAwait(false);
                // The first tick also starts the two ambience loops.
                if (started < 2 || audio.StatisticsProof().StartedVoices == started) continue;
                Check(PublishedFootstepMaterial.TryRead(terrain, _ports, _published, state.Position, state, out var material) &&
                    CavePlanet.TryFootstep(material, out _), "A step sounded without published rock below it.");
                events.Add($"step on rock {material}");
                count--;
            }
        }

        async Task PublishAsync(PlanetVector position, PlanetVector heading)
        {
            var selection = SelectTerrain(position, heading);
            var frame = terrain.View.Frame.TryRebase(position, out var moved) ? moved : terrain.View.Frame;
            var view = terrain.ChangeView(frame, 1);
            Check(terrain.ConfirmMask(view), "Audio route mask refused.");
            var revision = _published.TerrainRevision;
            Check(terrain.TryStage(VolumeWorkClass.Movement, selection, revision, 1, MeshBytes, Charge(selection), Field, out var staged) ==
                VolumeAdmission.Accepted && staged is not null, "Audio route terrain refused.");
            using var work = staged!;
            Check(await ExecuteTerrainAsync(work, token).ConfigureAwait(false), "Audio route terrain failed.");
            await PublishLocalEditCpuWork(terrain, work, view, token).ConfigureAwait(false);
            Finish(await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
        }

        async Task WalkAsync(double forward, double right = 0)
        {
            if (terrain.View.Frame.TryRebase(state.Position, out _))
            {
                SuspendAudio();
                await PublishAsync(state.Position, state.Heading).ConfigureAwait(false);
            }
            var begin = await BeginAsync(token).ConfigureAwait(false);
            terrain.BeginTick(begin);
            var draft = PlanCaveMovement(terrain, state, forward, right, out var status);
            var cut = await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false);
            var prepared = draft is null ? null : terrain.TryPrepareMovement(draft, cut, []);
            Check(Finish(cut, prepared).Status == BarrierStatus.Committed && draft is not null, $"Audio route held ({status}).");
            // The published material probe reads resident collision only. No generation may be staged for sound.
            var generations = terrain.Statistics.Generations;
            var used = terrain.Statistics.Used;
            ObserveWalkingAudio(terrain, state, draft!.Result);
            Check(terrain.Statistics.Generations == generations && terrain.Statistics.Used == used, "Sound requested terrain.");
            state = draft.Result.State;
            audio.RenderProof(samples);
            Drain(terrain);
        }

        async Task HearAsync(string name)
        {
            var started = audio.StatisticsProof().StartedVoices;
            Check(audio.PendingActions == 1, $"Confirmed action has no sound: {name}. {CurrentNotice}");
            await WalkAsync(0).ConfigureAwait(false);
            await WalkAsync(0).ConfigureAwait(false);
            Check(audio.PendingActions == 0 && audio.StatisticsProof().StartedVoices == started + 1, $"Action did not sound once: {name}");
            events.Add(name);
        }

        async Task SilentAsync(string name)
        {
            var started = audio.StatisticsProof().StartedVoices;
            Check(audio.PendingActions == 0, $"Refused action has a sound: {name}");
            await WalkAsync(0).ConfigureAwait(false);
            Check(audio.StatisticsProof().StartedVoices == started, $"Refused action was heard: {name}");
        }

        BuildCommand FreeBlock(ulong input)
        {
            var camera = Camera(terrain.View, state.Position, state.Heading).Position;
            using var lease = terrain.TryRead() ?? throw new InvalidOperationException("Audio route lost its terrain.");
            var reason = "";
            for (var turn = 0; turn < 72; turn++)
            {
                _yaw = turn % 24 * MathF.Tau / 24;
                _constructionSnap = false;
                _pitch = turn / 24 * 0.25f - 0.2f;
                var forward = Camera(terrain.View, state.Position, state.Heading).Forward;
                var preview = PreviewConstruction(lease, ReadInventory()!, state, camera, new(forward.X, forward.Y, forward.Z), null);
                if (preview is { Ready: true, Command: { } command }) return command with { Input = input };
                reason = preview.Reason;
            }
            throw new InvalidOperationException($"Audio route found no room for a block. {reason}");
        }

        void AimAtBlock()
        {
            using var lease = terrain.TryRead() ?? throw new InvalidOperationException("Audio route lost its terrain.");
            for (var turn = 0; turn < 72; turn++)
                for (_pitch = -1.2f; _pitch < 1.2f; _pitch += 0.1f)
                {
                    _yaw = turn * MathF.Tau / 72;
                    if (CurrentDismantleTarget(terrain, lease, ReadInventory()!.Construction, state) != 0) return;
                }
            throw new InvalidOperationException("Audio route cannot see its block.");
        }
    }
}
