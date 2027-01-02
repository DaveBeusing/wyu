using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using WorldsYetUnseen.Interface;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    private NearOutposts? _nearOutposts;
    private OutpostScene? _outposts;

    /// <summary>The outposts and wrecks of this world, or null for a world without any.</summary>
    internal IRuinSites? Outposts { get; init; }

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
            Notice(HudText.Target(description), HudTopic.Device);
        else if (slot?.ReadOnly == true)
            Notice("This world is read-only.", HudTopic.Device, HudSeverity.Warning);
        else
        {
            var searched = OutpostOperations.Search(current.Outposts, current.Items, aimed.Site, aimed.Part);
            var (text, severity) = searched.Status switch
            {
                ConstructionStatus.Applied => await CommitStateAsync(terrain, current, current with
                {
                    Items = searched.Inventory, Outposts = searched.Outposts, OreApproval = null
                }, token).ConfigureAwait(false)
                    ? ($"Found {string.Join(" and ", searched.Received.Select(static found => $"{found.Quantity} {DeviceWork.LowerName(found.Item)}"))}.", HudSeverity.Hint)
                    : ("The change was held. Nothing changed. Try again.", HudSeverity.Warning),
                ConstructionStatus.SaveBudget => ("This world cannot keep more changes of outposts and wrecks.", HudSeverity.Warning),
                _ => ("Your load is full. Make room first.", HudSeverity.Warning),
            };
            Notice(text, HudTopic.Device, severity);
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
    private HudTarget? FindOutpostTarget(VolumeStreamingCoordinator terrain, PlanetWalkState player) =>
        ReadInventory() is { } current && AimOutpost(terrain, player, current) is { } aimed
            ? DescribeOutpost(current, aimed.Site, aimed.Part) : null;

    private HudTarget? DescribeOutpost(CaveInventory current, OutpostSite site, int part)
    {
        const string Broken = "It no longer works.";
        return site.Plan.Parts[part].Kind switch
        {
            OutpostPartKind.Crate when !IsSearched(current, site, part) =>
                new(HudTargetKind.Device, "Old crate", [new(HudActionKind.Use, Keys.Name(GameKey.UseDevice), "search")]),
            OutpostPartKind.Crate => Old("crate", "Empty."),
            OutpostPartKind.Bed => Old("bed", "Too damp to sleep in."),
            OutpostPartKind.Heater => Old("heater", Broken),
            OutpostPartKind.Workbench => Old("workbench", Broken),
            OutpostPartKind.Generator => Old("generator", Broken),
            OutpostPartKind.Battery => Old("battery", Broken),
            OutpostPartKind.Junction => Old("junction", Broken),
            OutpostPartKind.Capsule => Wreck("Crashed capsule", "The hatch is open."),
            OutpostPartKind.Section => Wreck("Broken hull", "Torn off by an impact."),
            OutpostPartKind.Engine => Wreck("Burned engine", Broken),
            OutpostPartKind.Tank => Wreck("Burst tank", "Empty."),
            _ => null,
        };

        HudTarget Old(string name, string state) => Wreck($"Old {name}", state);

        HudTarget Wreck(string name, string state) => new(HudTargetKind.Device, name,
            [new(HudActionKind.Take, $"{Keys.Name(GameKey.Build)}, then {Keys.Name(GameKey.Dismantle)}", "take apart for materials")], state);
    }
}
