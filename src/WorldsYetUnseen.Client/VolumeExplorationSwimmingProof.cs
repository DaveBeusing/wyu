using Groundwork.Core;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;
using static WorldsYetUnseen.Client.LooseBodyProofHost;

namespace WorldsYetUnseen.Client;

internal static partial class GameHost
{
    internal static void VerifySwimming()
    {
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        foreach (var seed in new ulong[] { 42, 20261110 })
            foreach (var lake in new[] { false, true })
                foreach (var landing in new[] { false, true })
                    Console.WriteLine("PASS: " + RunEditProofWorld(world => VolumeExploration.VerifySwimmingAsync(world, seed, lake, landing, cancel.Token)));
    }
}

internal sealed partial class VolumeExploration
{
    /// <summary>On real terrain: a fall into the sea or a mountain lake, a dive to the ground and the end of the air, or the way out over the beach.
    /// Each takes one window.</summary>
    internal static async Task<string> VerifySwimmingAsync(WorldSafetyPorts world, ulong seed, bool lake, bool landing, CancellationToken token)
    {
        var planet = new ReferencePlanet(new Guid("87ac32eb-b206-4aa9-8a58-c066e950e678"), seed, ReferenceWorld.AlpineSummitSea);
        using var exploration = new VolumeExploration(world, planet, null!, null, null, null, null, freeTestWorld: true);
        using var terrain = exploration.CreateTerrain(restore: false);
        var (level, name) = (0d, "the sea");
        var (deep, shore, distance) = lake ? FindLakeShore(landing ? 1.45 : 6) : FindBeach(landing ? 1.45 : 2.6);
        Check(planet.WaterLevel(deep) == level, "The swimmer starts in other water.");
        // The window reaches about sixty metres. On the way out it lies ahead, because flat beaches are long.
        var ahead = Scale(Unit(Subtract(shore, deep)), Math.Min(40, distance / 2));
        _ = await exploration.PublishScanTerrainAsync(terrain, landing ? Add(deep, ahead) : deep, token).ConfigureAwait(false);
        var floor = level - planet.GroundHeight(deep);
        var up = Unit(deep);
        var heading = Unit(Subtract(shore, Scale(up, Dot(shore, up))));

        // Out of the air into the water, without input.
        var state = new PlanetWalkState(Scale(up, planet.Descriptor.RadiusMeters + level + 3), heading, default);
        var endpoint = exploration.Camera(terrain.View, state.Position, state.Heading, (ReferenceWeather.InitialTick, 1));
        var successor = exploration.Camera(terrain.View, state.Position, state.Heading, (ReferenceWeather.InitialTick + 1, 0));
        Check(endpoint.Water is not null && endpoint.Water == successor.Water,
            "Water rejected the interpolation endpoint or changed across its canonical successor.");
        exploration.ApplyAudioSettings(exploration.AudioSettings with { Sea = false });
        Check(exploration.Camera(terrain.View, state.Position, state.Heading, (ReferenceWeather.InitialTick, 1)).Water is null && exploration.WaterDepth(state.Position) < 0 &&
            exploration.WaterDepth(Scale(up, planet.Descriptor.RadiusMeters + level - 1)) > .9, "The setting does not hide the water, or it drains it.");
        exploration.ApplyAudioSettings(exploration.AudioSettings with { Sea = true });
        exploration._footing = false;
        string? reason = null;
        var deepest = 0d;
        for (var step = 0; step < 600; step++)
        {
            Move(0, 0);
            deepest = Math.Max(deepest, exploration.WaterDepth(state.Position));
        }
        var rest = exploration.WaterDepth(state.Position);
        Check(Math.Abs(rest - ReferenceSwimming.FloatMeters) < .02 && deepest > ReferenceSwimming.FloatMeters && exploration._breath.Used == 0,
            $"The swimmer rests {rest:0.00} m deep after {deepest:0.00} m.");
        if (!landing)
        {
            VerifyLife();
            VerifyPicturesAndContinue();
            VerifyBuilding();
        }

        var steps = 0;
        if (landing)
        {
            // Forward alone leads out of the water.
            for (; exploration.WaterDepth(state.Position) > -.05 || !exploration._footing; steps++)
            {
                Move(1, 0);
                Check(steps < 60 * 60, $"The swimmer is stuck {exploration.WaterDepth(state.Position):0.00} m deep.");
            }
            exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
            return FormattableString.Invariant($"swimming in {name} on Summit Sea seed {seed}: out of the water over a beach {distance:0} m away in {steps / 60d:0} s.");
        }

        // Down to the ground, until the air ends. Then the body rises against the input.
        var touched = false;
        while (!exploration._breath.IsEmpty)
        {
            Move(0, -1);
            touched |= exploration._footing;
            Check(++steps < 70 * 60, "The air does not end.");
        }
        Check(touched && Math.Abs(exploration.WaterDepth(state.Position) - floor) < .4, $"The dive ends at {exploration.WaterDepth(state.Position):0.0} m of {floor:0.0} m.");
        for (steps = 0; exploration.IsUnderWater(state.Position); steps++)
        {
            Move(0, -1);
            Check(steps < 20 * 60, "The diver without air stays below.");
        }
        while (exploration._breath.Used > 0)
            Move(0, 0);

        exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
        return FormattableString.Invariant(
            $"swimming in {name} on Summit Sea seed {seed}: rests {rest:0.00} m deep, dives to {floor:0.0} m and rises when the air ends.");

        void Move(double forward, double vertical)
        {
            var draft = exploration.PlanWalkingStep(terrain, state, forward, 0, out var status, vertical);
            Check(draft is not null, $"A step in the water has no answer ({status}) at {exploration.WaterDepth(state.Position):0.00} m.");
            state = draft!.Result.State;
            exploration.ObserveSwimming(draft.Result);
        }

        // A slow computer draws one picture for a step, a fast one several. A continued game knows neither footing nor used air.
        void VerifyPicturesAndContinue()
        {
            var (begin, footing, breath) = (state, exploration._footing, exploration._breath);
            PlanetWalkState[] Play(int pictures, int restart)
            {
                (state, exploration._footing, exploration._breath) = (begin, footing, breath);
                var path = new PlanetWalkState[360];
                for (var step = 0; step < path.Length; step++)
                {
                    if (step == restart)
                        (exploration._footing, exploration._breath) = (false, default);
                    // Dive, swim ahead below the surface and rise.
                    Move(step is > 60 and < 300 ? 1 : 0, step < 90 ? -1 : step < 240 ? 0 : 1);
                    path[step] = state;
                    for (var picture = 0; picture < pictures; picture++)
                        _ = exploration.Camera(terrain.View, state.Position, state.Heading, (ReferenceWeather.InitialTick + (ulong)step, (picture + 1d) / pictures));
                }
                return path;
            }
            var path = Play(0, -1);
            Check(path.SequenceEqual(Play(1, -1)) && path.SequenceEqual(Play(4, -1)), "The number of pictures changed the way through the water.");
            Check(path.Any(pose => exploration.IsUnderWater(pose.Position)), "The swimmer did not dive.");
            foreach (var restart in new[] { 45, 150, 270 })
                Check(path.SequenceEqual(Play(0, restart)), $"After a restart in step {restart} the swimmer takes another way.");
            (state, exploration._footing, exploration._breath) = (begin, footing, breath);
        }

        void VerifyBuilding()
        {
            var inventory = exploration.ReadInventory()!;
            var items = InventoryOperations.Acquire(inventory.Items, [new(InventoryItem.Ore, 8), new(InventoryItem.Stone, 8)]).State;
            foreach (var tool in new ushort[] { 1, 2, 3 })
                items = InventoryOperations.Equip(items, tool).State;
            inventory = inventory with { Items = items };
            var diver = state with { Position = Scale(up, planet.Descriptor.RadiusMeters + level - 2) };
            // Away from the shore, where the ground falls.
            Check(ConstructionAnchor.TryCreate(Add(diver.Position, Scale(heading, -2.5)), out var anchor), "The water has no grid.");
            using var lease = terrain.TryRead() ?? throw new InvalidOperationException("The ground below the water cannot be read.");
            BaseChange? Plan(PlanetVector body) => PlanConstruction(lease, inventory, diver with { Position = body },
                new(exploration._buildSession, 1, inventory, exploration._published, new(anchor, 0, 0, 0, ConstructionBlockType.Cube, 0), 0, false), out reason);
            var built = Plan(diver.Position);
            Check(built?.Status == ConstructionStatus.Applied && reason is null, $"A diver cannot build: {built?.Status} {reason}");
            Check(Plan(anchor.Position) is null && reason is not null, "A diver gets no reason for a refused block.");
        }

        void VerifyLife()
        {
            var health = exploration.ReadInventory()!.Life.State.Health;
            var fast = state with { Velocity = Scale(up, -60) };
            var draft = exploration.PlanWalkingStep(terrain, fast, 0, 0, out var status);
            Check(draft is not null && !draft.Result.Grounded, $"The water drag fixture hit ground ({status}).");
            var life = exploration.PlanLife(terrain, fast, draft!.Result, falling: true);
            Check((life?.Life.State.Health ?? health) == health && exploration._fallDamage == 0,
                "Water drag caused fall damage without an impact.");

            var submerged = state with { Position = Scale(up, planet.Descriptor.RadiusMeters + level - 2) };
            var movement = new PlanetWalkResult(submerged, PlanetWalkStatus.Moved, false);
            exploration._lifeSteps = 59;
            exploration._breath = new(BreathState.Capacity - 1);
            life = exploration.PlanLife(terrain, submerged, movement, falling: true);
            Check(life is not null && life.Life.State.Health == health - 500 && life.Life.State.RestSeconds == SurvivalState.RecoveryDelaySeconds,
                "A second without air did not apply the existing health rules.");
            Check(exploration._breath.Used == BreathState.Capacity - 1,
                "Planning an unpublished step consumed air.");

            exploration._breath = default;
            var air = exploration.ReadAirTemperature(terrain, state.Position);
            var sun = ReferenceWeather.SunDirection(exploration._environmentTick);
            var climate = planet.Climate!.Evaluate(state.Position);
            var expected = ReferenceTemperature.AtDepth(ReferenceClimate.AirTemperature(climate,
                Dot(state.Position, new(sun.X, sun.Y, sun.Z)) / Length(state.Position), 0), ReferenceTemperature.Depth(planet, state.Position));
            Check(Math.Abs(air - expected) < 1e-8, "Survival reads another climate than the snow and water.");
            exploration._lifeSteps = 59;
            life = exploration.PlanLife(terrain, state, new(state, PlanetWalkStatus.Moved, false), falling: false);
            var felt = ReferenceSwimming.Felt(air, ReferenceSwimming.WaterTemperature(climate.Temperature), rest);
            var cold = SurvivalOperations.AfterSecond(exploration.ReadInventory()!.Life.State, felt, false);
            Check((life?.Life.State.Warmth ?? 0) == cold.Warmth, "The water temperature did not reach body warmth.");
            exploration._lifeSteps = 0;
        }

        // The highest lake around the first start, from its bank inwards.
        (PlanetVector Deep, PlanetVector Shore, double Distance) FindLakeShore(double water)
        {
            Span<PlanetLake> lakes = new PlanetLake[64];
            lakes = lakes[..planet.FindLakes(planet.FindSpawnCandidates().First(), 12_000, lakes)];
            Check(lakes.Length > 16, "The start has no lakes around it.");
            var best = lakes[0];
            foreach (var other in lakes)
                best = other.LevelCells > best.LevelCells ? other : best;
            (level, name) = (best.LevelCells, FormattableString.Invariant($"a lake {best.LevelCells:0} m high"));
            var axis = new PlanetVector(best.X, best.Y, best.Z);
            var middle = Scale(axis, planet.Descriptor.RadiusMeters);
            // A player looks for the gentlest side as well. Mountains rise straight out of the water on others.
            var east = Unit(new(axis.Y, -axis.X, 0));
            var north = new PlanetVector(axis.Y * east.Z - axis.Z * east.Y, axis.Z * east.X - axis.X * east.Z, axis.X * east.Y - axis.Y * east.X);
            var side = Enumerable.Range(0, 16).Select(turn => Math.SinCos(turn * Math.Tau / 16))
                .Select(turn => Add(Scale(east, turn.Cos), Scale(north, turn.Sin)))
                .MinBy(way => planet.GroundHeight(Add(middle, Scale(way, best.RadiusCells))));
            var visible = exploration.VisibleLakes(planet, middle);
            Check(visible is { Count: > 0 } && visible[0].LevelMeters == level, "The picture lacks the lake.");
            PlanetVector? land = null;
            for (var meters = best.RadiusCells; meters >= 0; meters--)
            {
                var place = Scale(Unit(Add(middle, Scale(side, meters))), planet.Descriptor.RadiusMeters + level);
                var height = planet.GroundHeight(place) - level;
                if (height > .6) land = place;
                if (height < -water && land is { } bank)
                    return (place, bank, Length(Subtract(place, bank)));
            }
            throw new InvalidOperationException("The lake has no bank.");
        }

        // Water of this depth with land behind it, in front of the start or else at the nearest gentle coast.
        // The start can look at a mountain, with the sea behind it.
        (PlanetVector Deep, PlanetVector Shore, double Distance) FindBeach(double water)
        {
            var start = planet.FindSpawnCandidates().First();
            if (FindWay(start, planet.StartHeading(start), water) is { } seen)
                return seen;
            foreach (var coast in FindBeaches(planet).Where(static coast => coast.Steepest < .9).OrderBy(coast => Length(Subtract(coast.Land, start))))
                if (FindWay(coast.Land, Unit(Subtract(coast.Deep, coast.Land)), water) is { } beach)
                    return beach;
            throw new InvalidOperationException("The planet has no beach.");
        }

        (PlanetVector Deep, PlanetVector Shore, double Distance)? FindWay(PlanetVector start, PlanetVector ahead, double water)
        {
            PlanetVector? land = null;
            for (var meters = 0; meters < 600; meters++)
            {
                var place = Add(start, Scale(ahead, meters));
                place = Scale(Unit(place), planet.Descriptor.RadiusMeters);
                var height = planet.GroundHeight(place);
                if (height > .6) land = place;
                if (height < -water && land is { } beach)
                    return (place, beach, Length(Subtract(place, beach)));
            }
            return null;
        }
    }
}
