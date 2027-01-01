using Groundwork.Core;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;
using static WorldsYetUnseen.Client.LocalEditReusePreviewProof;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    // Deaths where a bundle has little room: in a dug pit, at its wall and its edge, on blocks and in the sea.
    private sealed partial class FeatureSoak
    {
        private PlanetVector? _mouth;

        private enum DeathPlace { Pit, Wall, Edge, Blocks, SeaFloor, Surface }

        /// <summary>Dies at the next places in turn, each time with everything, and takes it all back.</summary>
        private async Task PlayDeathCourseAsync()
        {
            // The base stands higher than the beach, so that pits stay dry. A bed can stand elsewhere.
            var home = game.HasOre ? ledger.Camp : _player.Position;
            var places = planet is { HasSea: true } ? 6 : 4;
            for (var death = 0; death < GameHost.SoakCourse; death++)
            {
                var place = (DeathPlace)(ledger.CourseDeaths++ % places);
                List<LatticeCoordinate> pit = [];
                _mouth = null;
                await GoToDeathAsync(place, home, pit).ConfigureAwait(false);
                var foot = _player.Position;
                if (place is DeathPlace.SeaFloor or DeathPlace.Surface)
                    await DrownAsync(place).ConfigureAwait(false);
                else
                    await DieAsync().ConfigureAwait(false);
                ledger.ExtraDeaths++;
                ledger.Course[(int)place]++;
                Check(place == DeathPlace.Surface || World.Life.FindBundle(World.Items) is { } bundle && Length(Subtract(bundle.Position, foot)) < 4,
                    $"No bundle lies at the {place} {foot}.");
                await ReturnAsync(direct: true).ConfigureAwait(false);
                await RelocateAsync(home).ConfigureAwait(false);
                // The stone of the pit goes back into it.
                for (var index = pit.Count - 1; index >= 0; index--)
                    if (IsClear(pit[index]))
                        await FillAsync(pit[index]).ConfigureAwait(false);
            }
        }

        private async Task GoToDeathAsync(DeathPlace place, PlanetVector home, List<LatticeCoordinate> pit)
        {
            switch (place)
            {
                case DeathPlace.Blocks:
                    await ClimbBlockAsync().ConfigureAwait(false);
                    return;
                case DeathPlace.SeaFloor or DeathPlace.Surface:
                    var (deep, shore) = _beach ??= FindBeach();
                    if (Length(Subtract(_player.Position, shore)) > 50)
                        await RelocateAsync(shore).ConfigureAwait(false);
                    await ReachAsync(deep, 1).ConfigureAwait(false);
                    return;
            }
            // Another direction each time, away from the place where the player rests. In the cave world the way down stays free.
            var up = Unit(home);
            var back = LevelHeading(planet is null ? Scale(CavePlanet.Heading, -1) : planet.StartHeading(home), up);
            var (sine, cosine) = Math.SinCos(planet is null ? ledger.CourseDeaths % 5 * 0.5 - 1 : ledger.CourseDeaths * 2.4);
            var spot = Add(home, Scale(Add(Scale(back, cosine), Scale(CraftPose.Cross(up, back), sine)), 11));
            await RelocateAsync(planet is null ? spot : OnGround(spot)).ConfigureAwait(false);
            _mouth = _player.Position;
            var depth = 2 + ledger.CourseDeaths % 3;
            for (var dig = 0; dig < depth; dig++)
            {
                // Below the sea or a lake the pit fills with water, which takes the speed of a fall.
                if (planet is { HasSea: true } && game.WaterDepth(_player.Position) > -2.5)
                    break;
                var center = game.Descriptor.SampleAt(Add(_player.Position, Scale(Unit(_player.Position), -1))).Vertex;
                if (!await EditAsync(center, VolumeBrushOperation.Remove).ConfigureAwait(false))
                    break;
                pit.Add(center);
                for (var step = 0; step < 60; step++)
                    await StandAsync().ConfigureAwait(false);
            }
            // Against the wall, or up its side as far as the feet hold.
            for (var step = 0; step < (place == DeathPlace.Pit ? 0 : place == DeathPlace.Wall ? 60 : 200); step++)
                await WalkAsync(cosine, sine).ConfigureAwait(false);
        }

        private async Task ClimbBlockAsync()
        {
            if (World.Construction.Blocks.IsEmpty)
                await PlaceAsync(ConstructionBlockType.FuelGenerator, -6).ConfigureAwait(false);
            var block = World.Construction.Blocks[ledger.Course[(int)DeathPlace.Blocks] % World.Construction.Blocks.Length];
            var anchor = World.Construction.Anchors.First(anchor => anchor.Id == block.AnchorId);
            Check(block.TryGetGridBounds(out var bounds), "A block has no bounds.");
            var box = bounds.Box(anchor.Frame);
            var top = Add(box.Center, Scale(Unit(box.Center), 1.2));
            await RelocateAsync(top).ConfigureAwait(false);
            for (var step = 0; step < 90; step++)
                await StandAsync().ConfigureAwait(false);
        }

        /// <summary>The end of a long dive: the air is gone, and little health is left.</summary>
        private async Task DrownAsync(DeathPlace place)
        {
            for (var step = 0; place == DeathPlace.SeaFloor ? step == 0 || !game._footing : step < 90; step++)
            {
                Check(step < 60 * 60, "The diver does not reach the ground.");
                await SwimAsync(place == DeathPlace.SeaFloor ? -1 : step < 60 ? 1 : 0).ConfigureAwait(false);
            }
            var alive = World;
            Check(await game.CommitStateAsync(terrain, alive, alive with { Life = alive.Life with { State = new(100, 0, 0, 0) } }, token).ConfigureAwait(false), "The diver cannot tire.");
            game._breath = new(BreathState.Capacity);
            alive = World;
            for (var step = 0; !World.Life.State.IsDead; step++)
            {
                Check(step < 60 * 60, $"The diver survives: {game.DescribeLife()}");
                alive = World;
                await SwimAsync(-1).ConfigureAwait(false);
            }
            VerifyDeath(alive, keeps: World.Life.FindBundle(World.Items) is null);
        }

        /// <summary>Goes to a bundle, through the mouth of its pit, until the inventory reaches it.</summary>
        private async Task FetchAsync(InventoryContainer bundle, bool relocate = true)
        {
            if (relocate)
                await RelocateAsync(_mouth ?? bundle.Position).ConfigureAwait(false);
            Check(game.BuriedHold(game.Descriptor.SampleAt(Add(bundle.Position, Scale(Unit(bundle.Position), 0.3))).Vertex) is not null,
                $"The ground could bury the bundle at {bundle.Position}.");
            await OpenRoofAsync().ConfigureAwait(false);
            for (var step = 0; !InReach(); step++)
            {
                Check(step < 30 * 60, $"The bundle at {bundle.Position} is out of reach from {_player.Position}.");
                // A ledge or the wall can hold the player, so the direction turns until the way down is found.
                var turn = step / 120 * (Math.PI / 4);
                await (_mouth is { } mouth ? WalkToAsync(step % 120 < 60 ? mouth : bundle.Position, turn) :
                    step % 600 < 400 ? SwimAsync(-1) : WalkToAsync(bundle.Position)).ConfigureAwait(false);
            }

            bool InReach()
            {
                using var lease = terrain.TryRead() ?? throw new InvalidOperationException("The terrain cannot be read.");
                return CanAccessInventory(lease, _player.Position, bundle, World.Construction.Blocks.IsEmpty ? null : game.Collision(World.Construction));
            }
        }
    }
}
