using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

/// <summary>Portable contract of the WP18 frame-gate route: population, schedule, recording and exact playback.</summary>
internal static class LooseBodyGateProof
{
    private const int Ticks = 300;
    private static readonly LooseBodyGateSchedule Sustained = new(Ticks),
        Wake = new(LooseBodyGateSchedule.WakeCycles * LooseBodyGateSchedule.WakeFrames, LooseBodyGateScenario.Wake),
        Coverage = new(LooseBodyGateSchedule.CoverageFrames - LooseBodyGateSchedule.RespawnGap, LooseBodyGateScenario.Coverage),
        Protected = new(LooseBodyGateSchedule.RespawnFrames - LooseBodyGateSchedule.RespawnGap, LooseBodyGateScenario.Protected, ReferenceMesh: true);

    internal static void Run()
    {
        ScheduleContract();
        MemoryLimit();
        var path = Path.Combine(Path.GetTempPath(), $"wyu-wp18-{Guid.NewGuid():N}.bin");
        try
        {
            var recording = new LooseBodyRecording(Sustained, projectedContact: true);
            Live(recording, verify: false);
            recording.Save(path);
            var loaded = LooseBodyRecording.Load(path, Sustained, projectedContact: true);
            Live(loaded, verify: true);
            Refuses(() => LooseBodyRecording.Load(path, new(Ticks - 1), projectedContact: true), "Recording with another tick count accepted");
            Refuses(() => LooseBodyRecording.Load(path, Sustained, projectedContact: false), "Recording of another contact path accepted");
            var bytes = File.ReadAllBytes(path);
            bytes[bytes.Length / 2] ^= 1;
            File.WriteAllBytes(path, bytes);
            Refuses(() => LooseBodyRecording.Load(path, Sustained, projectedContact: true), "Damaged recording accepted");
        }
        finally { File.Delete(path); }
        GameTerrain();
        TerrainChanges(Wake);
        TerrainChanges(Coverage);
        ReferenceMesh();
        TerrainChanges(Wake with { ReferenceMesh = true });
        TerrainChanges(Coverage with { ReferenceMesh = true });
        TerrainChanges(Protected);
        OriginChanges();
        Console.WriteLine("PASS: WP18 gate route holds 128 active and 1024 sleeping rocks and replays them exactly, also while terrain edits wake 128 of them or 128 lose their coverage, on the game terrain and on the reference collision mesh, within 8 MiB of additional memory.");
    }

    /// <summary>The scripted route's own planet and first confirmed spawn, which slopes in most places.</summary>
    private static (LooseBodyProofHost Host, LooseBodyGateScene Scene, LooseBodyReferenceWall Wall) OpenGameTerrain(LooseBodyGateSchedule schedule)
    {
        var planet = new ReferencePlanet(new Guid("d89e4d83-1228-4780-b2c4-1af37f48468e"), 42);
        foreach (var candidate in planet.FindSpawnCandidates())
        {
            var host = new LooseBodyProofHost(projectedContact: true, planet, candidate, schedule.ReferenceMesh);
            if (planet.TryConfirmSpawn(host.Terrain, candidate, out var spawn))
            {
                LooseBodyReferenceWall wall = default;
                if (schedule.ReferenceMesh)
                {
                    wall = LooseBodyReferenceMesh.Wall(host.Terrain);
                    host.Edit(wall.Minimum, wall.Maximum, VolumeBrushOperation.Add, wall.Material);
                }
                var scene = LooseBodyGateScene.ForPlayer(host.Fleet, host.Terrain, spawn.Foot, new(schedule.Coverage || schedule.ReferenceMesh ? -1 : 1, 0, 0), schedule);
                scene.FindPlaces();
                Settle(host, scene);
                return (host, scene, wall);
            }
            host.Dispose();
        }
        throw new InvalidOperationException("The gate planet has no confirmed spawn.");
    }

    private static void GameTerrain()
    {
        var (host, scene, _) = OpenGameTerrain(Sustained);
        using (host)
        {
            long held = 0;
            for (int frame = 0; frame < 2 * LooseBodyGateSchedule.RespawnFrames; frame++) held += Step(host, scene, frame).HeldBodies;
            Console.WriteLine($"WP18 gate game terrain: {scene.LevelPlaces} level places, {held} held body ticks.");
        }
    }

    /// <summary>The fixed level-of-detail map, the wall and every path: rocks cross the seam both ways and reach the wall.</summary>
    private static void ReferenceMesh()
    {
        var schedule = Sustained with { ReferenceMesh = true };
        var (host, scene, wall) = OpenGameTerrain(schedule);
        using (host)
        {
            Console.WriteLine($"WP18 reference mesh: {LooseBodyReferenceMesh.Verify(host.Terrain)}");
            var paths = new LooseBodyReferencePaths(wall);
            for (int frame = 0; frame < 2 * LooseBodyGateSchedule.RespawnFrames; frame++)
            {
                Step(host, scene, frame);
                paths.Observe(scene.Snapshots.AsSpan(0, scene.Count));
            }
            Console.WriteLine($"WP18 reference paths: {paths}");
            Check(paths is { HeldTicks: 0, ToCoarse: > 0, ToFine: > 0, WallTicks: > 0 }, "Reference rocks must cross the seam both ways and reach the wall without a hold");
        }
    }

