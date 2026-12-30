using System.Numerics;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;
using static WorldsYetUnseen.Client.LooseBodyProofHost;

namespace WorldsYetUnseen.Client;

/// <summary>Rocks that collide with each other, as in the demo, on the game's own terrain.</summary>
internal static class LooseBodyRockContactProof
{
    private const int Rocks = LooseBodyCheckpoint.MaximumBodies, SettleTicks = 1200;
    /// <summary>Rocks may sink into each other by this share of their combined radii while they settle.</summary>
    private const double AllowedOverlap = 0.02;

    internal static void Run()
    {
        var planet = new ReferencePlanet(new Guid("d89e4d83-1228-4780-b2c4-1af37f48468e"), 1001);
        var place = planet.FindSpawnCandidates().Skip(3).First();
        Refuses(planet, place);
        Pile(planet, place);
        ImmediateDrops(planet, place);
        OldSave(planet, place);
    }

    /// <summary>One rock after the other lands on the same spot, as when the player keeps pressing Space.</summary>
    private static void Pile(ReferencePlanet planet, PlanetVector place)
    {
        var straight = Pile(planet, place, rebase: false, out var saved, out double overlap, out int raised);
        Check(straight.AsSpan().SequenceEqual(Pile(planet, place, rebase: true, out _, out _, out _)), "A moved rendering origin changed rocks that touch");
        Console.WriteLine($"WP18 colliding rocks: {raised} of {Rocks} rest on other rocks, deepest overlap {100 * overlap:F2} %.");
        Check(overlap <= AllowedOverlap, "Dropped rocks sink into each other");
        Check(raised > 0, "The rocks must form a pile");

        // A save from the middle of the drop keeps every rock, and the pile settles again.
        using var continued = Open(planet, place, out _);
        Check(continued.Fleet.TryQueueRestore(saved), "Restore colliding rocks");
        Check(Settle(continued) <= AllowedOverlap, "Restored rocks sink into each other");
        var end = LooseBodyContactSwitchProof.Save(continued);
        Check(end.Length == saved.Length && end.Zip(saved).All(pair => pair.First.Id == pair.Second.Id), "A continued save lost a rock");
    }

    private static LooseBodySnapshot[] Pile(ReferencePlanet planet, PlanetVector place, bool rebase, out LooseBodySnapshot[] saved, out double overlap, out int raised)
    {
        using var host = Open(planet, place, out var foot);
        var drop = DropPlace(foot);
        saved = []; overlap = 0;
        for (int rock = 0; rock < Rocks; rock++)
        {
            Add(host, drop);
            // Fast enough that a rock still rolls when the next one hits it.
            for (int tick = 0; tick < 20; tick++) overlap = Math.Max(overlap, Tick(host));
            if (rock != Rocks / 2) continue;
            saved = LooseBodyContactSwitchProof.Save(host);
            if (!rebase) continue;
            var frame = host.Terrain.View.Frame;
            Check(frame.TryRebase(FlightVector.Add(frame.Origin, new(24, 0, 0)), out var moved), "Pile rebase");
            host.RebaseInspection(moved);
        }
        overlap = Math.Max(overlap, Settle(host));
        var end = LooseBodyContactSwitchProof.Save(host);
        raised = end.Count(rock => end.Any(below => below.Id != rock.Id && Supports(below, rock)));
        return end;
    }

    /// <summary>Several rocks queued for the same tick start at exactly the same place. They must separate and settle.</summary>
    private static void ImmediateDrops(ReferencePlanet planet, PlanetVector place)
    {
        using var host = Open(planet, place, out var foot);
        for (int i = 0; i < 4; i++) Add(host, DropPlace(foot));
        Settle(host);
        Check(Overlap(LooseBodyContactSwitchProof.Save(host)) <= AllowedOverlap, "Rocks from one place stay inside each other");
    }

