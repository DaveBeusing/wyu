using System.Diagnostics;
using Groundwork.Core;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;
using static WorldsYetUnseen.Client.LocalEditReusePreviewProof;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    // Many holes close together, compared with full builds, and deaths by frost and heat on land.
    private sealed partial class FeatureSoak
    {
        private const ushort TiredHealth = 2_500;
        private (PlanetVector Foot, ulong Tick)? _frost, _heat;

        /// <summary>Digs four holes that touch each other and fills them again, five times around the player.</summary>
        private async Task DigFieldAsync()
        {
            // In the cave world behind the base, so that the way down stays as it is.
            var home = _player.Position;
            if (planet is null)
                await RelocateAsync(Add(home, Scale(LevelHeading(Scale(CavePlanet.Heading, -1), Unit(home)), 18))).ConfigureAwait(false);
            var up = Unit(_player.Position);
            var ahead = LevelHeading(_player.Heading, up);
            var side = CraftPose.Cross(up, ahead);
            for (var round = 0; round < 5; round++)
            {
                List<LatticeCoordinate> holes = [];
                for (var hole = 0; hole < 4; hole++)
                {
                    var (sine, cosine) = Math.SinCos(round * Math.Tau / 5 + hole * 0.3);
                    var way = Add(Scale(ahead, cosine * (6 + hole % 2)), Scale(side, sine * (6 + hole % 2)));
                    var center = game.Descriptor.SampleAt(Add(_player.Position, Subtract(way, Scale(up, 1 + hole * 0.7)))).Vertex;
                    if (await EditAsync(center, VolumeBrushOperation.Remove).ConfigureAwait(false))
                        holes.Add(center);
                }
                for (var hole = holes.Count - 1; hole >= 0; hole--)
                    await EditAsync(holes[hole], VolumeBrushOperation.Add).ConfigureAwait(false);
            }
            await RelocateAsync(home).ConfigureAwait(false);
        }

        /// <summary>Builds the same terrain window again from nothing. Mesh and collision must not differ.</summary>
        private async Task CompareWithFullBuildAsync()
        {
            var (meshes, triangles, hits) = Read();
            var published = game._published;
            var view = terrain.ChangeView(published.View.Frame, published.View.RendererEpoch);
            Check(terrain.ConfirmMask(view), "The mask of a full build was refused.");
            var (work, admission) = await game.AdmitTerrainAsync(terrain, new(VolumeWorkClass.Movement, view, published.TerrainRevision,
                published.TerrainRevision, game._editSelectionForProof!, null), Stopwatch.GetTimestamp(), token).ConfigureAwait(false);
            Check(admission == VolumeAdmission.Accepted && work is not null, $"A full build was not admitted ({admission}).");
            using (var owned = work!)
            {
                Check(await ExecuteTerrainAsync(owned, token).ConfigureAwait(false), "A full build failed.");
                await game.PublishLocalEditCpuWork(terrain, owned, view, token).ConfigureAwait(false);
            }
            await SealOpenTickAsync().ConfigureAwait(false);
            var full = Read();
            Check(meshes.SequenceEqual(full.Meshes) && hits.SequenceEqual(full.Hits), $"Edit {ledger.Edits} at {_player.Position} has other terrain or collision than a full build.");
            for (var mesh = 0; mesh < triangles.Length; mesh++)
                Check(triangles[mesh].AsSpan().SequenceEqual(full.Triangles[mesh]), $"Edit {ledger.Edits} differs from a full build in region {mesh}.");
            ledger.FullBuilds++;

            (LocalEditReuseMesh[] Meshes, VolumeTriangle[][] Triangles, List<VolumeRayHit> Hits) Read()
            {
                using var lease = terrain.TryRead() ?? throw new InvalidOperationException("The terrain cannot be read.");
                var found = new VolumeRayHit[8];
                var up = Unit(_player.Position);
                var ahead = LevelHeading(_player.Heading, up);
                var side = CraftPose.Cross(up, ahead);
                List<VolumeRayHit> all = [];
                for (var x = -10; x <= 10; x += 2)
                for (var y = -10; y <= 10; y += 2)
                {
                    var from = Add(_player.Position, Add(Scale(up, 6), Add(Scale(ahead, x), Scale(side, y))));
                    all.AddRange(found.AsSpan(0, lease.Raycast(from, Add(from, Scale(up, -14)), found).Count));
                }
                var regions = new LocalEditReuseMesh[lease.Meshes.Length];
                var copies = new VolumeTriangle[regions.Length][];
                for (var index = 0; index < regions.Length; index++)
                {
                    var mesh = lease.Meshes[index];
                    (regions[index], copies[index]) = (new(mesh.Origin, mesh.LodMask, mesh.Triangles.Length), mesh.Triangles.ToArray());
                }
                return (regions, copies, all);
            }
        }

        /// <summary>Dies in the frost without the coat and in the heat with it. The cave worlds are never that cold or hot.</summary>
        private async Task PlayClimateAsync()
        {
            if (planet is null)
            {
                for (var step = 0; step < 120; step++)
                    await StandAsync().ConfigureAwait(false);
                Check(World.Life.State.Warmth == 0 && game._airTemperature is > SurvivalOperations.ColdLimit and < SurvivalOperations.HeatLimit - SurvivalOperations.CoatWarmth,
                    $"A cave world has {game._airTemperature} °C.");
                return;
            }
            var home = _player.Position;
            _mouth = null;
            await DieOfClimateAsync(_frost ??= FindClimate(heat: false), heat: false).ConfigureAwait(false);
            await DieOfClimateAsync(_heat ??= FindClimate(heat: true), heat: true).ConfigureAwait(false);
            await RelocateAsync(home).ConfigureAwait(false);
        }

        private async Task DieOfClimateAsync((PlanetVector Foot, ulong Tick) place, bool heat)
        {
            await RelocateAsync(place.Foot).ConfigureAwait(false);
            if (!heat && World.Items.WearsCoat)
                await RequestAsync(InventoryAction.Unequip, slot: World.Items.Equipped.First(static stack => stack.Item == InventoryItem.Coat).Slot).ConfigureAwait(false);
            Check(World.Items.WearsCoat == heat, "The coat is not where it belongs.");
            var clock = game._environmentTick;
            game._environmentTick = place.Tick;
            // A tired player, because the hot hours of a day are short.
            var alive = World;
            Check(await game.CommitStateAsync(terrain, alive, alive with { Life = alive.Life with { State = new(TiredHealth, 0, 0, 0) } }, token).ConfigureAwait(false), "The player cannot tire.");
            var warned = false;
            for (var step = 0; !World.Life.State.IsDead; step++)
            {
                Check(step < 10 * 60 * 60, $"The player survives {(heat ? "the heat" : "the frost")} at {place}: {game.DescribeLife()}");
                alive = World;
                await StandAsync().ConfigureAwait(false);
                Check(World.Life.State.IsDead || World.Life.State.Health >= TiredHealth || World.Life.State.IsExhausted, "Health is lost before the body is exhausted.");
                warned |= World.Life.State is { IsWarned: true, IsExhausted: false };
            }
            Check(warned && World.Life.State.Warmth == (heat ? SurvivalState.WarmthLimit : -SurvivalState.WarmthLimit), $"The wrong cause of death: {game.DescribeLife()}");
            VerifyDeath(alive);
            // The way back ends with the coat on.
            if (!heat)
                ledger.Belongings = FeatureSoakLedger.ReadBelongings(InventoryOperations.Equip(alive.Items, alive.Items.Carried.First(static stack => stack.Item == InventoryItem.Coat).Slot).State);
            game._environmentTick = Math.Max(clock, game._environmentTick);
            ledger.ExtraDeaths++;
            (ledger.Colds, ledger.Heats) = heat ? (ledger.Colds, ledger.Heats + 1) : (ledger.Colds + 1, ledger.Heats);
            await ReturnAsync(direct: true).ConfigureAwait(false);
        }

        /// <summary>A dry place where a tired player dies around midnight or noon.</summary>
        private (PlanetVector Foot, ulong Tick) FindClimate(bool heat)
        {
            // The coldest and the hottest hour lie in the middle of the way to death.
            const ulong Before = 6_000;
            var biomes = new ReferenceBiomes(planet!);
            foreach (var place in Places())
            {
                var up = Unit(place);
                var foot = planet!.HasSea ? OnGround(place) : Scale(up, planet.Descriptor.RadiusMeters + ReferenceTemperature.Depth(planet, Scale(up, planet.Descriptor.RadiusMeters)));
                if (Length(foot) < planet.Descriptor.RadiusMeters + 4)
                    continue;
                var tick = Enumerable.Range(0, 100).Select(static part => ReferenceWeather.InitialTick + Before + (ulong)part * 360).MaxBy(tick => heat ? Sun(up, tick) : -Sun(up, tick));
                if (!Kills(foot, tick - Before))
                    continue;
                if (game.RainEnabled && Enumerable.Range(0, 8).Any(part => ReferenceRain.Strength(game._opticalWeather!, game.Descriptor, foot, tick - Before + (ulong)part * 1_800, 0) > 0))
                    continue;
                return (foot, tick - Before);
            }
            throw new InvalidOperationException($"The planet has no {(heat ? "hot" : "cold")} place.");

            // The same rules as in the game, without rain.
            bool Kills(PlanetVector foot, ulong tick)
            {
                var state = new SurvivalState(TiredHealth, 0, 0, 0);
                for (var second = 0; second < 300 && !state.IsDead; second++, tick += SurvivalState.StepsPerSecond)
                    state = SurvivalOperations.AfterSecond(state, planet!.HasSea ? ReferenceClimate.AirTemperature(planet.Climate!.Evaluate(foot), Sun(Unit(foot), tick), 0)
                        : ReferenceTemperature.Surface(planet, biomes, foot, tick, 0), coat: heat);
                return state.IsDead && state.Warmth > 0 == heat;
            }

            static double Sun(PlanetVector up, ulong tick) => ReferenceWeather.SunDirection(tick) is var sun ? Dot(up, new(sun.X, sun.Y, sun.Z)) : 0;
        }
    }
}
