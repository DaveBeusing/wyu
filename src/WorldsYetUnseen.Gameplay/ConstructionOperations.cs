using System.Collections.Immutable;

namespace WorldsYetUnseen.Gameplay;

public enum ConstructionStatus
{
    Applied,
    Invalid,
    Limit,
    Overlap,
    ToolRequired,
    InsufficientOre,
    OverloadConfirmation,
    CapacityExceeded,
    SaveBudget,
    NotFound,
    InsufficientMetal,
    PowerLimit,
    AlreadyConnected,
    CableTooLong,
    InsufficientStone
}

public readonly record struct ConstructionChange(ConstructionStatus Status, ConstructionState Construction,
    InventoryState Inventory, InventoryLoad? ProjectedLoad = null);

/// <summary>
/// Stages blocks without a power device and their cost. A caller can publish both only as one world change.
/// <see cref="BaseOperations"/> also handles blocks that carry a device.
/// </summary>
public static class ConstructionOperations
{
    public static ConstructionChange Place(ConstructionState construction, InventoryState inventory, ConstructionTarget target) =>
        ConstructionBlocks.TryGet(target.Type, out var block) && block.Device is null
            ? PlaceAny(construction, inventory, target) : Reject(construction, inventory, ConstructionStatus.Invalid);

    /// <summary>The caller adds the power device of the block.</summary>
    internal static ConstructionChange PlaceAny(ConstructionState construction, InventoryState inventory, ConstructionTarget target)
    {
        if (!CanEdit(construction) || !target.Anchor.IsValidFrame() || !target.TryGetGridBounds(out var bounds) ||
            !ConstructionBlocks.TryGet(target.Type, out var definition))
            return Reject(construction, inventory, ConstructionStatus.Invalid);
        if (!HasTool(inventory))
            return Reject(construction, inventory, ConstructionStatus.ToolRequired);

        var newAnchor = target.Anchor.Id == 0;
        var idsNeeded = newAnchor ? 2u : 1u;
        if (construction.Blocks.Length == ConstructionState.MaximumBlocks ||
            newAnchor && construction.Anchors.Length == ConstructionState.MaximumAnchors ||
            construction.NextId > uint.MaxValue - idsNeeded)
            return Reject(construction, inventory, ConstructionStatus.Limit);
        if (!newAnchor && (!construction.TryGetAnchor(target.Anchor.Id, out var existing) || existing != target.Anchor))
            return Reject(construction, inventory, ConstructionStatus.NotFound);
        if (construction.Intersects(target.Anchor, bounds))
            return Reject(construction, inventory, ConstructionStatus.Overlap);

        var spent = Spend(inventory, definition.Cost, out var paid);
        if (spent != ConstructionStatus.Applied)
            return Reject(construction, inventory, spent);

        var anchor = newAnchor ? target.Anchor with { Id = construction.NextId } : target.Anchor;
        var block = target.Block(construction.NextId + idsNeeded - 1, anchor.Id);
        var changed = construction with
        {
            Revision = construction.Revision + 1,
            NextId = construction.NextId + idsNeeded,
            Anchors = newAnchor ? construction.Anchors.Add(anchor) : construction.Anchors,
            Blocks = construction.Blocks.Add(block)
        };
        return new(ConstructionStatus.Applied, changed, paid);
    }

    public static ConstructionChange Remove(ConstructionState construction, InventoryState inventory, uint blockId,
        bool allowOverload = false)
    {
        var status = StageRemoval(construction, inventory, blockId, out var changed, out var definition);
        if (status == ConstructionStatus.Applied && definition.Device is not null)
            status = ConstructionStatus.Invalid;
        if (status != ConstructionStatus.Applied)
            return Reject(construction, inventory, status);
        var refund = InventoryOperations.Acquire(inventory, definition.Cost, allowOverload);
        return refund.Status == InventoryChangeStatus.Applied
            ? new(ConstructionStatus.Applied, changed, refund.State, refund.ProjectedLoad)
            : new(InventoryStatus(refund.Status), construction, inventory, refund.ProjectedLoad);
    }

    /// <summary>Takes a block out of the construction. The caller returns its cost and removes its device.</summary>
    internal static ConstructionStatus StageRemoval(ConstructionState construction, InventoryState inventory, uint blockId,
        out ConstructionState changed, out ConstructionBlockDefinition definition)
    {
        changed = construction;
        definition = default;
        if (!CanEdit(construction))
            return ConstructionStatus.Invalid;
        if (!HasTool(inventory))
            return ConstructionStatus.ToolRequired;
        if (!construction.TryGetBlock(blockId, out var block))
            return ConstructionStatus.NotFound;
        if (!block.TryGetGridBounds(out _) || !ConstructionBlocks.TryGet(block.Type, out definition) ||
            !construction.TryGetAnchor(block.AnchorId, out var anchor))
            return ConstructionStatus.Invalid;

        var blocks = construction.Blocks.Remove(block);
        var keepAnchor = blocks.Any(other => other.AnchorId == block.AnchorId);
        changed = construction with { Revision = construction.Revision + 1, Blocks = blocks };
        if (!keepAnchor)
            changed = changed with { Anchors = construction.Anchors.Remove(anchor) };
        return ConstructionStatus.Applied;
    }

    /// <summary>Takes every amount from the carried items or none.</summary>
    internal static ConstructionStatus Spend(InventoryState inventory, ImmutableArray<InventoryAmount> cost, out InventoryState paid)
    {
        paid = inventory;
        foreach (var (item, quantity) in cost)
        {
            var spent = InventoryOperations.Spend(paid, item, quantity);
            if (spent.Status != InventoryChangeStatus.Applied)
            {
                paid = inventory;
                return spent.Status != InventoryChangeStatus.NothingFits ? InventoryStatus(spent.Status) :
                    item switch
                    {
                        InventoryItem.Metal => ConstructionStatus.InsufficientMetal,
                        InventoryItem.Stone => ConstructionStatus.InsufficientStone,
                        _ => ConstructionStatus.InsufficientOre
                    };
            }
            paid = spent.State;
        }
        return ConstructionStatus.Applied;
    }

    internal static bool HasTool(InventoryState inventory) =>
        inventory.Equipped.Any(static stack => stack is { Item: InventoryItem.Tool, Quantity: 1 });

    private static bool CanEdit(ConstructionState state) => state.HasBoundedRecords && state.Revision < ulong.MaxValue;

    private static ConstructionChange Reject(ConstructionState construction, InventoryState inventory, ConstructionStatus status) =>
        new(status, construction, inventory);

    internal static ConstructionStatus InventoryStatus(InventoryChangeStatus status) => status switch
    {
        InventoryChangeStatus.OverloadConfirmation => ConstructionStatus.OverloadConfirmation,
        InventoryChangeStatus.CapacityExceeded => ConstructionStatus.CapacityExceeded,
        InventoryChangeStatus.SaveBudget => ConstructionStatus.SaveBudget,
        _ => ConstructionStatus.Invalid
    };
}
