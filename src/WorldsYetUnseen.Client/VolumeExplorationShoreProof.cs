using Groundwork.Core;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;
using static WorldsYetUnseen.Client.LooseBodyProofHost;

namespace WorldsYetUnseen.Client;

internal static partial class GameHost
{
    /// <summary>Gentle and steep shores all over two planets. Forward alone leads out over a beach. At a wall the swimmer can always turn back.</summary>
    internal static void VerifyShores()
    {
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        foreach (var seed in new ulong[] { 42, 20261110 })
        {
            var planet = new ReferencePlanet(new Guid("87ac32eb-b206-4aa9-8a58-c066e950e678"), seed, ReferenceWorld.AlpineSummitSea);
            var beaches = VolumeExploration.FindBeaches(planet);
            Check(beaches.Count > 100, $"Seed {seed} has only {beaches.Count} places at the sea.");
            var steepest = beaches.MaxBy(static shore => shore.Steepest);
            var steep = beaches.Where(static shore => shore.Steepest > .9).ToArray();
            Check(steep.Length <= beaches.Count / 20, $"The sea of seed {seed} has {steep.Length} steep coasts.");
            foreach (var shore in steep)
                Check(VolumeExploration.HasBeachNearby(planet, shore), $"No beach lies around a steep coast of seed {seed}.");
            // Mountains rise straight out of the water of some lakes, those of the old world more steeply.
            var old = new ReferencePlanet(planet.Descriptor.WorldId, seed, ReferenceWorld.SummitSea);
            var walls = FindWalls(planet, .9);
            var oldWalls = FindWalls(old, 1.2);
            Console.WriteLine(FormattableString.Invariant($"{beaches.Count} places at the sea of seed {seed}, {steep.Length} of them steeper than a player can walk, at most {steepest.Steepest:0.00} m per metre, lakes up to {walls[0].Steepest:0.00} m."));
            foreach (var shore in Enumerable.Range(0, 4).Select(index => beaches[index * beaches.Count / 4]).Append(steepest).Concat(walls))
                Console.WriteLine("PASS: " + RunEditProofWorld(world => VolumeExploration.VerifyShoreAsync(world, planet, shore, cancel.Token)));
            foreach (var shore in oldWalls)
                Console.WriteLine("PASS: " + RunEditProofWorld(world => VolumeExploration.VerifyShoreAsync(world, old, shore, cancel.Token)));
        }

        // More than .9 m per metre is steeper than a player can walk.
        static VolumeExploration.Shore[] FindWalls(ReferencePlanet planet, double least)
        {
            var walls = VolumeExploration.FindLakeWalls(planet).OrderByDescending(static shore => shore.Steepest).Take(4).ToArray();
            Check(walls[^1].Steepest > least, $"Seed {planet.Descriptor.Seed} has no wall at a lake, the steepest sides rise {string.Join(' ', walls.Select(static shore => shore.Steepest))} m per metre.");
            return walls;
        }
    }
}

internal sealed partial class VolumeExploration
{
    /// <param name="Deep">In water of 1.45 m.</param>
    /// <param name="Land">Behind it, half a metre above the water.</param>
    /// <param name="Steepest">Highest rise of one metre between both. Walking ends at one.</param>
    /// <param name="Level">Height of the water above the sea.</param>
    internal readonly record struct Shore(PlanetVector Deep, PlanetVector Land, double Steepest, double Level);

    /// <summary>Places all over the planet where the sea meets land within forty metres.</summary>
    internal static List<Shore> FindBeaches(ReferencePlanet planet)
    {
        var shores = new List<Shore>();
        for (var index = 0; index < 20_000; index++)
        {
            var x = (2 * index + 1d) / 20_000 - 1;
            var (sine, cosine) = Math.SinCos(index * 2.399963229728653);
            var ring = Math.Sqrt(1 - x * x);
            var place = Scale(new(x, ring * cosine, ring * sine), planet.Descriptor.RadiusMeters);
            // The distant form is cheap and lies within a metre of the ground at a coast.
            if (Math.Abs(planet.DistantHeight(place)) > 2)
                continue;
            var side = Unit(new(place.Y, -place.X, 0));
            foreach (var way in new[] { side, Scale(side, -1) })
                if (FindShore(planet, Add(place, Scale(way, -40)), way, 80, 0) is { } shore)
                    shores.Add(shore);
        }
        return shores;
    }