    /// <summary>Repeated real edits wake exactly the 128 sleepers in the edited region within four ticks; the other 896 keep
    /// their exact state. A moved terrain window holds exactly the 128 uncovered bodies, 64 of them in free fall, and
    /// releases them when it returns; every covered sleeper is rechecked meanwhile. A second run repeats every pose.</summary>
    private static void TerrainChanges(LooseBodyGateSchedule schedule)
    {
        var recording = new LooseBodyRecording(schedule, projectedContact: true);
        // Repeating every pose is the same code on both terrains, so the reference mesh needs only one run.
        foreach (bool verify in schedule.ReferenceMesh ? new[] { false } : [false, true])
        {
            var (host, scene, _) = OpenGameTerrain(schedule);
            using (host)
            {
                var settled = scene.Snapshots.AsSpan(0, scene.Count).ToArray();
                if (!verify) recording.CaptureSettled(settled);
                else Check(recording.MatchesSettled(settled), "Settled rocks are not reproducible");
                int changes = 0;
                long held = 0;
                for (int frame = 0; frame < recording.Frames; frame++)
                {
                    if (schedule.EditsTerrain(frame))
                    {
                        var (center, operation, material) = scene.Edit(frame);
                        host.Edit(center, operation, material);
                        changes++;
                    }
                    else if (schedule.MovesWindow(frame))
                    {
                        var before = host.WindowMinimum;
                        host.MoveWindow(schedule.WindowAway(frame) ? scene.AwayCenter : scene.HomeCenter);
                        Check(host.WindowMinimum != before, $"The terrain window did not move at frame {frame}");
                        changes++;
                    }
                    held += Step(host, scene, frame).HeldBodies;
                    Check(schedule.Coverage || held == 0, $"Woken rocks held at frame {frame}");
                    var bodies = scene.Snapshots.AsSpan(0, scene.Count);
                    // Status and required revision are part of the value: a distant rock was never even rechecked.
                    if (schedule.Wake)
                        Check(bodies[..schedule.KeptBodies].SequenceEqual(settled.AsSpan(0, schedule.KeptBodies)), $"A distant sleeper changed at frame {frame}");
                    if (verify) Check(recording.Matches(frame, bodies), $"Trajectory changed at frame {frame}");
                    else recording.Capture(frame, bodies);
                }
                if (verify || schedule.ReferenceMesh) Console.WriteLine($"WP18 gate {schedule.Scenario} scenario on the {(schedule.ReferenceMesh ? "reference mesh" : "game terrain")}: {scene.LevelPlaces} safe and {scene.WakeablePlaces} affected level places, {changes} terrain changes, {held} held body ticks.");
            }
        }
    }

    /// <summary>Moving the rendering origin changes nothing: every rock keeps the exact committed state that it has without the
    /// moves, including status, sleep counter and wake debt.</summary>
    private static void OriginChanges()
    {
        var schedule = new LooseBodyGateSchedule(Ticks, LooseBodyGateScenario.Rebase, ReferenceMesh: true);
        var (moved, movedScene, _) = OpenGameTerrain(schedule);
        var (still, stillScene, _) = OpenGameTerrain(schedule with { Scenario = LooseBodyGateScenario.Sustained });
        using (moved) using (still)
        {
            int moves = 0;
            for (int frame = 0; frame < schedule.Frames; frame++)
            {
                if (schedule.MovesOrigin(frame))
                {
                    moved.RebaseInspection(movedScene.Origin(frame));
                    Check(moved.Terrain.View.Frame.Origin != still.Terrain.View.Frame.Origin == schedule.OriginAway(frame), $"Wrong rendering origin at frame {frame}");
                    moves++;
                }
                Step(moved, movedScene, frame);
                Step(still, stillScene, frame);
                Check(movedScene.Snapshots.AsSpan(0, movedScene.Count).SequenceEqual(stillScene.Snapshots.AsSpan(0, stillScene.Count)),
                    $"The rendering origin changed a rock at frame {frame}");
            }
            Console.WriteLine($"WP18 gate Rebase scenario on the reference mesh: {moves} moves of the rendering origin, no rock changed.");
        }
    }

    private static void Settle(LooseBodyProofHost host, LooseBodyGateScene scene)
    {
        var settling = scene.SettleAsync(() => ValueTask.FromResult(host.Advance())).AsTask();
        Check(settling.IsCompleted, "Gate settling must stay synchronous in the proof");
        settling.GetAwaiter().GetResult();
    }

