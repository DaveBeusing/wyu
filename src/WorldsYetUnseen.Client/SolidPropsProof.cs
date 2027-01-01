using System.Diagnostics;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using Groundwork.Core;
using Groundwork.Rendering;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.LocalEditReusePreviewProof;

namespace WorldsYetUnseen.Client;

// Walks into, along and out of trees and rocks with the walking step of the game and real terrain, without a renderer.
internal static partial class GameHost
{
    internal static void VerifySolidProps() => VerifySolidProps([42, 478], 6_000);

    internal static void VerifySolidProps(ulong[] seeds, int steps)
    {
        foreach (var seed in seeds)
        {
            using var cancel = new CancellationTokenSource(TimeSpan.FromMinutes(5));
            // Textured rocks lean with the ground. The plain ones stand upright.
            foreach (var (textured, steep) in new[] { (false, false), (true, false), (true, true) })
                Console.WriteLine(RunEditProofWorld(world => VolumeExploration.VerifySolidProps(world, seed, textured, steep, steps, cancel.Token)));
            // Fallen trunks are rare. A forest without one near the start would not prove them.
            const int forests = 12;
            string? wood = null;
            for (var forest = 0; forest < forests && wood is null; forest++)
                wood = RunEditProofWorld(world => VolumeExploration.VerifySolidProps(world, seed, textured: false, steep: false, steps, cancel.Token, forest));
            Console.WriteLine(wood ?? throw new InvalidOperationException($"Seed {seed} has no fallen trunk near {forests} places in its forests."));
        }
    }
}