    /// <summary>The steepest side of each lake in the mountains around the start.</summary>
    internal static IEnumerable<Shore> FindLakeWalls(ReferencePlanet planet)
    {
        var lakes = new PlanetLake[64];
        foreach (var lake in lakes[..planet.FindLakes(planet.FindSpawnCandidates().First(), 12_000, lakes)])
        {
            var axis = new PlanetVector(lake.X, lake.Y, lake.Z);
            var east = Unit(new(axis.Y, -axis.X, 0));
            var north = new PlanetVector(axis.Y * east.Z - axis.Z * east.Y, axis.Z * east.X - axis.X * east.Z, axis.X * east.Y - axis.Y * east.X);
            yield return Enumerable.Range(0, 24).Select(turn => Math.SinCos(turn * Math.Tau / 24))
                .Select(turn => FindShore(planet, Scale(axis, planet.Descriptor.RadiusMeters), Add(Scale(east, turn.Cos), Scale(north, turn.Sin)), (int)lake.RadiusCells, lake.LevelCells))
                .OfType<Shore>().MaxBy(static shore => shore.Steepest);
        }
    }

    internal static bool HasBeachNearby(ReferencePlanet planet, Shore shore)
    {
        var up = Unit(shore.Deep);
        var ahead = Unit(Subtract(shore.Land, shore.Deep));
        var side = new PlanetVector(up.Y * ahead.Z - up.Z * ahead.Y, up.Z * ahead.X - up.X * ahead.Z, up.X * ahead.Y - up.Y * ahead.X);
        return Enumerable.Range(0, 24).Select(turn => Math.SinCos(turn * Math.Tau / 24))
            .Any(turn => FindShore(planet, shore.Deep, Add(Scale(ahead, turn.Cos), Scale(side, turn.Sin)), 80, shore.Level) is { Steepest: < .9 });
    }

    private static Shore? FindShore(ReferencePlanet planet, PlanetVector from, PlanetVector way, int reach, double level)
    {
        PlanetVector? deep = null;
        double steepest = 0, previous = 0;
        for (var meters = 0; meters <= reach; meters++)
        {
            var place = Scale(Unit(Add(from, Scale(way, meters))), planet.Descriptor.RadiusMeters);
            var height = planet.GroundHeight(place) - level;
            if (height < -1.45)
                (deep, steepest) = (place, 0);
            else
                steepest = Math.Max(steepest, height - previous);
            previous = height;
            if (height > .6 && deep is { } start)
                return planet.WaterLevel(start) == level && planet.WaterLevel(place) == level ? new(start, place, steepest, level) : null;
        }
        return null;
    }

    internal static async Task<string> VerifyShoreAsync(WorldSafetyPorts world, ReferencePlanet planet, Shore shore, CancellationToken token)
    {
        using var exploration = new VolumeExploration(world, planet, null!, null, null, null, null, freeTestWorld: true);
        using var terrain = exploration.CreateTerrain(restore: false);
        var distance = Length(Subtract(shore.Land, shore.Deep));
        await exploration.PublishScanTerrainAsync(terrain, Scale(Unit(Add(shore.Deep, shore.Land)), planet.Descriptor.RadiusMeters + shore.Level), token).ConfigureAwait(false);
        var up = Unit(shore.Deep);
        var heading = Unit(Subtract(shore.Land, Scale(up, Dot(shore.Land, up))));
        var state = new PlanetWalkState(Scale(up, planet.Descriptor.RadiusMeters + shore.Level - .5), heading, default);

        // Against the shore until the player stands on land. A wall takes the whole time.
        var steps = 0;
        for (; steps < 90 * 60 && (exploration.WaterDepth(state.Position) > -.05 || !exploration._footing); steps++)
            Move(1);
        var landed = steps < 90 * 60;
        Check(landed || shore.Steepest > .9, $"A swimmer cannot leave the water over a beach of {shore.Steepest:0.00} m per metre.");
        var held = exploration.WaterDepth(state.Position);
        // Back into the water. Nothing may hold the player, whether on land, at the wall or under an edge.
        var left = state.Position;
        for (steps = 0; steps < 60 * 60 && Length(Subtract(state.Position, left)) < 6; steps++)
            Move(-1);
        Check(Length(Subtract(state.Position, left)) >= 6, $"The swimmer is stuck at a shore of {shore.Steepest:0.00} m per metre, {held:0.00} m deep.");
        exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
        return FormattableString.Invariant($"a shore of {distance:0} m that rises {shore.Steepest:0.00} m per metre on Summit Sea seed {planet.Descriptor.Seed} ") +
            (landed ? "leads out of the water and back." : FormattableString.Invariant($"holds the swimmer {held:0.00} m deep and lets go."));

        void Move(double forward)
        {
            var draft = exploration.PlanWalkingStep(terrain, state, forward, 0, out var status);
            Check(draft is not null, $"A step at the shore has no answer ({status}) at {exploration.WaterDepth(state.Position):0.00} m.");
            state = draft!.Result.State;
            exploration.ObserveSwimming(draft.Result);
        }
    }
}
