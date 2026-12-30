using System.Diagnostics;
using System.Text.Json;
using Groundwork.Core;
using Groundwork.Persistence;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.LocalEditReusePreviewProof;

namespace WorldsYetUnseen.Client;

/// <summary>A saved player whose next backward step uses up the ordinary Cave budget (Groundwork #329).</summary>
internal static class CaveFallbackFixture
{
    internal const ulong Seed = 42;
    internal const int CommittedSteps = 15;
    // The replay covers two later exhausted steps of the same walk as well.
    internal const int ReplayedSteps = 31;
    internal const double Forward = -1;

    internal static string WorldRoot(string fixture) => Path.Combine(fixture, "test-worlds", "v2");

    internal static bool IsComplete(string fixture) => File.Exists(Path.Combine(fixture, "wyu-planet-playtest.fixture")) &&
        VolumeWorldSlot.List(WorldRoot(fixture)).Length == 1;
}

internal static partial class GameHost
{
    /// <summary>Writes the fixture into a new directory and continues it once in a fresh world. No window is needed.</summary>
    internal static int CreateCaveFallbackFixture(string directory)
    {
        var fixture = Path.GetFullPath(directory);
        if (Directory.Exists(fixture) && Directory.EnumerateFileSystemEntries(fixture).Any())
        {
            Console.Error.WriteLine("The cave fallback fixture needs a new or empty directory.");
            return 2;
        }
        Directory.CreateDirectory(fixture);
        VerifyCaveFallbackCheckpoint(CaveFallbackFixture.WorldRoot(fixture));
        File.WriteAllText(Path.Combine(fixture, "wyu-planet-playtest.fixture"), "");
        Console.WriteLine($"Cave fallback world saved in {fixture}");
        return 0;
    }

    internal static void VerifyCaveFallbackCheckpoint(string root)
    {
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        PlanetWalkState saved;
        using (var slot = VolumeWorldSlot.Create(root, CaveFallbackFixture.Seed, VolumeWorldSlot.WorldProfile.Connected))
            saved = RunEditProofWorld(world => VolumeExploration.SaveCaveFallbackAsync(world, slot, cancel.Token));

        using var continued = VolumeWorldSlot.Open(root, VolumeWorldSlot.List(root).Single(), out var status);
        if (status != VolumeSlotStatus.Loaded || continued?.Checkpoint is not { } checkpoint)
            throw new InvalidOperationException($"The cave fallback world did not continue ({status}).");
        Check(checkpoint.Player == saved, "Save and Continue changed the player before the exhausted step.");
        Check(InventoryCheckpoint.Read(checkpoint, out var items, out var construction, out var landing, out _) ==
            SaveGameValidation.Valid && items is not null && construction is not null, "The cave fallback inventory did not decode.");
        RunEditProofWorld(world => VolumeExploration.ContinueCaveFallbackAsync(world, continued, cancel.Token),
            checkpoint.Tick, world => new CaveInventory(world, items!, landing) { Construction = construction! });
    }
}

internal sealed partial class VolumeExploration
{
    internal static async Task<PlanetWalkState> SaveCaveFallbackAsync(WorldSafetyPorts world, VolumeWorldSlot slot,
        CancellationToken token)
    {
        using var exploration = new VolumeExploration(world, null, null!, null, null, slot, null);
        using var terrain = exploration.CreateTerrain();
        await exploration.PublishCaveFallbackTerrainAsync(terrain, CavePlanet.SurfaceProbe, CavePlanet.Heading, 1, token)
            .ConfigureAwait(false);
        PlanetWalkState state;
        using (var lease = terrain.TryRead() ?? throw new InvalidOperationException("The cave start is unavailable."))
            state = CaveTerrain.TryConfirm(lease, CavePlanet.SurfaceProbe) ?? throw new InvalidOperationException("The cave start was refused.");

        for (var step = 0; step < CaveFallbackFixture.CommittedSteps; step++)
        {
            if (step > 0)
                await exploration.OpenCaveFallbackTickAsync(terrain, token).ConfigureAwait(false);
            var (draft, exhausted, _) = PlanCaveFallbackStep(terrain, state);
            Check(!exhausted, $"Step {step} used up the ordinary budget before the saved position.");
            state = (await exploration.CommitConstructionMotionAsync(terrain, draft, token).ConfigureAwait(false)).State;
        }
        var result = await exploration.SaveAsync(terrain, token).ConfigureAwait(false);
        Check(result.Status == VolumeSlotStatus.Committed && result.Checkpoint?.Player == state,
            $"The cave fallback world was not saved ({result.Status}).");
        return state;
    }

    internal static async Task<int> ContinueCaveFallbackAsync(WorldSafetyPorts world, VolumeWorldSlot slot, CancellationToken token)
    {
        using var exploration = new VolumeExploration(world, null, null!, null, null, slot, null);
        using var terrain = exploration.CreateTerrain();
        var state = slot.Checkpoint!.Player!.Value;
        await exploration.PublishCaveFallbackTerrainAsync(terrain, state.Position, state.Heading,
            slot.Checkpoint.TerrainRevision, token).ConfigureAwait(false);
        return await exploration.ReplayCaveFallbackAsync(terrain, state, "cpu", beginFirst: false, token).ConfigureAwait(false);
    }

