using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using WorldsYetUnseen.Interface;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

/// <summary>The bed that was placed or chosen last is the place where the player returns after a death.</summary>
internal sealed partial class VolumeExploration
{
    /// <summary>A relocated player sinks by up to this many metres onto the ground.</summary>
    private const double Settle = 1;
    private const double BedLift = 0.1;

    /// <summary>U at a bed chooses it. Returns false when no bed is in view.</summary>
    private async Task<bool> HandleBedAsync(VolumeStreamingCoordinator terrain, PlanetWalkState player, CancellationToken token)
    {
        if (ReadInventory() is not { } current || AimBed(terrain, player, current) is not { } bed)
            return false;
        if (slot?.ReadOnly == true)
            Notice("This world is read-only.", HudTopic.Device, HudSeverity.Warning);
        else if (current.Life.Bed == bed)
            Notice("You already return to this bed.", HudTopic.Device);
        else if (await CommitStateAsync(terrain, current, current with { Life = current.Life with { Bed = bed } }, token).ConfigureAwait(false))
            Notice("You return to this bed when you die.", HudTopic.Device);
        else
            Notice("The change was held. Nothing changed. Try again.", HudTopic.Device, HudSeverity.Warning);
        return true;
    }

    private uint? AimBed(VolumeStreamingCoordinator terrain, PlanetWalkState player, CaveInventory current)
    {
        if (!HasBed(current.Construction))
            return null;
        using var lease = terrain.TryRead();
        return lease is not null && lease.Info == _published && !terrain.Statistics.MovementHeld &&
            current.Construction.TryGetBlock(CurrentDismantleTarget(terrain, lease, current.Construction, player), out var block) &&
            block.Type == ConstructionBlockType.Bed ? block.Id : null;
    }

    private static bool HasBed(ConstructionState construction)
    {
        foreach (var block in construction.Blocks)
            if (block.Type == ConstructionBlockType.Bed)
                return true;
        return false;
    }

    private string? DescribeBed(VolumeStreamingCoordinator terrain, PlanetWalkState player) =>
        FindBedTarget(terrain, player) is { } bed ? HudText.Target(bed) : null;

    private HudTarget? FindBedTarget(VolumeStreamingCoordinator terrain, PlanetWalkState player)
    {
        if (ReadInventory() is not { } current || AimBed(terrain, player, current) is not { } bed)
            return null;
        using var lease = terrain.TryRead();
        return ReadBed(lease, current, bed);
    }

    private string DescribeBed(VolumeStreamingLease? lease, CaveInventory current, uint bed) => HudText.Target(ReadBed(lease, current, bed));

    private HudTarget ReadBed(VolumeStreamingLease? lease, CaveInventory current, uint bed)
    {
        var chosen = current.Life.Bed == bed;
        // Terrain that is not loaded does not count as filled.
        var blocked = FindBedPlaces(current with { Life = current.Life with { Bed = bed } }).All(place =>
            lease?.Sweep(CaveTerrain.Body(place), default, CaveTerrain.Queries).Status is VolumeQueryStatus.Contact or VolumeQueryStatus.InitialOverlap);
        const string Return = "You return here when you die.", Blocked = "Ground, water or blocks leave no place here. You would return to the start.";
        return new(HudTargetKind.Bed, "Bed", chosen ? [] : [new(HudActionKind.Use, Keys.Name(GameKey.UseDevice), "return here after a death")],
            (chosen, blocked) switch { (true, true) => $"{Return}\n{Blocked}", (true, false) => Return, (false, true) => Blocked, _ => null });
    }

    /// <summary>What a change of the construction means for the way back, or null.</summary>
    private static string? BedNotice(CaveInventory before, CaveInventory after) =>
        after.Life.Bed != before.Life.Bed ? "Bed placed. You return here when you die." :
        before.Life.FindBed(before.Construction) is not null && after.Life.FindBed(after.Construction) is null
            ? "Your bed is dismantled. You return to the start of this world." : null;

    /// <summary>Dry places on the chosen bed and right beside it. The gap to the bed is narrower than any block, so a wall in
    /// between would touch the body. Terrain is checked when it is there. Empty without a bed.</summary>
    private PlanetVector[] FindBedPlaces(CaveInventory current)
    {
        if (current.Life.FindBed(current.Construction) is not { } bed || !current.Construction.TryGetAnchor(bed.AnchorId, out var anchor))
            return [];
        var box = bed.Box(anchor);
        // The bed can be far from the player. The next step of the player observes the own place again.
        ObserveOutposts(box.Center);
        var blocks = Collision(current.Construction);
        const double side = PlanetSurfaceWalker.BodyRadius + 0.1;
        var (x, z) = (box.HalfExtent.X + side, box.HalfExtent.Z + side);
        var top = box.HalfExtent.Y + BedLift;
        var places = new List<PlanetVector>();
        foreach (var (right, forward) in new[] { (0, 0), (0, z), (0, -z), (x, 0), (-x, 0), (x, z), (x, -z), (-x, z), (-x, -z) })
            // The floor beside the bed can lie a little higher or lower than the bed.
            foreach (var height in right == 0 && forward == 0 ? [top] : new[] { BedLift - box.HalfExtent.Y, top })
                if (At(right, height, forward) is var place && !blocks.Intersects(CaveTerrain.Body(place)) && StaysDry(place))
                    places.Add(place);
        return [.. places];

        // Without a block below, the player can sink onto lower ground.
        bool StaysDry(PlanetVector place) => WaterDepth(blocks.Raycast(place, Scale(Unit(place), -1), Settle) is null
            ? Add(place, Scale(Unit(place), -Settle)) : place) <= 0;

        PlanetVector At(double right, double height, double forward) => Add(box.Center,
            Add(Scale(box.YAxis, height), Add(Scale(box.XAxis, right), Scale(box.ZAxis, forward))));
    }
}