    private static LooseBodyFleetStatistics Step(LooseBodyProofHost host, LooseBodyGateScene scene, int frame)
    {
        scene.Queue(frame);
        Check(host.Advance(), "Gate step");
        scene.Refresh();
        scene.Require(frame);
        return host.Fleet.Statistics;
    }

    private static void ScheduleContract()
    {
        foreach (var scenario in Enum.GetValues<LooseBodyGateScenario>())
        foreach (int ticks in new[] { 1, Ticks, LooseBodyGate.DefaultTicks })
        {
            var schedule = new LooseBodyGateSchedule(ticks, scenario);
            int measured = 0;
            for (int frame = 0; frame < schedule.Frames; frame++)
            {
                if (!schedule.Measured(frame)) continue;
                Check(measured != 0 || !schedule.Wake || schedule.EditsTerrain(frame), "First measured wake tick must follow an edit");
                measured++;
                Check(schedule.BodiesAfter(frame) == schedule.KeptBodies + schedule.RespawnedBodies && !schedule.Adds(frame),
                    "Measured frame without its full population");
            }
            Check(measured == ticks && schedule.Measured(schedule.Frames - 1), "Measured tick count");
        }
    }

    private static void Live(LooseBodyRecording recording, bool verify)
    {
        using var host = new LooseBodyProofHost(projectedContact: true);
        // The proof planet is small, so only the middle of its flat top is level enough for sleep.
        var scene = new LooseBodyGateScene(host.Fleet, host.Terrain, new(0, 0, 16), new(1, 0, 0), new(0, 1, 0), spacing: 0.15, columns: 10, Sustained);
        scene.FindPlaces();
        Settle(host, scene);
        Check(host.Fleet.Statistics is { Active: 0, Sleeping: LooseBodyFleet.MaximumSleeping }, "Settled sleepers");
        if (verify) Check(recording.MatchesSettled(scene.Snapshots.AsSpan(0, scene.Count)), "Sleepers are not reproducible");
        else recording.CaptureSettled(scene.Snapshots.AsSpan(0, scene.Count));

        var shown = new LooseBodySnapshot[LooseBodyFleet.Capacity];
        if (verify) recording.ShowSettled(shown);
        bool changed = false;
        for (int frame = 0; frame < recording.Frames; frame++)
        {
            var statistics = Step(host, scene, frame);
            if (Sustained.Measured(frame)) Check(statistics.HeldBodies == 0, $"Gate rocks held at frame {frame}: {statistics}");
            var bodies = scene.Snapshots.AsSpan(0, scene.Count);
            if (!verify) { recording.Capture(frame, bodies); continue; }
            Check(recording.Matches(frame, bodies), $"Gate trajectory changed at frame {frame}");
            Check(recording.Show(frame, shown) == scene.Count, "Playback population");
            for (int i = 0; i < scene.Count; i++)
                Check(shown[i].Id == bodies[i].Id && shown[i].State.Position == bodies[i].State.Position &&
                    shown[i].State.Orientation == bodies[i].State.Orientation && shown[i].Settings.Radius == bodies[i].Settings.Radius,
                    "Playback shows another rock");
            if (!changed && scene.Count == LooseBodyFleet.Capacity)
            {
                changed = true;
                var moved = bodies[^1];
                bodies[^1] = moved with { State = moved.State with { Position = moved.State.Position with { X = moved.State.Position.X + 1e-9 } } };
                Check(!recording.Matches(frame, bodies), "Changed trajectory accepted");
                bodies[^1] = moved;
            }
        }
    }

    /// <summary>The peak must stay within 8 MiB even if every admitted generation fills its whole mesh payload.</summary>
    private static void MemoryLimit()
    {
        var game = new ReferencePlanet(Guid.NewGuid(), 0);
        var window = VolumeStreamingSelection.Select(game.Descriptor, new(16, ReferencePlanet.RadiusMeters, 16), new(1, 0, 0), supportCells: 8);
        foreach (var selection in new[] { window, LooseBodyReferenceMesh.Select(window) })
        {
            var memory = LooseBodyMemory.OnReferencePlanet(selection, demo: false);
            var demo = LooseBodyMemory.OnReferencePlanet(selection, demo: true);
            Check(demo.FleetBytes == memory.FleetBytes + LooseBodyFleet.BodyContactStorageBytes, "Contacts between rocks are missing from the memory bound");
            Check(memory.PeakBytes <= LooseBodyMemory.LimitBytes, $"Loose rocks can need more than 8 MiB: {memory}");
            Check(demo.PeakBytes <= LooseBodyMemory.LimitBytes, $"The rock demo can need more than 8 MiB: {demo}");
            Console.WriteLine($"WP18 memory bound of the demo: {demo}");
            Console.WriteLine($"WP18 memory bound: {memory}");
        }
        GameHost.VerifyLooseBodyCaveBudget();
    }

    private static void Refuses(Action action, string message)
    {
        try { action(); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException(message);
    }
    private static void Check(bool success, string message) => LooseBodyProofHost.Check(success, message);
}