    /// <summary>Demo saves from before this change can hold rocks inside each other.</summary>
    private static void OldSave(ReferencePlanet planet, PlanetVector place)
    {
        using var source = LooseBodyContactSwitchProof.Open(planet, place, projectedContact: true, out var foot);
        for (int rock = 0; rock < 8; rock++)
        {
            Add(source, DropPlace(foot));
            for (int tick = 0; tick < 20; tick++) Check(source.Advance(), "Old demo tick");
        }
        for (int tick = 0; tick < SettleTicks; tick++) Check(source.Advance(), "Old demo tick");
        var saved = LooseBodyContactSwitchProof.Save(source);
        double before = Overlap(saved);
        Check(before > AllowedOverlap, "The old save must contain rocks inside each other");
        using var continued = Open(planet, place, out _);
        Check(continued.Fleet.TryQueueRestore(saved), "Restore an old save with colliding rocks");
        Settle(continued);
        var end = LooseBodyContactSwitchProof.Save(continued);
        double furthest = end.Zip(saved).Max(pair => Length(Subtract(pair.First.State.Position, pair.Second.State.Position)));
        Console.WriteLine($"WP18 old save with rocks {100 * before:F0} % inside each other: {100 * Overlap(end):F2} % afterwards, moved at most {furthest:F2} m.");
        Check(end.Length == saved.Length && Overlap(end) <= AllowedOverlap, "Rocks of an old save stay inside each other");
        Check(furthest < 5, "Rocks of an old save are thrown apart");
    }

    private static void Refuses(ReferencePlanet planet, PlanetVector place)
    {
        try { using var host = new LooseBodyProofHost(projectedContact: false, planet, place, bodyContacts: true); }
        catch (ArgumentException) { return; }
        throw new InvalidOperationException("The original contact path cannot let rocks collide with each other.");
    }

    private static double Settle(LooseBodyProofHost host)
    {
        double overlap = 0;
        for (int tick = 0; tick < SettleTicks; tick++) overlap = Math.Max(overlap, Tick(host));
        // Round rocks keep creeping down the slightest slope, with or without contacts. A pile that shakes or collapses is much faster.
        double fastest = LooseBodyContactSwitchProof.Save(host).Max(rock => Length(rock.State.Velocity));
        Check(fastest < 0.1, $"A colliding rock still moves at {fastest:F2} m/s");
        return overlap;
    }

    private static readonly LooseBodySnapshot[] Scratch = new LooseBodySnapshot[Rocks];
    private static double Tick(LooseBodyProofHost host)
    {
        Check(host.Advance(), "Colliding rocks tick");
        Check(host.Fleet.Statistics is { HeldBodies: 0, DroppedBodyContacts: 0 }, "A colliding rock is held or lost a contact");
        return Overlap(Scratch.AsSpan(0, host.Copy(Scratch)));
    }

    /// <summary>Deepest overlap of any two rocks as a share of their combined radii.</summary>
    private static double Overlap(ReadOnlySpan<LooseBodySnapshot> rocks)
    {
        double deepest = 0;
        for (int i = 0; i < rocks.Length; i++)
            for (int j = i + 1; j < rocks.Length; j++)
                deepest = Math.Max(deepest, 1 - Length(Subtract(rocks[i].State.Position, rocks[j].State.Position)) / (rocks[i].Settings.Radius + rocks[j].Settings.Radius));
        return deepest;
    }

    private static bool Supports(in LooseBodySnapshot below, in LooseBodySnapshot rock)
    {
        var between = Subtract(rock.State.Position, below.State.Position);
        double reach = below.Settings.Radius + rock.Settings.Radius;
        return Length(between) < reach * 1.02 && Dot(between, Unit(rock.State.Position)) > reach * 0.5;
    }

    private static PlanetVector DropPlace(PlanetVector foot)
    {
        var up = Unit(foot);
        return FlightVector.Add(FlightVector.Add(foot, Scale(Unit(Subtract(new(1, 0, 0), Scale(up, up.X))), 1.5)), Scale(up, 1.3));
    }
    private static void Add(LooseBodyProofHost host, PlanetVector place) =>
        Check(host.Fleet.TryQueueAdd(new(place, Quaternion.Identity, default, default), new(0.18, 0.85, 0.1), out _), "Drop a rock");
    private static LooseBodyProofHost Open(ReferencePlanet planet, PlanetVector place, out PlanetVector foot)
    {
        var host = LooseBodyContactSwitchProof.Open(planet, place, projectedContact: true, out foot, bodyContacts: true);
        Check(host.Fleet.BodyContacts, "The rocks must collide with each other");
        return host;
    }
}
