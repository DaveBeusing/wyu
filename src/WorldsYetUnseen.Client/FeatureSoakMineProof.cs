using Groundwork.Core;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;
using static WorldsYetUnseen.Client.LocalEditReusePreviewProof;

namespace WorldsYetUnseen.Client;

/// <summary>A place where the player mined, and what the scanner counted from there afterwards.</summary>
internal sealed record MinedPlace(PlanetVector Foot, LatticeCoordinate[] Centers, int Ore, int Coal);

internal sealed partial class VolumeExploration
{
    // The base of the world with water: mine in the deposits around the start, smelt, make things, and find every mined cell
    // empty after loading. One death of four happens in the mine, and a second one before the player is back there.
    private sealed partial class FeatureSoak
    {
        private const int HolesPerVisit = 5;

        private async Task PlayMineCycleAsync(int cycle)
        {
            if (cycle == 0)
            {
                if (ledger.Lost is not null)
                    await FetchLostAsync().ConfigureAwait(false);
                if (ledger.Mines.Count > 0)
                    await RecheckMineAsync().ConfigureAwait(false);
                await MineDepositAsync(CavePlanet.Coal).ConfigureAwait(false);
                await GoToCampAsync().ConfigureAwait(false);
                await UseBaseAsync().ConfigureAwait(false);
                await MineDepositAsync(CavePlanet.Ore).ConfigureAwait(false);
            }
            await GoToCampAsync().ConfigureAwait(false);
            await UseBaseAsync().ConfigureAwait(false);
        }

        private async Task GoToCampAsync()
        {
            await RelocateAsync(ledger.Camp).ConfigureAwait(false);
            await ReachAsync(ledger.Camp).ConfigureAwait(false);
        }

        /// <summary>Goes to a deposit near the base, digs down to it and mines what is in sight.</summary>
        private async Task MineDepositAsync(ushort material)
        {
            var deposit = NextDeposit(material);
            ledger.Visits[deposit] = ledger.Visits.GetValueOrDefault(deposit) + 1;
            var way = new PlanetVector(deposit.X, deposit.Y, deposit.Z);
            var top = OnGround(way);
            var middle = Subtract(top, Scale(way, deposit.DepthCells));
            await RelocateAsync(top).ConfigureAwait(false);

            List<LatticeCoordinate> holes = [], pit = [];
            for (var dig = 0; dig < 16 && holes.Count < HolesPerVisit; dig++)
            {
                var (ore, coal, stone) = (ledger.Ore, ledger.Coal, ledger.Stone);
                var before = Scan(_player.Position, OreScanner.ModuleReachMeters);
                if (FindDeposit() is not { } center)
                {
                    // Down to the deposit, then to the next cell that the scanner names.
                    var next = Subtract(Nearest(deposit.Material) ?? middle, _player.Position);
                    if (Length(next) < 0.5)
                        break;
                    center = game.Descriptor.SampleAt(Add(_player.Position, Length(next) < 3 ? next : Scale(Unit(next), 1.5))).Vertex;
                }
                var stand = _player.Position;
                if (!await EditAsync(center, VolumeBrushOperation.Remove).ConfigureAwait(false))
                    break;
                pit.Add(center);
                // The scanner reads the changed ground. It must miss exactly the cells that are in the bag.
                var after = Scan(stand, OreScanner.ModuleReachMeters);
                Check(before.Ore - after.Ore == ledger.Ore - ore && before.Coal - after.Coal == ledger.Coal - coal,
                    $"A hole at {center} gave {ledger.Ore - ore} ore and {ledger.Coal - coal} coal, but the scanner went from {before} to {after}.");
                if (ledger.Ore + ledger.Coal > ore + coal)
                    holes.Add(center);
                else if (ledger.Stone == stone)
                    break;
                for (var step = 0; step < 45; step++)
                    await StandAsync().ConfigureAwait(false);
            }
            var foot = _player.Position;
            await LeavePitAsync(foot).ConfigureAwait(false);
            // Most of the stone goes back into the pit. The next visit digs through it and finds nothing in it.
            for (var index = pit.Count - 1; index >= 0 && World.Items.Count(InventoryItem.Stone) > 90; index--)
                if (IsClear(pit[index]))
                    await EditAsync(pit[index], VolumeBrushOperation.Add).ConfigureAwait(false);
            if (holes.Count > 0)
                Remember(new(foot, [.. holes], 0, 0));
        }

