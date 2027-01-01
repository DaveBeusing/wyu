using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    private NearOutposts? _nearOutposts;
    private OutpostScene? _outposts;

    /// <summary>The abandoned outposts of this world, or null for a world without any.</summary>
    internal OutpostSites? Outposts { get; init; }

    /// <summary>Makes the outposts around a position the ones that hold, block and can be seen.</summary>
    private void ObserveOutposts(PlanetVector position)
    {
        if (Outposts is null)
            return;
        var found = (_nearOutposts ??= new(Outposts)).At(position);
        if (found.IsEmpty)
            _outposts = null;
        else if (_outposts is null || _outposts.Sites != found)
            _outposts = new(found, ReadInventory()?.Outposts ?? OutpostState.Empty);
    }

    /// <summary>The outposts of the last observed position with everything that the player changed so far.</summary>
    private OutpostScene? CurrentOutposts()
    {
        if (_outposts is { } scene && ReadInventory()?.Outposts is { } changes && !ReferenceEquals(scene.Changes, changes))
            _outposts = scene with { Changes = changes };
        return _outposts;
    }

    /// <summary>Blocks and outposts that stand in the way, or null where nothing is built.</summary>
    private ConstructionCollision? Obstacles(ConstructionState? state) =>
        state is null || state.Blocks.IsEmpty && CurrentOutposts() is null ? null : Collision(state);

    private static BaseChange PlanRemoval(CaveInventory current, uint id, OutpostScene? outposts, bool allowOverload = false)
    {
        if (!OutpostScene.IsPart(id))
            return BaseOperations.Remove(current.Construction, current.Power, current.Items, id, allowOverload);
        if (outposts?.Find(id) is not { } found)
            return new(ConstructionStatus.NotFound, current.Construction, current.Power, current.Items);
        var taken = OutpostOperations.TakeDown(current.Outposts, current.Items, found.Site, found.Part, allowOverload);
        return new(taken.Status, current.Construction, current.Power, taken.Inventory, taken.ProjectedLoad) { Outposts = taken.Outposts };
    }

    private async Task<bool> HandleOutpostAsync(VolumeStreamingCoordinator terrain, PlanetWalkState player, CancellationToken token)
    {
        if (ReadInventory() is not { } current || AimOutpost(terrain, player, current) is not { } aimed ||
            DescribeOutpost(current, aimed.Site, aimed.Part) is not { } description)
            return false;
        if (aimed.Site.Plan.Parts[aimed.Part].Kind != OutpostPartKind.Crate || IsSearched(current, aimed.Site, aimed.Part))
            Notice(description);
        else if (slot?.ReadOnly == true)
            Notice("This world is read-only.");
        else
        {
            var searched = OutpostOperations.Search(current.Outposts, current.Items, aimed.Site, aimed.Part);
            Notice(searched.Status switch
            {
                ConstructionStatus.Applied => await CommitStateAsync(terrain, current, current with
                {
                    Items = searched.Inventory, Outposts = searched.Outposts, OreApproval = null
                }, token).ConfigureAwait(false)
                    ? $"Found {string.Join(" and ", searched.Received.Select(static found => $"{found.Quantity} {LowerName(found.Item)}"))}."
                    : "The change was held. Nothing changed. Try again.",
                ConstructionStatus.SaveBudget => "This world cannot keep more changes of old outposts.",
                _ => "Your load is full. Make room first.",
            });
        }
        return true;
    }

    private (OutpostSite Site, int Part)? AimOutpost(VolumeStreamingCoordinator terrain, PlanetWalkState player, CaveInventory current)
    {
        if (CurrentOutposts() is not { } scene)
            return null;
        using var lease = terrain.TryRead();
        return lease is not null && lease.Info == _published && !terrain.Statistics.MovementHeld
            ? scene.Find(CurrentDismantleTarget(terrain, lease, current.Construction, player)) : null;
    }

    private static bool IsSearched(CaveInventory current, OutpostSite site, int part) =>
        current.Outposts.IsOpened(site.Number, OutpostOperations.CrateOf(site.Plan, part));

    /// <summary>What the player sees at a part that is more than a wall, or null.</summary>
    private string? OutpostHint(VolumeStreamingCoordinator terrain, PlanetWalkState player) =>
        ReadInventory() is { } current && AimOutpost(terrain, player, current) is { } aimed
            ? DescribeOutpost(current, aimed.Site, aimed.Part) : null;

    private string? DescribeOutpost(CaveInventory current, OutpostSite site, int part)
    {
        var name = site.Plan.Parts[part].Kind switch
        {
            OutpostPartKind.Crate when !IsSearched(current, site, part) => null,
            OutpostPartKind.Crate => "Old crate\nEmpty.",
            OutpostPartKind.Bed => "Old bed\nToo damp to sleep in.",
            OutpostPartKind.Heater => "Old heater\nIt no longer works.",
            OutpostPartKind.Workbench => "Old workbench\nIt no longer works.",
            OutpostPartKind.Generator => "Old generator\nIt no longer works.",
            OutpostPartKind.Battery => "Old battery\nIt no longer works.",
            OutpostPartKind.Junction => "Old junction\nIt no longer works.",
            _ => "",
        };
        return name switch
        {
            null => $"Old crate\n\n{Keys.Name(GameKey.UseDevice)} search",
            "" => null,
            _ => $"{name}\n\n{Keys.Name(GameKey.Build)}, then {Keys.Name(GameKey.Dismantle)} take apart for materials",
        };
    }
}
