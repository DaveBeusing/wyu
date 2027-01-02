using Groundwork.Persistence;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;
using static WorldsYetUnseen.Client.LocalEditReusePreviewProof;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    // Beds: two to choose from, a death after loading, and one that is dismantled, buried, closed in, undermined or flooded.
    private sealed partial class FeatureSoak
    {
        private const int BedStone = 20;

        private enum BedPlay { Dismantled, Buried, ClosedIn, Undermined, Flooded }

        private async Task PlayBedAsync()
        {
            var home = _player.Position;
            _mouth = null;
            // The bed of the last session was the way back until now.
            if (World.Life.FindBed(World.Construction) is { } old)
            {
                await RelocateAsync(Center(old.Id)).ConfigureAwait(false);
                await DismantleAsync(old.Id).ConfigureAwait(false);
                await RelocateAsync(home).ConfigureAwait(false);
            }
            var play = (BedPlay)(ledger.Beds++ % 4);
            if (play == BedPlay.Undermined && planet is { HasSea: true })
                play = BedPlay.Flooded;
            List<LatticeCoordinate> quarry = [];
            var site = Beside(home, 13, ledger.Beds * 2.4);
            await TakeFromChestsAsync(InventoryItem.Stone, 2 * BedStone).ConfigureAwait(false);
            await RelocateAsync(site).ConfigureAwait(false);
            _mouth = _player.Position;
            await QuarryAsync(2 * BedStone, quarry).ConfigureAwait(false);
            _mouth = null;
            var first = await PlaceBedAsync().ConfigureAwait(false);
            var second = first == 0 ? 0 : await PlaceBedAsync().ConfigureAwait(false);
            if (second == 0)
                ledger.BedsLeftOut++;
            else
            {
                // The last one counts until the player uses the other one.
                await ChooseAsync(first).ConfigureAwait(false);
                await ReopenAtBedAsync().ConfigureAwait(false);
                await DieAndWakeAsync(atBed: true).ConfigureAwait(false);
                await DismantleAsync(second).ConfigureAwait(false);
                Check(World.Life.Bed == first, "Another bed changed the choice.");
                await PlayAsync(play, home, first).ConfigureAwait(false);
            }
            ledger.Verify(World);
            await RelocateAsync(home).ConfigureAwait(false);
            foreach (var hole in Enumerable.Reverse(quarry))
                await FillAsync(hole).ConfigureAwait(false);

            // The next deaths, the end of the session and the next one have a bed in most sessions.
            if (play != BedPlay.Dismantled && World.Life.FindBed(World.Construction) is null)
            {
                await TakeFromChestsAsync(InventoryItem.Stone, BedStone).ConfigureAwait(false);
                if (World.Items.Count(InventoryItem.Stone) >= BedStone)
                {
                    await RelocateAsync(Beside(home, 6, ledger.Beds * 2.4)).ConfigureAwait(false);
                    await PlaceBedAsync().ConfigureAwait(false);
                    await RelocateAsync(home).ConfigureAwait(false);
                }
            }
        }

        private async Task PlayAsync(BedPlay play, PlanetVector home, uint bed)
        {
            List<LatticeCoordinate> pit = [];
            switch (play)
            {
                case BedPlay.Dismantled:
                    await DismantleAsync(bed).ConfigureAwait(false);
                    await DieAndWakeAsync(atBed: false).ConfigureAwait(false);
                    break;
                case BedPlay.Undermined:
                    // The bed stays in the air, and the ground beside it is gone.
                    var under = game.Descriptor.SampleAt(Subtract(Center(bed), Scale(Unit(Center(bed)), 3))).Vertex;
                    await RelocateAsync(Beside(Center(bed), 7, ledger.Beds)).ConfigureAwait(false);
                    if (!await EditAsync(under, VolumeBrushOperation.Remove).ConfigureAwait(false))
                        goto default;
                    await DieAndWakeAsync(atBed: true).ConfigureAwait(false);
                    await RelocateAsync(Center(bed)).ConfigureAwait(false);
                    await DismantleAsync(bed).ConfigureAwait(false);
                    await RelocateAsync(Beside(home, 3, 0)).ConfigureAwait(false);
                    await FillAsync(under).ConfigureAwait(false);
                    break;
                case BedPlay.Flooded:
                    await DismantleAsync(bed).ConfigureAwait(false);
                    var (deep, shore) = _beach ??= FindBeach();
                    await RelocateAsync(shore).ConfigureAwait(false);
                    await ReachAsync(deep, 1).ConfigureAwait(false);
                    for (var step = 0; !game._footing; step++)
                    {
                        Check(step < 60 * 20, "The diver does not reach the ground.");
                        await SwimAsync(-1).ConfigureAwait(false);
                    }
                    var floor = _player.Position;
                    bed = await PlaceBedAsync().ConfigureAwait(false);
                    if (bed == 0)
                        goto default;
                    await RelocateAsync(shore).ConfigureAwait(false);
                    await DieAndWakeAsync(atBed: false).ConfigureAwait(false);
                    await RelocateAsync(floor).ConfigureAwait(false);
                    for (var step = 0; step < 240; step++)
                        await SwimAsync(-1).ConfigureAwait(false);
                    await DismantleAsync(bed).ConfigureAwait(false);
                    break;
                case BedPlay.Buried or BedPlay.ClosedIn:
                    await DismantleAsync(bed).ConfigureAwait(false);
                    await DigRoomAsync(home, pit, play == BedPlay.Buried ? 3 : 4).ConfigureAwait(false);
                    await WidenAsync().ConfigureAwait(false);
                    bed = pit.Count < 3 ? 0 : await PlaceBedAsync().ConfigureAwait(false);
                    if (bed == 0)
                        goto default;
                    await (play == BedPlay.Buried ? BuryAsync() : CloseInAsync()).ConfigureAwait(false);
                    // In a deep pit the places around the start of a world can lead to the surface. The ones at a bed stay beside it.
                    await RelocateAsync(game.FindBedPlaces(World).Concat(ReturnPlaces(Center(bed)))).ConfigureAwait(false);
                    await DismantleAsync(bed).ConfigureAwait(false);
                    break;
                default:
                    ledger.BedsLeftOut++;
                    if (pit.Count > 0)
                        await LeaveRoomAsync(home, pit).ConfigureAwait(false);
                    return;
            }
            ledger.BedPlays[(int)play]++;
            if (pit.Count > 0)
                await LeaveRoomAsync(home, pit).ConfigureAwait(false);

            // A bed is longer than one hole is wide.
            async Task WidenAsync()
            {
                var up = Unit(_player.Position);
                var ahead = LevelHeading(_player.Heading, up);
                for (var side = -1; side <= 1; side += 2)
                    if (game.Descriptor.SampleAt(Add(_player.Position, Add(Scale(up, 1), Scale(ahead, 1.5 * side)))).Vertex is var center &&
                        await EditAsync(center, VolumeBrushOperation.Remove).ConfigureAwait(false))
                        pit.Add(center);
                for (var step = 0; step < 60; step++)
                    await StandAsync().ConfigureAwait(false);
            }

            // Ground as low over the bed as the game allows, filled from outside.
            async Task BuryAsync()
            {
                var up = Unit(Center(bed));
                await RelocateAsync(Beside(_mouth!.Value, 7, ledger.Beds)).ConfigureAwait(false);
                LatticeCoordinate? cover = null;
                for (var height = 2.2; cover is null && height < 4; height += 0.25)
                    if (game.Descriptor.SampleAt(Add(Center(bed), Scale(up, height))).Vertex is var center && game.BuriedHold(center) is null)
                        cover = center;
                Check(cover is not null, "No ground fits above the bed.");
                await FillAsync(cover!.Value).ConfigureAwait(false);
                // A place with plenty of room over ground must be taken. A tight one is up to the engine.
                var free = HasPlaceAtBed();
                var mouth = _mouth;
                _mouth = null;
                await DieAndWakeAsync(atBed: free ? true : null).ConfigureAwait(false);
                _mouth = mouth;
                await RelocateAsync(Beside(mouth.Value, 7, ledger.Beds)).ConfigureAwait(false);
                foreach (var center in pit.Append(cover.Value))
                    if (game.BuriedHold(center) is null)
                        await EditAsync(center, VolumeBrushOperation.Remove).ConfigureAwait(false);
            }

            bool HasPlaceAtBed()
            {
                using var lease = terrain.TryRead() ?? throw new InvalidOperationException("The terrain cannot be read.");
                return game.FindBedPlaces(World).Any(place => HasRoom(place, 0.6) && HasFloor(lease, place));
            }

            // The player sinks by up to one metre and cannot stand on steep ground.
            static bool HasFloor(VolumeStreamingLease lease, PlanetVector place)
            {
                Span<VolumeRayHit> hits = stackalloc VolumeRayHit[1];
                var up = Unit(place);
                return lease.Raycast(Add(place, Scale(up, 0.5)), Add(place, Scale(up, -0.9)), hits).Count > 0 && Dot(hits[0].Normal, up) > 0.8;
            }

            // A room without another way in: the player dies and wakes in it.
            async Task CloseInAsync()
            {
                if (game.BuriedHold(pit[0]) is null && IsClear(pit[0]))
                    Check(await EditAsync(pit[0], VolumeBrushOperation.Add).ConfigureAwait(false), "The room with the bed stays open.");
                var mouth = _mouth;
                _mouth = null;
                // A deep room can be too narrow or too steep to stand beside the bed. The player then wakes at the start.
                await DieAndWakeAsync(atBed: HasPlaceAtBed() ? true : null, relocate: false).ConfigureAwait(false);
                _mouth = mouth;
                await EditAsync(pit[0], VolumeBrushOperation.Remove).ConfigureAwait(false);
            }
        }

        private PlanetVector Beside(PlanetVector place, double meters, double turn)
        {
            var up = Unit(place);
            // In the cave world the way down stays free.
            var ahead = LevelHeading(planet is null ? Scale(CavePlanet.Heading, -1) : planet.StartHeading(place), up);
            var (sine, cosine) = Math.SinCos(planet is null ? turn % 2 - 1 : turn);
            var spot = Add(place, Scale(Add(Scale(ahead, cosine), Scale(CraftPose.Cross(up, ahead), sine)), meters));
            return planet is null ? spot : OnGround(spot);
        }

        private PlanetVector Center(uint id)
        {
            Check(BaseOperations.TryGetCenter(World.Construction, id, out var center), "A block is gone.");
            return center;
        }

        private async Task<uint> PlaceBedAsync()
        {
            var bed = await InstallAsync(ConstructionBlockType.Bed).ConfigureAwait(false);
            Check(bed == 0 || World.Life.Bed == bed, "A new bed does not count.");
            return bed;
        }

        private async Task ChooseAsync(uint bed)
        {
            for (var way = 0; !TryLook(bed); way++)
            {
                Check(way < 8, $"The player at {_player.Position} cannot see bed {bed}.");
                for (var step = 0; step < 60; step++)
                    await WalkAsync(Math.Cos(way * Math.PI / 4), Math.Sin(way * Math.PI / 4)).ConfigureAwait(false);
            }
            var before = World;
            Check(before.Life.Bed != bed && await game.HandlePowerAsync(terrain, _player, Press(_keys[GameKey.UseDevice]), token).ConfigureAwait(false) &&
                World == before with { Life = before.Life with { Bed = bed } }, $"Bed {bed} was not chosen, or more changed: {game.CurrentNotice}");
        }

        /// <summary>Dies with everything and fetches it. Null leaves open where the player wakes.</summary>
        private async Task DieAndWakeAsync(bool? atBed, bool relocate = true)
        {
            var bed = World.Life.Bed;
            var (wakes, refusals) = (ledger.BedWakes, ledger.BedRefusals);
            await DieAsync().ConfigureAwait(false);
            ledger.ExtraDeaths++;
            await ReturnAsync(direct: true, relocate).ConfigureAwait(false);
            Check(atBed is null || ledger.BedWakes > wakes == atBed, $"The player woke {(ledger.BedWakes > wakes ? "at the bed" : "at the start")}: {World.Life}");
            Check(ledger.BedWakes + ledger.BedRefusals <= wakes + refusals + 1 && World.Life.Bed == bed, "The way back changed the bed.");
        }

        /// <summary>The way back of the game, with its attempts: to the bed, and to the start when no place is there.</summary>
        private async Task WakeAsync()
        {
            var bed = World.Life.FindBed(World.Construction);
            for (var attempt = 0; ; attempt++)
            {
                Check(attempt < 2 * ReturnAttempts, "The way back does not end.");
                var (places, toBed) = game.NextReturn();
                Check(places is not null, "The world has no start.");
                await game.DropWalkTerrainAsync().ConfigureAwait(false);
                await game.OpenMovementAsync(terrain, token).ConfigureAwait(false);
                var (stand, status) = await game.TryReturnForProofAsync(terrain, _player, places!, token).ConfigureAwait(false);
                if (stand is null)
                {
                    Check(toBed && game.RetryReturn(toBed, status), $"The start has no place ({status}).");
                    continue;
                }
                _player = stand.Value;
                await game.OpenMovementAsync(terrain, token).ConfigureAwait(false);
                await LoadAsync(VolumeWorkClass.Movement, terrain.View.Frame, terrain.View.RendererEpoch, _player.Position).ConfigureAwait(false);
                if (toBed)
                {
                    var center = Center(bed!.Value.Id);
                    var up = Unit(center);
                    var way = Subtract(_player.Position, center);
                    Check(Length(Subtract(way, Scale(up, Dot(way, up)))) < 1.7 && Math.Abs(Dot(way, up)) < 1.7, $"The player wakes at {_player.Position}, away from the bed at {center}.");
                    Check(planet is null || game.WaterDepth(_player.Position) <= 0, "The player wakes in water.");
                    Check(HasRoom(_player.Position, 0.25), $"The player wakes in the ground or in a block at {_player.Position}.");
                    ledger.BedWakes++;
                }
                else
                {
                    Check(Length(Subtract(_player.Position, game.FindHome()!.Value)) < 14, "The player does not wake at the start.");
                    ledger.BedRefusals += bed is null ? 0 : 1;
                }
                return;
            }
        }

        /// <summary>Whether rays from the middle of a standing body go this far without the ground or a block.</summary>
        private bool HasRoom(PlanetVector foot, double meters)
        {
            using var lease = terrain.TryRead() ?? throw new InvalidOperationException("The terrain cannot be read.");
            var blocks = World.Construction.Blocks.IsEmpty ? null : game.Collision(World.Construction);
            Span<VolumeRayHit> hits = stackalloc VolumeRayHit[2];
            var up = Unit(foot);
            foreach (var height in new[] { 0.5, 0.9, 1.3 })
                for (var ray = 0; ray < 60; ray++)
                {
                    var x = 1 - (2 * ray + 1) / 60d;
                    var (sine, cosine) = Math.SinCos(ray * 2.399963229728653);
                    var side = Math.Sqrt(1 - x * x);
                    PlanetVector way = new(x, side * cosine, side * sine);
                    var from = Add(foot, Scale(up, height));
                    if (lease.Raycast(from, Add(from, Scale(way, meters)), hits).Count > 0 || blocks?.Raycast(from, way, meters) is not null)
                        return false;
                }
            return true;
        }

        /// <summary>Saves beside the bed. A second game opens the save, and the player dies and wakes in it.</summary>
        private async Task ReopenAtBedAsync()
        {
            await StandAsync().ConfigureAwait(false);
            var saved = await SaveAsync().ConfigureAwait(false);
            // A world with files is opened again between the sessions.
            if (slot is not null)
                return;
            var look = new FeatureSoakLedger { Start = ledger.Start, Camp = ledger.Camp };
            var (count, devices) = (FeatureSoakLedger.Count(World), World.Power.Devices);
            GameHost.ReopenSoak(GameHost.SoakProfile(planet),
                saved, look, token);
            Check(look.Found == (count, string.Join('|', devices)) && look.BedWakes == 1, $"A death after loading left {look.Found}, but the world has {(count, string.Join('|', devices))}.");
            ledger.BedsReopened++;
        }

        internal async Task<VolumeCheckpoint> LookAtBedAsync(VolumeCheckpoint saved)
        {
            game.ApplyAudioSettings(game.AudioSettings with { Keys = _keys });
            await OpenAsync(saved).ConfigureAwait(false);
            await DieAndWakeAsync(atBed: true).ConfigureAwait(false);
            ledger.Found = (FeatureSoakLedger.Count(World), string.Join('|', World.Power.Devices));
            return await SaveAsync().ConfigureAwait(false);
        }
    }
}
