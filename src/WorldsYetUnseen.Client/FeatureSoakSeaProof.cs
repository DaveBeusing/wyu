using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;
using static WorldsYetUnseen.Client.LocalEditReusePreviewProof;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    // The world with water: wade, swim, dive until the air ends, dig and save under water and stand in the snow. Digging and
    // flights take most of the time, so each session does them once, at changing places. The sessions end in
    // turn with a death without air, by a fall, in the frost and in cold water far from any ground.
    private sealed partial class FeatureSoak
    {
        private (PlanetVector Deep, PlanetVector Shore)? _beach;
        private (PlanetVector Foot, ulong Tick)? _shower;
        private PlanetVector? _warmDepth, _coldDepth;

        private async Task PlaySeaCycleAsync(int cycle, bool digs)
        {
            if (cycle == 1)
            {
                await StandInSnowAsync(!digs).ConfigureAwait(false);
                return;
            }
            var (deep, shore) = _beach ??= FindBeach();
            // After the snow the player is there already.
            if (Length(Subtract(_player.Position, shore)) > 50)
                await RelocateAsync(shore).ConfigureAwait(false);
            await ReachAsync(deep, 1).ConfigureAwait(false);
            // Who walks in stays on the ground until the first stroke up. Then the water carries.
            for (var step = 0; step < 300; step++)
                await SwimAsync(step < 120 ? 1 : 0).ConfigureAwait(false);
            Check(!game._footing && Math.Abs(game.WaterDepth(_player.Position) - ReferenceSwimming.FloatMeters) < 0.1,
                $"The player does not swim but is {game.WaterDepth(_player.Position):F2} m deep.");
            await DiveAsync(untilEmpty: cycle == 0, digs: digs && cycle == 0).ConfigureAwait(false);
            // The way out needs no other input than the direction.
            await ReachAsync(shore, 1).ConfigureAwait(false);
            for (var step = 0; step < 60; step++)
                await StandAsync().ConfigureAwait(false);
            Check(game.WaterDepth(_player.Position) < 0 && game._footing, $"The player is stuck {game.WaterDepth(_player.Position):F2} m deep.");
        }

        /// <summary>Down to the ground for some work, with a save below the surface. One dive of a session lasts until the air ends.</summary>
        private async Task DiveAsync(bool untilEmpty, bool digs)
        {
            var touched = false;
            for (var step = 0; untilEmpty ? !game._breath.IsEmpty : step < 600; step++)
            {
                Check(step < 70 * 60, "The air does not end.");
                await SwimAsync(-1).ConfigureAwait(false);
                touched |= game._footing;
                if (step != 500)
                    continue;
                if (digs)
                    await DigAsync().ConfigureAwait(false);
                await SaveAsync().ConfigureAwait(false);
            }
            Check(touched && game.IsUnderWater(_player.Position), "The diver does not reach the ground.");
            var health = World.Life.State.Health;
            for (var step = 0; game._breath.Used > 0; step++)
            {
                Check(step < 60 * 60, $"The diver stays {game.WaterDepth(_player.Position):F2} m deep.");
                await SwimAsync(untilEmpty ? game._breath.IsEmpty ? -1 : 0 : 1).ConfigureAwait(false);
            }
            // A dive in shallow water costs health without air, but not the life.
            Check(!World.Life.State.IsDead && World.Life.State.Health < health == untilEmpty, $"The end of the air left {World.Life.State.Health} of {health} health.");
            ledger.Swims += untilEmpty ? 1 : 0;
        }

        private Task LeaveSnowAsync() => RelocateAsync((_beach ??= FindBeach()).Shore);

        /// <summary>Death without air on the way up from a deep place, in the frost on land, or in cold water.</summary>
        private async Task DieInNatureAsync(int kind)
        {
            await RelocateAsync(kind switch
            {
                0 => _warmDepth ??= FindDeepSea(14, ReferenceSwimming.WarmestWater),
                2 => (_shower ??= FindSnowShower()).Foot,
                _ => _coldDepth ??= FindDeepSea(ReferenceSwimming.ColdestWater, 4)
            }).ConfigureAwait(false);
            await StandAsync().ConfigureAwait(false);
            var alive = World;
            for (var step = 0; !World.Life.State.IsDead; step++)
            {
                Check(step < 30 * 60 * 60, $"The player survives: {game.DescribeLife()}");
                alive = World;
                await (kind switch
                {
                    0 => SwimAsync(-1),
                    2 => StandAsync(),
                    _ => WalkAsync(1, 0)
                }).ConfigureAwait(false);
            }
            Check(game._breath.IsEmpty == (kind == 0) && World.Life.State.IsExhausted != (kind == 0), $"The wrong cause of death: {game.DescribeLife()}");
            VerifyDeath(alive, keeps: kind == 3);
            ledger.Drowned += kind == 0 ? 1 : 0;
            ledger.Frozen += kind == 0 ? 0 : 1;
            ledger.Kept += kind == 3 ? 1 : 0;
        }

        /// <summary>From the start to a bundle that can lie on the ground of the sea.</summary>
        private async Task DiveToAsync(PlanetVector place)
        {
            if (Length(Subtract(place, (_beach ??= FindBeach()).Shore)) > 200)
            {
                await RelocateAsync(place).ConfigureAwait(false);
                return;
            }
            await RelocateAsync((_beach ??= FindBeach()).Shore).ConfigureAwait(false);
            await ReachAsync(place, 0.5).ConfigureAwait(false);
            for (var step = 0; Length(Subtract(_player.Position, place)) > 1; step++)
            {
                Check(step < 60 * 60, $"The bundle at {place} is out of reach of a diver at {_player.Position}.");
                await SwimAsync(-1).ConfigureAwait(false);
            }
        }

        private Task SwimAsync(double vertical) => StepAsync(() => game.PlanWalkingStep(terrain, _player, 0, 0, out _, vertical));

        private async Task StandInSnowAsync(bool digs)
        {
            var (foot, tick) = _shower ??= FindSnowShower();
            await RelocateAsync(foot).ConfigureAwait(false);
            var clock = game._environmentTick;
            game._environmentTick = tick;
            for (var step = 0; step < 240; step++)
                await WalkAsync(Math.Cos(step / 40d), Math.Sin(step / 40d)).ConfigureAwait(false);
            Check(game is { _rainSnow: 1, _rainFall: > 0.4f, _rainLevel: 0 }, $"No silent snow falls: share {game._rainSnow}, strength {game._rainFall}, sound {game._rainLevel}.");
            game._environmentTick = Math.Max(clock, game._environmentTick);
            ledger.Showers++;
            if (digs)
                await DigAsync().ConfigureAwait(false);
        }

        /// <summary>A short way from dry ground to water of some metres: around the start of the world, or else on the first
        /// mild coast that has one. The start can lie high or behind a wide flat beach.</summary>
        private (PlanetVector Deep, PlanetVector Shore) FindBeach()
        {
            foreach (var place in planet!.FindSpawnCandidates().Take(1).Concat(Places().Where(IsMildCoast)))
                if (FindShortestBeach(place) is { Meters: < 60 } beach)
                    return (beach.Deep, beach.Shore);
            throw new InvalidOperationException("The planet has no beach.");

            // The player rests here for minutes, also at night.
            bool IsMildCoast(PlanetVector place) => planet.GroundHeight(place) is > 0.3 and < 10 && planet.Climate!.Evaluate(place).Temperature is > 14 and < 24;
        }

        private (int Meters, PlanetVector Deep, PlanetVector Shore) FindShortestBeach(PlanetVector start)
        {
            var up = Unit(start);
            var ahead = planet!.StartHeading(start);
            var side = CraftPose.Cross(up, ahead);
            var best = (Meters: int.MaxValue, Deep: default(PlanetVector), Shore: default(PlanetVector));
            for (var direction = 0; direction < 32; direction++)
            {
                var (sine, cosine) = Math.SinCos(direction * Math.Tau / 32);
                (int Meters, PlanetVector Foot)? shore = null;
                for (var meters = 0; meters < 600; meters++)
                {
                    var place = Scale(Unit(Add(start, Add(Scale(ahead, cosine * meters), Scale(side, sine * meters)))), planet.Descriptor.RadiusMeters);
                    var height = planet.GroundHeight(place);
                    if (height > 0.3)
                        shore = (meters, Scale(Unit(place), planet.Descriptor.RadiusMeters + height));
                    if (height > -3 || shore is not { } beach)
                        continue;
                    if (meters - beach.Meters < best.Meters)
                        best = (meters - beach.Meters, place, beach.Foot);
                    break;
                }
            }
            return best;
        }

        /// <summary>The ground of a sea with this temperature, so deep that nobody without air comes up from it alive.</summary>
        private PlanetVector FindDeepSea(double coldest, double warmest)
        {
            foreach (var place in Places())
                if (planet!.GroundHeight(place) is var height and < -45 and > -60 &&
                    ReferenceSwimming.WaterTemperature(planet.Climate!.Evaluate(place).Temperature) is var water && water >= coldest && water <= warmest)
                    return Scale(Unit(place), planet.Descriptor.RadiusMeters + height);
            throw new InvalidOperationException("The planet has no deep sea of this temperature.");
        }

        private IEnumerable<PlanetVector> Places()
        {
            for (var index = 0; index < 4_000; index++)
            {
                var x = 1 - (2 * index + 1) / 4_000d;
                var (sine, cosine) = Math.SinCos(index * 2.399963229728653);
                var side = Math.Sqrt(1 - x * x);
                yield return Scale(new(x, side * cosine, side * sine), planet!.Descriptor.RadiusMeters);
            }
        }

        private (PlanetVector Foot, ulong Tick) FindSnowShower()
        {
            foreach (var place in Places())
            {
                var foot = Scale(Unit(place), planet!.Descriptor.RadiusMeters + planet.GroundHeight(place));
                if (Length(foot) < planet.Descriptor.RadiusMeters + 6 || !ReferenceSnowfall.Covers(planet, foot))
                    continue;
                for (var tick = ReferenceWeather.InitialTick; tick < 36_000; tick += 300)
                    if (ReferenceRain.Strength(game._opticalWeather!, game.Descriptor, foot, tick, 0) is var strength and > .6f &&
                        ReferenceSnowfall.Share(planet, foot, tick, strength) == 1)
                        return (foot, tick);
            }
            throw new InvalidOperationException("The planet has no snow shower.");
        }
    }
}