internal sealed partial class VolumeExploration
{
    /// <summary>Saved worlds of Far Horizon keep their plants and rocks. The hashes come from the last version without climate zones (357f884).</summary>
    private static void CheckFarHorizonPlants(ulong seed, ReferenceProps.PlacedProp[] props)
    {
        var expected = seed switch
        {
            42 => "35380cd5aef9cbc24b029df50aa72c04a69c8f125cba7ed0dd9d12326ba26718",
            478 => "7a7494f2b0093c0a5b679dbb312483737592460a167fc0547a6853870e469769",
            _ => null,
        };
        var lines = props.OrderBy(static prop => prop.Id.Cell.X).ThenBy(static prop => prop.Id.Cell.Y).ThenBy(static prop => prop.Id.Cell.Z).ThenBy(static prop => prop.Id.Ordinal)
            .Select(static prop => FormattableString.Invariant($"{prop.Id.Cell.X},{prop.Id.Cell.Y},{prop.Id.Cell.Z},{prop.Id.Ordinal},{prop.Model}"));
        var found = Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(string.Join(';', lines))));
        Check(expected is null || found == expected, $"Far Horizon has other plants around the start of seed {seed}: {found}.");
    }

    /// <param name="place">Number of the place in the forests of Summit Sea, or null for Far Horizon.</param>
    /// <returns>Null if no fallen trunk lies near that place.</returns>
    internal static async Task<string?> VerifySolidProps(WorldSafetyPorts world, ulong seed, bool textured, bool steep, int steps, CancellationToken token,
        int? place = null)
    {
        var forest = place is not null;
        const int directions = 12;
        // Props farther out can stand at the edge of the terrain window.
        const double range = 24;
        var planet = new ReferencePlanet(new Guid("5e0a5b0e-6b7c-4a55-9d0c-51a1b3f2c417"), seed, forest ? ReferenceWorld.SummitSea : ReferenceWorld.FarHorizon);
        using var exploration = new VolumeExploration(world, planet, null!, null, null, null, null);
        using var terrain = exploration.CreateTerrain(restore: false);
        var position = (place is { } number ? ForestPlace(planet, number) : steep ? SteepPlace(planet) : planet.PredictSpawn()) ?? throw new InvalidOperationException("Solid prop proof has no start.");
        var selection = exploration.SelectTerrain(position, East);
        _ = await exploration.PublishPropProofTerrain(terrain, planet, position, selection, 1, token).ConfigureAwait(false);
        // No pose is committed here, so every step can start anywhere.
        var start = Stand(position) ?? throw new InvalidOperationException("Solid prop proof start is blocked.");
        if (!steep && !forest)
        {
            Check(planet.TryConfirmSpawn(terrain, position, out var spawn), "Solid prop proof spawn failed.");
            start = new(spawn.Foot, East, default);
        }

        var props = ReferenceProps.ForProof(planet, solid: true, texturedStones: textured);
        exploration.Props = props;
        try
        {
            // The boxes come first: they must not need drawn props.
            var early = Boxes(start.Position);
            var all = ReferenceProps.Read((await props.PlaceForProofAsync(terrain, exploration._published, selection, position, null, token)
                .ConfigureAwait(false)).Receipts.Values).ToArray();
            if (!forest && !steep && !textured)
                CheckFarHorizonPlants(seed, all);
            var placed = all.Where(prop => Distance(prop.Position, start.Position) < range).ToArray();
            Check(early.SequenceEqual(Boxes(start.Position)), "Showing props changed their collision.");
            int trees = 0, rocks = 0, trunks = 0;
            var upright = 1d;
            var solid = new List<ConstructionBox>();
            foreach (var prop in placed)
            {
                var box = Boxes(prop.Position).Where(box => Aside(box, prop.Position) < 0.001).ToArray();
                Check(box.Length == (prop.Model is 1 or (int)ReferencePlant.DeadWood || ReferenceProps.IsTree(prop.Model) ? 1 : 0),
                    $"A drawn prop of model {prop.Model} has {box.Length} boxes.");
                if (box.Length == 0)
                    continue;
                Check(Follows(box[0].XAxis, Vector3.UnitX) && Follows(box[0].YAxis, Vector3.UnitY) && Follows(box[0].ZAxis, Vector3.UnitZ),
                    $"The box of model {prop.Model} is turned differently than the drawn prop.");
                upright = Math.Min(upright, FlightVector.Dot(box[0].YAxis, FlightVector.Unit(prop.Position)));
                solid.Add(box[0]);

                bool Follows(PlanetVector axis, Vector3 model)
                {
                    var drawn = Vector3.Transform(model, prop.Placement.Orientation);
                    return axis.X * drawn.X + axis.Y * drawn.Y + axis.Z * drawn.Z > 0.99999;
                }
                if (prop.Model == 1) rocks++; else if (ReferenceProps.IsTree(prop.Model)) trees++; else trunks++;
            }
            if (forest && trunks == 0)
            {
                exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
                return null;
            }
            Check((steep || trees > 0) && (rocks > 0 || forest) && (trunks > 0) == forest, $"Seed {seed} has {trees} trees, {rocks} rocks and {trunks} fallen trunks near the start.");
            // The walks below must not begin inside a prop.
            for (var turn = 0; !FreeOfProps(start); turn++)
            {
                Check(turn < directions, "Solid prop proof found no free start.");
                var (sin, cos) = Math.SinCos(turn * Math.Tau / directions);
                if (Stand(FlightVector.Add(position, new(cos * 3, 0, sin * 3))) is { } beside)
                    start = beside;
            }
            // Without leaning rocks the slope would prove nothing.
            Check(!steep || upright < 0.96, $"Seed {seed} has no leaning rock on its slope.");

            int blocked = 0, passed = 0;
            foreach (var box in solid)
            {
                // Inside the prop, as after loading or landing there. Only a second prop beside it may close some directions.
                if (Stand(box.Center) is { } inside)
                {
                    var ways = 0;
                    for (var turn = 0; turn < directions; turn++)
                    {
                        var pose = inside;
                        for (var step = 0; step < 60; step++)
                            pose = Walk(pose, turn * Math.Tau / directions);
                        if (Outside(box, pose)) ways++;
                    }
                    Check(ways >= (Boxes(box.Center).Length == 1 ? directions : directions / 3), $"Only {ways} directions led out of a prop.");
                }
                for (var turn = 0; turn < directions; turn++)
                {
                    var angle = turn * Math.Tau / directions;
                    // From outside, straight at it. Terrain or another prop may stop the player first.
                    var (sin, cos) = Math.SinCos(angle);
                    var up = FlightVector.Unit(box.Center);
                    var forward = FlightVector.Unit(FlightVector.Subtract(East, FlightVector.Scale(up, FlightVector.Dot(East, up))));
                    var right = Cross(forward, up);
                    var away = FlightVector.Add(FlightVector.Scale(forward, -cos * 2.2), FlightVector.Scale(right, -sin * 2.2));
                    if (Stand(FlightVector.Add(box.Center, away)) is not { } outside || !FreeOfProps(outside))
                        continue;
                    var walker = outside;
                    for (var step = 0; step < 90; step++)
                    {
                        walker = Walk(walker, angle);
                        Check(FreeOfProps(walker), "The player walked into a prop.");
                    }
                    if (Distance(walker.Position, outside.Position) < 3) blocked++; else passed++;
                }
            }
            Check(blocked > 0 && passed > 0, $"Of the straight walks {blocked} stopped and {passed} slid past.");

            // Random walks between the props, with and without collision. Nobody may get stuck because of a prop.
            var (stuckSolid, contacts, solidTime) = Wander();
            exploration.Props = null;
            var (stuckOpen, _, openTime) = Wander();
            Check(contacts > 0, "The random walk touched no prop.");
            Check(stuckSolid <= stuckOpen, $"The player was stuck {stuckSolid} times with solid props and {stuckOpen} times without.");
            exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
            return FormattableString.Invariant($"PASS: solid props seed {seed}, {(textured ? "textured" : "plain")}{(forest ? " in a forest" : steep ? " on a slope" : "")}: {trees} trees, {rocks} rocks and {trunks} fallen trunks match the drawn ones, lean up to {Math.Acos(Math.Min(1, upright)) * 180 / Math.PI:F0}°, ") +
                FormattableString.Invariant($"{blocked} straight walks stopped and {passed} slid past, every start inside a prop led out. ") +
                FormattableString.Invariant($"{steps} random steps, {contacts} beside a prop, stuck {stuckSolid} (without collision {stuckOpen}). ") +
                FormattableString.Invariant($"Step p50/p99/max {solidTime} µs, without collision {openTime} µs. No renderer.");

            (int Stuck, int Contacts, string Time) Wander()
            {
                var random = new Random(unchecked((int)seed));
                var pose = start;
                var target = start.Position;
                var angle = 0d;
                int stuck = 0, contacts = 0;
                var times = new double[steps];
                for (var step = 0; step < steps; step++)
                {
                    // Walk from prop to prop, so that the walk meets many of them.
                    if (step % 400 == 0 || Distance(target, pose.Position) < 1.5)
                        target = solid[random.Next(solid.Count)].Center;
                    if (step % 20 == 0)
                    {
                        var way = FlightVector.Subtract(target, pose.Position);
                        var up = FlightVector.Unit(pose.Position);
                        var forward = FlightVector.Unit(FlightVector.Subtract(East, FlightVector.Scale(up, FlightVector.Dot(East, up))));
                        angle = Math.Atan2(FlightVector.Dot(way, Cross(forward, up)), FlightVector.Dot(way, forward)) + random.NextDouble() - 0.5;
                    }
                    var began = Stopwatch.GetTimestamp();
                    var next = Walk(pose, angle);
                    times[step] = Stopwatch.GetElapsedTime(began).TotalMicroseconds;
                    if (exploration.Props is not null)
                    {
                        Check(FreeOfProps(next), "The random walk entered a prop.");
                        if (props.FindSolid(terrain, exploration._published, next.Position) is not null) contacts++;
                    }
                    if (step % 20 == 0 && Distance(next.Position, pose.Position) < 0.001 && !CanLeave(next)) stuck++;
                    pose = next;
                }
                Array.Sort(times);
                return (stuck, contacts, FormattableString.Invariant($"{times[steps / 2]:F0}/{times[steps * 99 / 100]:F0}/{times[^1]:F0}"));
            }
        }
        finally
        {
            exploration.Props = null;
            await props.StopAsync().ConfigureAwait(false);
        }

        ConstructionBox[] Boxes(PlanetVector foot) =>
            props.FindSolid(terrain, exploration._published, foot) is { } near ? near.Boxes.ToArray() : [];

        // A contact can end some nanometres inside the side by rounding.
        bool FreeOfProps(PlanetWalkState pose)
        {
            const double rounding = 1e-6;
            var body = ConstructionCollision.Body(pose);
            foreach (var box in Boxes(pose.Position))
                if (ConstructionCollision.Intersects(box, body with { Radius = body.Radius - rounding })) return false;
            return true;
        }

        PlanetWalkState Walk(PlanetWalkState pose, double angle)
        {
            var draft = exploration.PlanWalkingStep(terrain, pose with { Heading = East }, Math.Cos(angle), Math.Sin(angle), out _);
            return draft?.Result.State ?? pose;
        }

        bool CanLeave(PlanetWalkState pose)
        {
            for (var turn = 0; turn < directions; turn++)
            {
                var walker = pose;
                for (var step = 0; step < 30; step++)
                    walker = Walk(walker, turn * Math.Tau / directions);
                if (Distance(walker.Position, pose.Position) > 0.25) return true;
            }
            return false;
        }

        // A clear pose on the ground at this place, whatever prop stands there.
        PlanetWalkState? Stand(PlanetVector place)
        {
            using var lease = terrain.TryRead() ?? throw new InvalidOperationException("Solid prop proof read refused.");
            var up = FlightVector.Unit(place);
            Span<VolumeRayHit> hits = stackalloc VolumeRayHit[8];
            var ray = lease.Raycast(FlightVector.Add(place, FlightVector.Scale(up, 5)), FlightVector.Add(place, FlightVector.Scale(up, -5)), hits);
            if (ray.Status != VolumeQueryStatus.Contact) return null;
            var pose = new PlanetWalkState(FlightVector.Add(hits[0].Position, FlightVector.Scale(up, 0.15)), East, default);
            return lease.Sweep(ConstructionCollision.Body(pose), default).Status == VolumeQueryStatus.Clear ? pose : null;
        }

        // Rather level ground in a forest on the upper side of the planet, where the walks may count X and Z as level.
        static PlanetVector? ForestPlace(ReferencePlanet planet, int number)
        {
            var random = new Random(unchecked((int)planet.Descriptor.Seed));
            var radius = planet.Descriptor.RadiusMeters;
            for (var index = 0; index < 200_000; index++)
            {
                var up = FlightVector.Unit(new(random.NextDouble() - 0.5, 1, random.NextDouble() - 0.5));
                var place = FlightVector.Scale(up, radius + planet.DistantHeight(FlightVector.Scale(up, radius)));
                if (FlightVector.Length(place) < radius + 5 || planet.Climate!.Evaluate(place).Weights[(int)ClimateZone.TemperateForest] < 200)
                    continue;
                var height = planet.GroundHeight(place);
                if (Math.Abs(planet.GroundHeight(FlightVector.Add(place, new(12, 0, 0))) - height) < 4 &&
                    Math.Abs(planet.GroundHeight(FlightVector.Add(place, new(0, 0, 12))) - height) < 4 && number-- == 0)
                    return FlightVector.Scale(up, radius + height);
            }
            return null;
        }

        // The hillside with the steepest ground on which rocks and the player can stand, by the generated landform.
        static PlanetVector? SteepPlace(ReferencePlanet planet)
        {
            const double apart = 4;
            const int places = 3_000;
            var random = new Random(unchecked((int)planet.Descriptor.Seed));
            PlanetVector? best = null;
            var lowest = 0.95;
            for (var index = 0; index < places; index++)
            {
                var place = Lift(new(random.Next(-1_500, 1_500), 3_500, random.Next(-1_500, 1_500)));
                var (sum, count) = (0d, 0);
                for (var x = -2; x <= 2; x++)
                for (var z = -2; z <= 2; z++)
                {
                    var here = Lift(FlightVector.Add(place, new(x * apart, 0, z * apart)));
                    var a = FlightVector.Subtract(Lift(FlightVector.Add(here, new(apart, 0, 0))), here);
                    var b = FlightVector.Subtract(Lift(FlightVector.Add(here, new(0, 0, apart))), here);
                    var level = FlightVector.Dot(FlightVector.Unit(Cross(b, a)), FlightVector.Unit(here));
                    if (level < 0.77) goto Next;
                    (sum, count) = (sum + level, count + 1);
                }
                if (sum / count < lowest)
                    (best, lowest) = (place, sum / count);
            Next:;
            }
            return best;

            PlanetVector Lift(PlanetVector place)
            {
                var up = FlightVector.Unit(place);
                var elevation = planet.Field.SampleLandform(planet.Descriptor.SampleAt(FlightVector.Scale(up, ReferencePlanet.RadiusMeters)).Vertex).Elevation;
                return FlightVector.Scale(up, ReferencePlanet.RadiusMeters + elevation / (double)PlanetDensityField.UnitsPerCell);
            }
        }

        static bool Outside(ConstructionBox box, PlanetWalkState pose) => !ConstructionCollision.Intersects(box, ConstructionCollision.Body(pose));
        static double Distance(PlanetVector a, PlanetVector b) => FlightVector.Length(FlightVector.Subtract(a, b));
        static double Aside(ConstructionBox box, PlanetVector place)
        {
            var way = FlightVector.Subtract(place, box.Center);
            return FlightVector.Length(FlightVector.Subtract(way, FlightVector.Scale(box.YAxis, FlightVector.Dot(way, box.YAxis))));
        }
        static PlanetVector Cross(PlanetVector a, PlanetVector b) =>
            new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
    }
}
