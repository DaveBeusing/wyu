using Groundwork.Core;
using Groundwork.Persistence;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.LocalEditReusePreviewProof;

namespace WorldsYetUnseen.Client;

internal static partial class GameHost
{
    internal static void VerifyBiomeContinue(string fixtureRoot)
    {
        const ulong seed = 42;
        var root = Path.Combine(fixtureRoot, "biome-continue", "v2");
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        VolumeCheckpoint saved;
        PlanetDescriptor planet;
        Guid id;
        ReferenceBiomeBlend[] biomes;
        VolumeRayHit[] hits;
        using (var slot = VolumeWorldSlot.Create(root, seed, VolumeWorldSlot.WorldProfile.Reference))
        {
            id = VolumeWorldSlot.List(root).Single();
            planet = slot.Planet!.Descriptor;
            biomes = SampleBiomes(slot.Planet);
            (saved, hits) = RunEditProofWorld(world => VolumeExploration.ProveBiomeCheckpoint(world, slot, cancel.Token));
        }

        using var continued = VolumeWorldSlot.Open(root, id, out var status);
        if (status != VolumeSlotStatus.Loaded || continued?.Planet is not { } restored || continued.Checkpoint is not { } checkpoint)
            throw new InvalidOperationException($"Biome Continue could not reopen the committed Far Horizon save ({status}).");
        Check(restored.Descriptor == planet && checkpoint.Planet == planet && restored.Descriptor.Seed == seed,
            "Continue changed the world, seed or generator recipe identity.");
        Check(biomes.SequenceEqual(SampleBiomes(restored)), "Continue changed canonical biome IDs or weights.");
        Check(checkpoint.Operation == saved.Operation && checkpoint.Tick == saved.Tick &&
            checkpoint.TerrainRevision == saved.TerrainRevision && checkpoint.Player == saved.Player &&
            checkpoint.Overlay.SequenceEqual(saved.Overlay), "Continue changed the committed checkpoint, pose or edit overlay.");
        var (_, restoredHits) = RunEditProofWorld(
            world => VolumeExploration.ProveBiomeCheckpoint(world, continued, cancel.Token), checkpoint.Tick);
        Check(hits.SequenceEqual(restoredHits), "Continue changed the local terrain hit or material.");

        static ReferenceBiomeBlend[] SampleBiomes(ReferencePlanet planet)
        {
            var recipe = new ReferenceBiomes(planet);
            var radius = planet.Descriptor.RadiusMeters;
            return [recipe.Evaluate(new(16, radius, 16)), recipe.Evaluate(new(radius, 0, 0)),
                recipe.Evaluate(new(-radius, 0, 0)), recipe.Evaluate(new(0, 0, radius)),
                recipe.Evaluate(new(0, 0, -radius))];
        }
    }
}

internal sealed partial class VolumeExploration
{
    internal static async Task<(VolumeCheckpoint Checkpoint, VolumeRayHit[] Hits)> ProveBiomeCheckpoint(
        WorldSafetyPorts world, VolumeWorldSlot slot, CancellationToken token)
    {
        var planet = slot.Planet ?? throw new InvalidOperationException("Biome proof needs Far Horizon.");
        using var exploration = new VolumeExploration(world, planet, null!, null, null, slot, null);
        using var terrain = exploration.CreateTerrain();
        var candidate = planet.FindSpawnCandidates().First();
        var selection = exploration.SelectTerrain(candidate, East);
        Check(terrain.View.Frame.TryRebase(candidate, out var frame), "Biome checkpoint frame refused.");
        var view = terrain.ChangeView(frame, 1);
        Check(terrain.ConfirmMask(view), "Biome checkpoint mask refused.");
        var revision = slot.Checkpoint?.TerrainRevision ?? 1;
        Check(terrain.TryStage(VolumeWorkClass.Movement, selection, 0, revision, exploration.MeshBytes,
            exploration.Charge(selection), planet.Field, out var staged) == VolumeAdmission.Accepted && staged is not null,
            "Biome checkpoint terrain refused.");
        BarrierStamp begin;
        using (var work = staged!)
        {
            Check(await exploration.ExecuteTerrainAsync(work, token).ConfigureAwait(false), "Biome checkpoint terrain did not build.");
            begin = await exploration.PublishLocalEditCpuWork(terrain, work, view, token).ConfigureAwait(false);
        }

        if (slot.Checkpoint is { } existing)
        {
            Check(world.Publication.Committed.Read().Root is VolumeWorldRoot { Player: { } actor } && actor == existing.Player,
                "Continued Core world did not publish the saved player pose.");
            exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
            return (existing, Probe());
        }

        Check(planet.TryConfirmSpawn(terrain, candidate, out var spawn), "Biome checkpoint spawn could not be confirmed.");
        var player = new PlanetWalkState(spawn.Foot, East, default);
        var movement = terrain.TryPlanMovement(player, 0, 0, out var movementStatus)
            ?? throw new InvalidOperationException($"Biome checkpoint could not commit a standing player ({movementStatus}, tick {begin.Tick}).");
        var commit = await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false);
        var prepared = terrain.TryPrepareMovement(movement, commit, [])
            ?? throw new InvalidOperationException("Biome checkpoint player publication refused.");
        Check(exploration.Finish(commit, prepared).Status == BarrierStatus.Committed, "Biome checkpoint player did not commit.");
        var hits = Probe();
        var result = await exploration.SaveAsync(terrain, token).ConfigureAwait(false);
        if (result.Status != VolumeSlotStatus.Committed || result.Checkpoint is not { Player: not null } saved)
            throw new InvalidOperationException($"Biome Save did not commit a checkpoint ({result.Status}).");
        return (saved, hits);

        VolumeRayHit[] Probe()
        {
            using var lease = terrain.TryRead() ?? throw new InvalidOperationException("Biome checkpoint collision read refused.");
            var hits = new VolumeRayHit[8];
            var ray = lease.Raycast(candidate with { Y = candidate.Y + 4 }, candidate with { Y = candidate.Y - 4 }, hits);
            Check(ray.Status == VolumeQueryStatus.Contact && ray.Count > 0, "Biome checkpoint surface probe missed.");
            return hits[..ray.Count];
        }
    }
}
