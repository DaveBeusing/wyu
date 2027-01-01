using System.Collections.Immutable;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay;

public readonly record struct BaseChange(ConstructionStatus Status, ConstructionState Construction, PowerState Power,
    InventoryState Inventory, InventoryLoad? ProjectedLoad = null)
{
    /// <summary>The changed outposts when a part of one was taken down.</summary>
    public OutpostState? Outposts { get; init; }
}

/// <summary>
/// Places and removes blocks together with their power devices, and lays cables between them. Every change covers
/// construction, power and inventory, and a caller can publish them only as one world change.
/// </summary>
public static class BaseOperations
{
    public const double CableMeters = 8;
    private static readonly ImmutableArray<InventoryAmount> CableCost = [new(InventoryItem.Ore, 1)];

    public static BaseChange Place(ConstructionState construction, PowerState power, InventoryState inventory,
        ConstructionTarget target)
    {
        var placed = ConstructionOperations.PlaceAny(construction, inventory, target);
        if (placed.Status != ConstructionStatus.Applied)
            return new(placed.Status, construction, power, inventory, placed.ProjectedLoad);
        if (!ConstructionBlocks.TryGet(target.Type, out var block) || block.Device is not { } kind)
            return new(ConstructionStatus.Applied, placed.Construction, power, placed.Inventory);
        var added = PowerOperations.Add(power, placed.Construction.Blocks[^1].Id, kind, out var changed);
        return added == PowerChangeStatus.Applied
            ? new(ConstructionStatus.Applied, placed.Construction, changed, placed.Inventory)
            : new(Status(added), construction, power, inventory);
    }

    /// <summary>Returns the full cost of the block and its cables, and everything a device holds.</summary>
    public static BaseChange Remove(ConstructionState construction, PowerState power, InventoryState inventory, uint blockId,
        bool allowOverload = false)
    {
        var status = ConstructionOperations.StageRemoval(construction, blockId, out var changed, out var block);
        if (status != ConstructionStatus.Applied)
            return new(status, construction, power, inventory);
        if (block.Device is null)
        {
            var refund = InventoryOperations.Acquire(inventory, block.Cost, allowOverload);
            return refund.Status == InventoryChangeStatus.Applied
                ? new(ConstructionStatus.Applied, changed, power, refund.State, refund.ProjectedLoad)
                : new(ConstructionOperations.InventoryStatus(refund.Status), construction, power, inventory, refund.ProjectedLoad);
        }
        var cables = power.Cables.Count(cable => cable.First == blockId || cable.Second == blockId);
        var removed = PowerOperations.Remove(power, inventory, blockId,
            cables == 0 ? block.Cost : block.Cost.Add(new(InventoryItem.Ore, cables)), allowOverload);
        return removed.Status == PowerChangeStatus.Applied
            ? new(ConstructionStatus.Applied, changed, removed.Power, removed.Inventory, removed.ProjectedLoad)
            : new(Status(removed.Status), construction, power, inventory, removed.ProjectedLoad);
    }

    /// <summary>Lays a cable between the centres of two devices. The caller checks that the way is free.</summary>
    public static BaseChange Connect(ConstructionState construction, PowerState power, InventoryState inventory, uint from, uint to)
    {
        if (!ConstructionOperations.HasTool(inventory))
            return Reject(ConstructionStatus.ToolRequired);
        var connected = PowerOperations.Connect(power, from, to, out var changed);
        if (connected != PowerChangeStatus.Applied)
            return Reject(Status(connected));
        if (!TryGetCenter(construction, from, out var start) || !TryGetCenter(construction, to, out var end))
            return Reject(ConstructionStatus.NotFound);
        if (ConstructionMath.Length(ConstructionMath.Subtract(end, start)) > CableMeters)
            return Reject(ConstructionStatus.CableTooLong);
        var status = ConstructionOperations.Spend(inventory, CableCost, out var paid);
        return status == ConstructionStatus.Applied ? new(status, construction, changed, paid) : Reject(status);

        BaseChange Reject(ConstructionStatus reason) => new(reason, construction, power, inventory);
    }

    public static BaseChange Disconnect(ConstructionState construction, PowerState power, InventoryState inventory, uint from,
        uint to, bool allowOverload = false)
    {
        if (!ConstructionOperations.HasTool(inventory))
            return new(ConstructionStatus.ToolRequired, construction, power, inventory);
        var status = Status(PowerOperations.Disconnect(power, from, to, out var changed));
        if (status != ConstructionStatus.Applied)
            return new(status, construction, power, inventory);
        var refund = InventoryOperations.Acquire(inventory, CableCost, allowOverload);
        return refund.Status == InventoryChangeStatus.Applied
            ? new(ConstructionStatus.Applied, construction, changed, refund.State, refund.ProjectedLoad)
            : new(ConstructionOperations.InventoryStatus(refund.Status), construction, power, inventory, refund.ProjectedLoad);
    }

    /// <summary>True if every device has its block and every device block has its device.</summary>
    public static bool Matches(ConstructionState construction, PowerState power)
    {
        var devices = 0;
        foreach (var block in construction.Blocks)
        {
            if (!ConstructionBlocks.TryGet(block.Type, out var definition) || definition.Device is not { } kind)
                continue;
            if (!power.TryGetDevice(block.Id, out var device) || device.Kind != kind)
                return false;
            devices++;
        }
        return devices == power.Devices.Length;
    }

    /// <summary>The point of a device where its cables end.</summary>
    public static bool TryGetCenter(ConstructionState construction, uint id, out PlanetVector center)
    {
        center = default;
        if (!construction.TryGetBlock(id, out var block) || !construction.TryGetAnchor(block.AnchorId, out var anchor))
            return false;
        center = block.Box(anchor).Center;
        return true;
    }

    private static ConstructionStatus Status(PowerChangeStatus status) => status switch
    {
        PowerChangeStatus.Applied => ConstructionStatus.Applied,
        PowerChangeStatus.NotFound => ConstructionStatus.NotFound,
        PowerChangeStatus.Limit => ConstructionStatus.PowerLimit,
        PowerChangeStatus.AlreadyConnected => ConstructionStatus.AlreadyConnected,
        PowerChangeStatus.OverloadConfirmation => ConstructionStatus.OverloadConfirmation,
        PowerChangeStatus.CapacityExceeded => ConstructionStatus.CapacityExceeded,
        PowerChangeStatus.SaveBudget => ConstructionStatus.SaveBudget,
        _ => ConstructionStatus.Invalid
    };
}
