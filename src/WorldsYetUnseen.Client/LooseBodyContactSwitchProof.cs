using System.Numerics;
using Groundwork.Persistence;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;
using static WorldsYetUnseen.Client.LooseBodyProofHost;

namespace WorldsYetUnseen.Client;

/// <summary>Continues demo saves of the original contact path with projected contact, now the default, on the game's own terrain.</summary>
internal static class LooseBodyContactSwitchProof
{
    private const int ContinuedTicks = 1200;

    internal static void Run()
    {
        // This start place has level ground and slopes, so the saves hold resting and rolling rocks.
        var planet = new ReferencePlanet(new Guid("d89e4d83-1228-4780-b2c4-1af37f48468e"), 1001);
        var place = planet.FindSpawnCandidates().Skip(3).First();
        using var source = Open(planet, place, projectedContact: false, out var foot);
        Drop(source, foot);
        int resting = 0, moving = 0; double apart = 0;
        foreach (int ticks in new[] { 25, 65, 510 })
        {
            for (int tick = 0; tick < ticks; tick++) Check(source.Advance(), "Original contact tick");
            var saved = Save(source);
            resting += saved.Count(rock => rock.State.Sleeping); moving += saved.Count(rock => !rock.State.Sleeping);
            var original = Continue(planet, place, saved, projectedContact: false);
            var projected = Continue(planet, place, saved, projectedContact: true);
            for (int i = 0; i < saved.Length; i++)
            {
                Check(projected[i].Id == saved[i].Id && projected[i].Settings == saved[i].Settings, "A continued save changed a rock's identity");
                Check(projected[i].State.Sleeping == original[i].State.Sleeping, "A continued rock rests only on one contact path");
                apart = Math.Max(apart, Length(Subtract(original[i].State.Position, projected[i].State.Position)));
            }
        }
        Console.WriteLine($"WP18 saves of the original contact: {resting} resting and {moving} moving rocks end at most {1000 * apart:F2} mm from the original path.");
        Check(resting > 0 && moving > 0, "The saves must contain resting and moving rocks");
        Check(apart <= 0.01, "Projected contact moves the rocks of an old save");
    }

    private static LooseBodySnapshot[] Continue(ReferencePlanet planet, PlanetVector place, LooseBodySnapshot[] saved, bool projectedContact)
    {
        using var host = Open(planet, place, projectedContact, out _);
        Check(host.Fleet.TryQueueRestore(saved), "Restore an old save");
        for (int tick = 0; tick < ContinuedTicks; tick++)
        {
            Check(host.Advance(), "Continued tick");
            Check(host.Fleet.Statistics.HeldBodies == 0, "A continued rock is held");
        }
        return Save(host);
    }

    /// <summary>The committed rocks as the game writes them to and reads them from a save.</summary>
    internal static LooseBodySnapshot[] Save(LooseBodyProofHost host)
    {
        var bodies = new LooseBodySnapshot[LooseBodyCheckpoint.MaximumBodies];
        var bytes = new byte[LooseBodyCheckpoint.Limit];
        int length = LooseBodyCheckpoint.Write(bodies.AsSpan(0, host.Copy(bodies)), bytes);
        Check(length > 0 && LooseBodyCheckpoint.Read(bytes.AsSpan(0, length), out _) == SaveGameValidation.Valid, "Save section");
        LooseBodyCheckpoint.Read(bytes.AsSpan(0, length), out var decoded);
        return decoded!;
    }

    /// <summary>All 32 rocks in the demo's own drop pattern in front of the player.</summary>
    internal static void Drop(LooseBodyProofHost host, PlanetVector foot)
    {
        var up = Unit(foot);
        var forward = Unit(Subtract(new(1, 0, 0), Scale(up, up.X)));
        var right = Unit(CraftPose.Cross(up, forward));
        for (int i = 0; i < LooseBodyCheckpoint.MaximumBodies; i++)
        {
            var place = Add(Add(Add(foot, Scale(forward, 1.5 + i / 8 * 0.5)), Scale(right, (i % 8 - 3.5) * 0.5)), Scale(up, 1.3));
            Check(host.Fleet.TryQueueAdd(new(place, Quaternion.Identity, default, default), new(0.18, 0.85, 0.1), out _), "Drop a rock");
        }
    }

    internal static LooseBodyProofHost Open(ReferencePlanet planet, PlanetVector place, bool projectedContact, out PlanetVector foot, bool bodyContacts = false)
    {
        var host = new LooseBodyProofHost(projectedContact, planet, place, bodyContacts: bodyContacts);
        Check(planet.TryConfirmSpawn(host.Terrain, place, out var spawn), "The proof planet has no confirmed spawn");
        foot = spawn.Foot;
        return host;
    }
}
