using System.Diagnostics;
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
            Console.WriteLine(RunEditProofWorld(world => VolumeExploration.VerifySolidProps(world, seed, steps, cancel.Token)));
        }
    }
}

internal sealed partial class VolumeExploration
{
    internal static async Task<string> VerifySolidProps(WorldSafetyPorts world, ulong seed, int steps, CancellationToken token)
    {
        const int directions = 12;
        // Props farther out can stand at the edge of the terrain window.
        const double range = 24;
        var planet = new ReferencePlanet(new Guid("5e0a5b0e-6b7c-4a55-9d0c-51a1b3f2c417"), seed);
        using var exploration = new VolumeExploration(world, planet, null!, null, null, null, null);
        using var terrain = exploration.CreateTerrain(restore: false);
        var position = planet.PredictSpawn() ?? throw new InvalidOperationException("Solid prop proof has no start.");
        var selection = exploration.SelectTerrain(position, East);
        _ = await exploration.PublishPropProofTerrain(terrain, planet, position, selection, 1, token).ConfigureAwait(false);
        Check(planet.TryConfirmSpawn(terrain, position, out var spawn), "Solid prop proof spawn failed.");
        // No pose is committed here, so every step can start anywhere.
        var start = new PlanetWalkState(spawn.Foot, East, default);

        var props = ReferenceProps.ForProof(planet, solid: true);
        exploration.Props = props;
        try
        {
            // The boxes come first: they must not need drawn props.
            var early = Boxes(spawn.Foot);
            var placed = ReferenceProps.Read((await props.PlaceForProofAsync(terrain, exploration._published, selection, position, null, token)
                .ConfigureAwait(false)).Receipts.Values).Where(prop => Distance(prop.Position, spawn.Foot) < range).ToArray();
            Check(early.SequenceEqual(Boxes(spawn.Foot)), "Showing props changed their collision.");
            int trees = 0, rocks = 0;
            var solid = new List<ConstructionBox>();
            foreach (var prop in placed)
            {
                var box = Boxes(prop.Position).Where(box => Aside(box, prop.Position) < 0.001).ToArray();
                Check(box.Length == (prop.Model is 1 or ReferenceProps.TreeModelIndex ? 1 : 0),
                    $"A drawn prop of model {prop.Model} has {box.Length} boxes.");
                if (box.Length == 0)
                    continue;
                solid.Add(box[0]);
                if (prop.Model == 1) rocks++; else trees++;
            }
            Check(trees > 0 && rocks > 0, $"Seed {seed} has {trees} trees and {rocks} rocks near the start.");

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
            return FormattableString.Invariant($"PASS: solid props seed {seed}: {trees} trees and {rocks} rocks match the drawn ones, ") +
                FormattableString.Invariant($"{blocked} straight walks stopped and {passed} slid past, every start inside a prop led out. ") +
                FormattableString.Invariant($"{steps} random steps, {contacts} beside a prop, stuck {stuckSolid} (without collision {stuckOpen}). ") +
                FormattableString.Invariant($"Step p50/p99/max {solidTime} µs, without collision {openTime} µs. No renderer.");

            (int Stuck, int Contacts, string Time) Wander()
            {
                var random = new Random(unchecked((int)seed));
                var pose = start;
                var target = spawn.Foot;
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

        bool FreeOfProps(PlanetWalkState pose)
        {
            foreach (var box in Boxes(pose.Position))
                if (!Outside(box, pose)) return false;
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