        // The ground never closes around the player.
        private bool IsClear(LatticeCoordinate center) => Length(Subtract(_player.Position, new(center.X, center.Y, center.Z))) >= 4;

        private Task LeavePitAsync(PlanetVector pit) =>
            RelocateAsync(OnGround(Add(pit, Scale(CraftPose.Cross(Unit(pit), planet!.StartHeading(pit)), 9))));

        private PlanetVector OnGround(PlanetVector place) =>
            Scale(Unit(place), planet!.Descriptor.RadiusMeters + planet.GroundHeight(Scale(Unit(place), planet.Descriptor.RadiusMeters)));

        private PlanetDeposit NextDeposit(ushort wanted)
        {
            Span<PlanetDeposit> found = stackalloc PlanetDeposit[32];
            PlanetDeposit? best = null;
            foreach (ref readonly var deposit in found[..planet!.FindDeposits(ledger.Camp, 1_000, found)])
                if (deposit.Material == wanted && CanStandAbove(deposit) && (best is not { } other || Rank(deposit).CompareTo(Rank(other)) < 0))
                    best = deposit;
            return best ?? throw new InvalidOperationException($"The start has no deposit of material {wanted}.");

            // No way leads over the walls of the high mountains.
            bool CanStandAbove(in PlanetDeposit deposit)
            {
                if (!planet.HasHighMountains)
                    return true;
                var top = OnGround(new(deposit.X, deposit.Y, deposit.Z));
                var up = Unit(top);
                var ahead = planet.StartHeading(top);
                var side = CraftPose.Cross(up, ahead);
                return new[] { Scale(ahead, 6), Scale(ahead, -6), Scale(side, 6), Scale(side, -6) }
                    .All(way => Math.Abs(Length(OnGround(Add(top, way))) - Length(top)) < 3);
            }

            // Every deposit gets a second visit before the next one is opened.
            (int, double) Rank(PlanetDeposit deposit) => (ledger.Visits.GetValueOrDefault(deposit) switch { 1 => 0, 0 => 1, var visits => visits },
                Length(Subtract(ledger.Camp, OnGround(new(deposit.X, deposit.Y, deposit.Z)))));
        }

        private void Remember(MinedPlace place)
        {
            var (ore, coal) = Scan(place.Foot, OreScanner.ReachMeters);
            ledger.Mines.Add(place with { Ore = ore, Coal = coal });
            // Holes of several visits lie close together and share their cells.
            for (var index = 0; index < ledger.Mines.Count - 1; index++)
                if (ledger.Mines[index] is var other && Length(Subtract(other.Foot, place.Foot)) < 25)
                {
                    (ore, coal) = Scan(other.Foot, OreScanner.ReachMeters);
                    ledger.Mines[index] = other with { Ore = ore, Coal = coal };
                }
        }

        private (int Ore, int Coal) Scan(PlanetVector foot, double reach)
        {
            using var lease = terrain.TryRead() ?? throw new InvalidOperationException("The terrain cannot be read.");
            Check(InventoryOrePreview.TryScan(lease, game.Field, foot, reach, out var ore, out var coal), "The ground around a deposit is not loaded.");
            return (ore.Cells, coal.Cells);
        }

        private PlanetVector? Nearest(ushort material)
        {
            using var lease = terrain.TryRead() ?? throw new InvalidOperationException("The terrain cannot be read.");
            Check(InventoryOrePreview.TryScan(lease, game.Field, _player.Position, OreScanner.ModuleReachMeters, out var ore, out var coal), "The ground around a deposit is not loaded.");
            return material == CavePlanet.Ore ? ore.Nearest : coal.Nearest;
        }

