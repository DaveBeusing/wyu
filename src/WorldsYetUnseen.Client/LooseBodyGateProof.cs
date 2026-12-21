using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

/// <summary>Portable contract of the WP18 frame-gate route: population, schedule, recording and exact playback.</summary>
internal static class LooseBodyGateProof
{
    private const int Ticks = 300;

    internal static void Run()
    {
        ScheduleContract();
        var path = Path.Combine(Path.GetTempPath(), $"wyu-wp18-{Guid.NewGuid():N}.bin");
        try
        {
            var recording = new LooseBodyRecording(Ticks, projectedContact: true);
            Live(recording, verify: false);
            recording.Save(path);
            var loaded = LooseBodyRecording.Load(path, Ticks, projectedContact: true);
            Live(loaded, verify: true);
            Refuses(() => LooseBodyRecording.Load(path, Ticks - 1, projectedContact: true), "Recording with another tick count accepted");
            Refuses(() => LooseBodyRecording.Load(path, Ticks, projectedContact: false), "Recording of another contact path accepted");
            var bytes = File.ReadAllBytes(path);
            bytes[bytes.Length / 2] ^= 1;
            File.WriteAllBytes(path, bytes);
            Refuses(() => LooseBodyRecording.Load(path, Ticks, projectedContact: true), "Damaged recording accepted");
        }
        finally { File.Delete(path); }
        GameTerrain();
        Console.WriteLine("PASS: WP18 gate route holds 128 active and 1024 sleeping rocks and replays them exactly.");
    }

    /// <summary>The scripted route's own planet and first confirmed spawn, which slopes in most places.</summary>
    private static void GameTerrain()
    {
        var planet = new ReferencePlanet(new Guid("d89e4d83-1228-4780-b2c4-1af37f48468e"), 42);
        foreach (var candidate in planet.FindSpawnCandidates())
        {
            using var host = new LooseBodyProofHost(projectedContact: true, planet, candidate);
            if (!planet.TryConfirmSpawn(host.Terrain, candidate, out var spawn)) continue;
            var scene = LooseBodyGateScene.ForPlayer(host.Fleet, host.Terrain, spawn.Foot, new(1, 0, 0));
            scene.SettleAsync(() => ValueTask.FromResult(host.Advance())).AsTask().GetAwaiter().GetResult();
            long held = 0;
            for (int frame = 0; frame < 2 * LooseBodyGateSchedule.RespawnFrames; frame++)
            {
                scene.Queue(frame);
                Check(host.Advance(), "Game terrain gate step");
                scene.Refresh();
                var statistics = host.Fleet.Statistics;
                Check(statistics.Active == LooseBodyGateSchedule.ActiveAfter(frame) && statistics.Sleeping == LooseBodyFleet.MaximumSleeping,
                    $"Game terrain population at frame {frame}: {statistics}");
                held += statistics.HeldBodies;
            }
            Console.WriteLine($"WP18 gate game terrain: {scene.LevelPlaces} level places, {held} held body ticks.");
            return;
        }
        throw new InvalidOperationException("The gate planet has no confirmed spawn.");
    }

    private static void ScheduleContract()
    {
        foreach (int ticks in new[] { 1, Ticks, LooseBodyGate.DefaultTicks })
        {
            var schedule = new LooseBodyGateSchedule(ticks);
            int measured = 0;
            for (int frame = 0; frame < schedule.Frames; frame++)
            {
                if (!LooseBodyGateSchedule.Measured(frame)) continue;
                measured++;
                Check(LooseBodyGateSchedule.ActiveAfter(frame) == LooseBodyFleet.MaximumActive && !LooseBodyGateSchedule.AddsActive(frame),
                    "Measured frame without its full population");
            }
            Check(measured == ticks && LooseBodyGateSchedule.Measured(schedule.Frames - 1), "Measured tick count");
        }
    }

    private static void Live(LooseBodyRecording recording, bool verify)
    {
        using var host = new LooseBodyProofHost(projectedContact: true);
        // The proof planet is small, so only the middle of its flat top is level enough for sleep.
        var scene = new LooseBodyGateScene(host.Fleet, host.Terrain, new(0, 0, 16), new(1, 0, 0), new(0, 1, 0), spacing: 0.15, columns: 10);
        var settling = scene.SettleAsync(() => ValueTask.FromResult(host.Advance())).AsTask();
        Check(settling.IsCompleted, "Gate settling must stay synchronous in the proof");
        settling.GetAwaiter().GetResult();
        Check(host.Fleet.Statistics is { Active: 0, Sleeping: LooseBodyFleet.MaximumSleeping }, "Settled sleepers");
        if (verify) Check(recording.MatchesSleepers(scene.Snapshots.AsSpan(0, scene.Count)), "Sleepers are not reproducible");
        else recording.CaptureSleepers(scene.Snapshots.AsSpan(0, scene.Count));

        var shown = new LooseBodySnapshot[LooseBodyFleet.Capacity];
        if (verify) recording.ShowSleepers(shown);
        bool changed = false;
        for (int frame = 0; frame < recording.Frames; frame++)
        {
            scene.Queue(frame);
            Check(host.Advance(), "Gate step");
            scene.Refresh();
            var statistics = host.Fleet.Statistics;
            if (LooseBodyGateSchedule.Measured(frame))
                Check(statistics is { Active: LooseBodyFleet.MaximumActive, Sleeping: LooseBodyFleet.MaximumSleeping, HeldBodies: 0 },
                    $"Gate population at frame {frame}: {statistics}");
            var bodies = scene.Snapshots.AsSpan(0, scene.Count);
            if (!verify) { recording.CaptureActive(frame, bodies); continue; }
            Check(recording.MatchesActive(frame, bodies), $"Gate trajectory changed at frame {frame}");
            Check(recording.ShowActive(frame, shown) == scene.Count, "Playback population");
            for (int i = 0; i < scene.Count; i++)
                Check(shown[i].Id == bodies[i].Id && shown[i].State.Position == bodies[i].State.Position &&
                    shown[i].State.Orientation == bodies[i].State.Orientation && shown[i].Settings.Radius == bodies[i].Settings.Radius,
                    "Playback shows another rock");
            if (!changed && scene.Count == LooseBodyFleet.Capacity)
            {
                changed = true;
                var moved = bodies[^1];
                bodies[^1] = moved with { State = moved.State with { Position = moved.State.Position with { X = moved.State.Position.X + 1e-9 } } };
                Check(!recording.MatchesActive(frame, bodies), "Changed trajectory accepted");
                bodies[^1] = moved;
            }
        }
    }

    private static void Refuses(Action action, string message)
    {
        try { action(); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException(message);
    }
    private static void Check(bool success, string message) => LooseBodyProofHost.Check(success, message);
}