    /// <summary>Runs the saved world with the game's own terrain loading, renderer and publication.</summary>
    private async Task RunCaveFallbackProofAsync(VolumeStreamingCoordinator terrain, ProceduralRenderHost renderHost,
        PlanetWalkState state, CancellationToken token)
    {
        Check(Connected && Descriptor.Seed == CaveFallbackFixture.Seed && slot?.Checkpoint?.Player == state,
            "The proof needs the saved cave fallback world.");
        var before = await PresentR1WalkingPoseAsync(terrain, renderHost, state, token).ConfigureAwait(false);
        var exhausted = await ReplayCaveFallbackAsync(terrain, state, Program.CaveFallbackAdapter!, beginFirst: true, token)
            .ConfigureAwait(false);
        var after = await PresentR1WalkingPoseAsync(terrain, renderHost,
            ((VolumeWorldRoot)_ports.Committed.Read().Root).Player!.Value, token).ConfigureAwait(false);
        Check(after > before, "The committed walk was not presented.");
        Console.WriteLine($"PASS: native cave fallback, {exhausted} exhausted steps answered and committed. Performance was not judged.");
    }

    /// <summary>Walks on from the saved player. The first step must exhaust the ordinary sweep, and every step must get an answer.</summary>
    private async Task<int> ReplayCaveFallbackAsync(VolumeStreamingCoordinator terrain, PlanetWalkState state, string adapter,
        bool beginFirst, CancellationToken token)
    {
        var steps = new List<int>();
        var slowest = 0d;
        var start = state;
        for (var step = 0; step < CaveFallbackFixture.ReplayedSteps; step++)
        {
            if (step > 0 || beginFirst)
                await OpenCaveFallbackTickAsync(terrain, token).ConfigureAwait(false);
            Check(_ports.Committed.Read().Root is VolumeWorldRoot { Player: { } player } && player == state,
                "The replayed player is not the published player.");
            Check(step > 0 || ReferenceWalking.TryPrepareExactStep(terrain, state, CaveQueries), "The exact step was not prepared.");
            var (draft, exhausted, milliseconds) = PlanCaveFallbackStep(terrain, state);
            Check(step > 0 || exhausted, "The saved position no longer uses up the ordinary budget.");
            if (exhausted)
            {
                steps.Add(step);
                slowest = Math.Max(slowest, milliseconds);
            }
            state = (await CommitConstructionMotionAsync(terrain, draft, token).ConfigureAwait(false)).State;
        }
        Console.WriteLine("CAVE_FALLBACK_REPLAY " + JsonSerializer.Serialize(new
        {
            adapter, exhaustedSteps = steps, slowestExhaustedStepMs = slowest, start, end = state, terrain = _published,
            limits = CaveQueries,
        }));
        return steps.Count;
    }

    private static (VolumeMovementDraft Draft, bool Exhausted, double Milliseconds) PlanCaveFallbackStep(
        VolumeStreamingCoordinator terrain, PlanetWalkState state)
    {
        var ordinary = terrain.TryPlanMovement(state, CaveFallbackFixture.Forward, 0, VolumeWalkingPolicy.None, out var ordinaryStatus, CaveQueries);
        var started = Stopwatch.GetTimestamp();
        var draft = CaveTerrain.TryPlanMovement(terrain, state, CaveFallbackFixture.Forward, 0, out var status)
            ?? throw new InvalidOperationException($"A cave step got no answer ({status}).");
        var milliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        var exhausted = ordinary is null && ordinaryStatus == VolumeQueryStatus.BudgetExceeded;
        var exact = terrain.TryPlanMovement(state, CaveFallbackFixture.Forward, 0, VolumeWalkingPolicy.ExactSlide, out _, CaveQueries);
        // A stopped ordinary step is replaced only by an exact step that ends on walkable ground.
        var stopped = ordinary?.Result.Status == PlanetWalkStatus.Held && exact?.Result.Grounded == true;
        var expected = exhausted || stopped ? exact : ordinary;
        Check(status == VolumeQueryStatus.Clear && expected?.Result == draft.Result, "The game took a different step than its planner.");
        return (draft, exhausted, milliseconds);
    }

    private async Task OpenCaveFallbackTickAsync(VolumeStreamingCoordinator terrain, CancellationToken token)
    {
        // BeginTick reports only a change from held to open. After an ordinary step movement is already open.
        terrain.BeginTick(await BeginAsync(token).ConfigureAwait(false));
        Check(!terrain.Statistics.MovementHeld, "The cave walk was held at a new tick.");
    }

    private async Task PublishCaveFallbackTerrainAsync(VolumeStreamingCoordinator terrain, PlanetVector position,
        PlanetVector heading, ulong revision, CancellationToken token)
    {
        var selection = SelectTerrain(position, heading);
        Check(terrain.View.Frame.TryRebase(position, out var frame), "The cave fallback frame was refused.");
        var view = terrain.ChangeView(frame, 1);
        Check(terrain.ConfirmMask(view), "The cave fallback mask was refused.");
        Check(terrain.TryStage(VolumeWorkClass.Movement, selection, 0, revision, MeshBytes, Charge(selection), Field,
            out var staged) == VolumeAdmission.Accepted && staged is not null, "The cave fallback terrain was refused.");
        using var work = staged!;
        Check(await ExecuteTerrainAsync(work, token).ConfigureAwait(false), "The cave fallback terrain did not build.");
        await PublishLocalEditCpuWork(terrain, work, view, token).ConfigureAwait(false);
    }
}