        /// <summary>The first hole of the last mine and one older mine: still mined out, also after filling and digging again.</summary>
        private async Task RecheckMineAsync()
        {
            foreach (var index in new[] { ledger.Mines.Count - 1, ledger.Rechecks % ledger.Mines.Count }.Distinct().OrderDescending().ToArray())
            {
                var place = ledger.Mines[index];
                await LeavePitAsync(place.Foot).ConfigureAwait(false);
                Check(Scan(place.Foot, OreScanner.ReachMeters) == (place.Ore, place.Coal),
                    $"The mine at {place.Foot} held {place.Ore} ore and {place.Coal} coal, but {Scan(place.Foot, OreScanner.ReachMeters)} after loading.");
                foreach (var center in place.Centers)
                    CheckEmpty(center);
                ledger.Rechecks++;
                foreach (var center in place.Centers)
                {
                    if (!IsClear(center) || !await EditAsync(center, VolumeBrushOperation.Add).ConfigureAwait(false))
                        continue;
                    CheckEmpty(center);
                    var (ore, coal) = (ledger.Ore, ledger.Coal);
                    Check(await EditAsync(center, VolumeBrushOperation.Remove).ConfigureAwait(false) && (ledger.Ore, ledger.Coal) == (ore, coal),
                        $"The filled hole at {center} gave {ledger.Ore - ore} ore and {ledger.Coal - coal} coal again.");
                    ledger.Refills++;
                    break;
                }
                // Fill takes the place of ore beside the hole, so the count can be lower now.
                ledger.Mines.RemoveAt(index);
                Remember(place);
            }

            void CheckEmpty(LatticeCoordinate center)
            {
                using var lease = terrain.TryRead() ?? throw new InvalidOperationException("The terrain cannot be read.");
                Check(InventoryOrePreview.TryCount(lease, game.Field, center, out var deposits) && deposits.IsEmpty, $"The hole at {center} holds {deposits} again.");
            }
        }

        // ---- A death in the mine, and another one on the way back

        /// <summary>Dies in the mine with everything, then again with a few things, so that the game forgets the first bundle.</summary>
        private async Task LoseBundleAsync()
        {
            await MineDepositAsync(CavePlanet.Coal).ConfigureAwait(false);
            await DieAsync().ConfigureAwait(false);
            ledger.ExtraDeaths++;
            var bundle = World.Life.FindBundle(World.Items)!;
            await WakeAsync().ConfigureAwait(false);
            Check(await game.ReviveAsync(terrain, token).ConfigureAwait(false), "The player did not recover.");
            await GoToCampAsync().ConfigureAwait(false);
            var chest = World.Items.Containers.First(static owner => owner.Kind == InventoryContainerKind.Chest && !owner.Stacks.IsEmpty);
            await RequestAsync(InventoryAction.Transfer, chest.Id, slot: chest.Stacks[0].Slot).ConfigureAwait(false);
            ledger.Lost = (bundle.Id, FeatureSoakLedger.List(bundle.Stacks));
        }

        private async Task FetchLostAsync()
        {
            var (id, contents) = ledger.Lost!.Value;
            var bundle = World.Items.Containers.FirstOrDefault(owner => owner.Id == id) ?? throw new InvalidOperationException("The forgotten bundle is gone.");
            Check(World.Life.Bundle != id && FeatureSoakLedger.List(bundle.Stacks) == contents, $"The forgotten bundle held {contents}, but now {FeatureSoakLedger.List(bundle.Stacks)}.");
            await RelocateAsync(bundle.Position).ConfigureAwait(false);
            await CollectAsync(bundle).ConfigureAwait(false);
            Check(World.Items.Containers.All(owner => owner.Id != id), "The forgotten bundle did not give everything back.");
            ledger.Lost = null;
            ledger.Recovered++;
        }
    }
}
