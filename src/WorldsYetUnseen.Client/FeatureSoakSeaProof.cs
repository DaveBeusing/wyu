using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;
using static WorldsYetUnseen.Client.LocalEditReusePreviewProof;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    // The world with water: wade, swim, dive until the air ends, dig and save under water and stand in the snow. Digging and
    // flights take most of the time, so each session does them once, at changing places. Every third session
    // ends with a death in the water.
    private sealed partial class FeatureSoak
    {
        private (PlanetVector Deep, PlanetVector Shore)? _beach;
        private (PlanetVector Foot, ulong Tick)? _shower;

        private async Task PlaySeaCycleAsync(int cycle, bool digs, bool stays)
        {
            if (cycle == 1)
            {
                await StandInSnowAsync(!digs).ConfigureAwait(false);
                return;
            }
            var (deep, shore) = _beach ??= FindBeach();
            await RelocateAsync(shore).ConfigureAwait(false);
            await ReachAsync(deep, 1).ConfigureAwait(false);
            // Who walks in stays on the ground until the first stroke up. Then the water carries.
            for (var step = 0; step < 300; step++)
                await SwimAsync(step < 120 ? 1 : 0).ConfigureAwait(false);
            Check(!game._footing && Math.Abs(game.WaterDepth(_player.Position) - ReferenceSwimming.FloatMeters) < 0.1,
                $"The player does not swim but is {game.WaterDepth(_player.Position):F2} m deep.");
            await DiveAsync(untilEmpty: cycle == 0, digs: digs && cycle == 0).ConfigureAwait(false);
            if (stays)
                return;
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
            for (var step = 0; game._breath.Used > 0; step++)
            {
                Check(step < 60 * 60, $"The diver stays {game.WaterDepth(_player.Position):F2} m deep.");
                await SwimAsync(untilEmpty ? game._breath.IsEmpty ? -1 : 0 : 1).ConfigureAwait(false);
            }
            ledger.Swims += untilEmpty ? 1 : 0;
        }

        /// <summary>From the start to a bundle that can lie on the ground of the sea.</summary>
        private async Task DiveToAsync(PlanetVector place)
        {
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

        /// <summary>The shortest way from dry ground to water of some metres around the start of the world.</summary>
        private (PlanetVector Deep, PlanetVector Shore) FindBeach()
        {
            var start = planet!.FindSpawnCandidates().First();
            var up = Unit(start);
            var ahead = planet.StartHeading(start);
            var side = CraftPose.Cross(up, ahead);
            var best = (Meters: double.MaxValue, Deep: default(PlanetVector), Shore: default(PlanetVector));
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
            Check(best.Meters < 100, "The start has no beach.");
            return (best.Deep, best.Shore);
        }

        private (PlanetVector Foot, ulong Tick) FindSnowShower()
        {
            for (var index = 0; index < 4_000; index++)
            {
                var x = 1 - (2 * index + 1) / 4_000d;
                var (sine, cosine) = Math.SinCos(index * 2.399963229728653);
                var side = Math.Sqrt(1 - x * x);
                var place = Scale(new(x, side * cosine, side * sine), planet!.Descriptor.RadiusMeters);
                var foot = Scale(Unit(place), planet.Descriptor.RadiusMeters + planet.GroundHeight(place));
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
