using Groundwork.Core;
using Groundwork.Persistence;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;
using static WorldsYetUnseen.Client.LooseBodyProofHost;

namespace WorldsYetUnseen.Client;

internal static partial class GameHost
{
    /// <summary>Saves in the middle of a dive and at the surface. The continued game must take the same way as the one that went on.</summary>
    internal static void VerifySwimmingContinue()
    {
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        foreach (var seed in new ulong[] { 42, 20261110 })
        {
            var planet = new ReferencePlanet(new Guid("87ac32eb-b206-4aa9-8a58-c066e950e678"), seed, ReferenceWorld.AlpineSummitSea);
            var place = VolumeExploration.FindBeaches(planet).Select(shore => Add(shore.Deep, Scale(Unit(Subtract(shore.Deep, shore.Land)), 40)))
                .First(place => planet.GroundHeight(place) < -6);
            foreach (var dive in new[] { true, false })
            {
                var (save, path) = RunEditProofWorld(world => VolumeExploration.SwimAndSaveAsync(world, planet, place, dive, cancel.Token));
                Check(InventoryCheckpoint.Read(save, out var items, out var construction, out var landing, out _, out var craft, out _, out var waypoints,
                    out var power, out var life) == SaveGameValidation.Valid, "The save in the water cannot be read.");
                var continued = RunEditProofWorld(world => VolumeExploration.ContinueSwimmingAsync(world, planet, save, dive, cancel.Token), save.Tick,
                    id => new CaveInventory(id, items!, landing) { Construction = construction!, Craft = craft, Waypoints = waypoints, Power = power, Life = life, FreeGround = true });
                Check(path.SequenceEqual(continued), "After Continue in the water the same steps lead elsewhere.");
                var depth = planet.Descriptor.RadiusMeters - Length(save.Player!.Value.Position);
                Console.WriteLine(FormattableString.Invariant($"PASS: a save {depth:0.00} m deep in the sea of seed {seed} continues with the same {path.Length} steps."));
            }
        }
    }
}

internal sealed partial class VolumeExploration
{
    internal static async Task<(VolumeCheckpoint Save, PlanetWalkState[] Path)> SwimAndSaveAsync(WorldSafetyPorts world, ReferencePlanet planet, PlanetVector place,
        bool dive, CancellationToken token)
    {
        using var exploration = new VolumeExploration(world, planet, null!, null, null, null, null, freeTestWorld: true);
        using var terrain = exploration.CreateTerrain(restore: false);
        await exploration.PublishScanTerrainAsync(terrain, place, token).ConfigureAwait(false);
        var up = Unit(place);
        var state = new PlanetWalkState(Scale(up, planet.Descriptor.RadiusMeters - ReferenceSwimming.FloatMeters), Unit(new(up.Y, -up.X, 0)), default);
        state = (await exploration.SwimCommittedAsync(terrain, state, 90, dive ? -1 : 0, begun: true, token).ConfigureAwait(false))[^1];
        Check(exploration.IsUnderWater(state.Position) == dive && !exploration._footing && exploration.WaterDepth(state.Position) > 1, "The fixture does not swim.");

        VolumeCheckpoint save;
        using (var cut = await exploration.CaptureCheckpointAsync(terrain, token).ConfigureAwait(false) ?? throw new InvalidOperationException("The water cannot be captured."))
        {
            var lease = cut.Terrain!;
            var overlay = new byte[lease.EditOverlayBytes];
            var committed = (VolumeWorldRoot)cut.Publication.Root;
            var game = (CaveInventory)committed.State!;
            var bytes = new byte[VolumeCheckpoint.MaximumGameBytes];
            var length = InventoryCheckpoint.Write(game.Items, game.Construction, game.Landing, committed.Player, lease.Info.TerrainRevision, exploration._environmentTick,
                game.Craft, [], game.Waypoints, game.Power, game.Life, bytes);
            Check(lease.TryWriteEditOverlay(overlay, out _) && length > 0, "The save in the water does not fit.");
            var (id, lineage) = (Guid.NewGuid(), Guid.NewGuid());
            var read = VolumeCheckpointCodec.Decode(VolumeCheckpointCodec.Encode(new(new(id, 0, Guid.NewGuid()), lineage, planet.Descriptor, cut.Publication.Stamp.Tick,
                lease.Info.TerrainRevision, overlay, bytes.AsSpan(0, length), 1, committed.Player)), id, lineage, planet.Descriptor);
            save = read.Checkpoint ?? throw new InvalidOperationException($"The save in the water cannot be read ({read.Status}).");
            Check(save.Player == state, "The save holds another pose than the swimmer.");
        }
        return (save, await exploration.SwimCommittedAsync(terrain, state, 180, dive ? -.5 : 1, begun: false, token).ConfigureAwait(false));
    }

    internal static async Task<PlanetWalkState[]> ContinueSwimmingAsync(WorldSafetyPorts world, ReferencePlanet planet, VolumeCheckpoint save, bool dive, CancellationToken token)
    {
        using var exploration = new VolumeExploration(world, planet, null!, null, null, null, null, freeTestWorld: true);
        exploration._tick = save.Tick;
        using var terrain = exploration.CreateTerrain(save);
        var state = save.Player!.Value;
        await exploration.PublishScanTerrainAsync(terrain, state.Position, token, save.TerrainRevision).ConfigureAwait(false);
        return await exploration.SwimCommittedAsync(terrain, state, 180, dive ? -.5 : 1, begun: true, token).ConfigureAwait(false);
    }

    /// <param name="begun">Whether the terrain has already begun the tick of the first step.</param>
    private async Task<PlanetWalkState[]> SwimCommittedAsync(VolumeStreamingCoordinator terrain, PlanetWalkState state, int steps, double vertical, bool begun, CancellationToken token)
    {
        var path = new PlanetWalkState[steps];
        for (var step = 0; step < steps; step++)
        {
            if (step > 0 || !begun)
                terrain.BeginTick(await BeginAsync(token).ConfigureAwait(false));
            var draft = PlanWalkingStep(terrain, state, .5, 0, out var status, vertical) ?? throw new InvalidOperationException($"A step in the water has no answer ({status}).");
            var commit = await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false);
            var prepared = terrain.TryPrepareMovement(draft, commit, []) ?? throw new InvalidOperationException("A step in the water was refused.");
            Check(Finish(commit, prepared).Status == BarrierStatus.Committed, "A step in the water was not committed.");
            Drain(terrain);
            path[step] = state = draft.Result.State;
            ObserveSwimming(draft.Result);
        }
        return path;
    }
}
