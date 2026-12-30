using System.Collections.Immutable;

namespace WorldsYetUnseen.Gameplay;

/// <summary>What a workbench makes. Saves hold these numbers, so a recipe never changes its number.</summary>
public enum WorkbenchRecipe : byte
{
    None = 0,
    Chest = 1,
    ScannerModule = 2,
    DigModule = 3
}

/// <param name="Energy">Work for one piece in the unit of <see cref="PowerRules"/>.</param>
/// <param name="Cost">Material for one piece.</param>
public readonly record struct WorkbenchRecipeDefinition(InventoryItem Product, int Energy, ImmutableArray<InventoryAmount> Cost);

/// <summary>Starting values of the first recipes.</summary>
public static class WorkbenchRecipes
{
    private static readonly WorkbenchRecipeDefinition Chest = new(InventoryItem.Chest, 2 * PowerRules.KilowattHour / 5,
        [new(InventoryItem.Metal, 4), new(InventoryItem.Stone, 5)]);
    private static readonly WorkbenchRecipeDefinition ScannerModule = new(InventoryItem.ScannerModule, 4 * PowerRules.KilowattHour / 5,
        [new(InventoryItem.Metal, 6), new(InventoryItem.Coal, 4)]);
    private static readonly WorkbenchRecipeDefinition DigModule = new(InventoryItem.DigModule, PowerRules.KilowattHour,
        [new(InventoryItem.Metal, 8), new(InventoryItem.Coal, 6)]);

    public static ImmutableArray<WorkbenchRecipe> All { get; } = [WorkbenchRecipe.Chest, WorkbenchRecipe.ScannerModule, WorkbenchRecipe.DigModule];

    public static bool TryGet(WorkbenchRecipe recipe, out WorkbenchRecipeDefinition definition)
    {
        definition = recipe switch
        {
            WorkbenchRecipe.Chest => Chest,
            WorkbenchRecipe.ScannerModule => ScannerModule,
            WorkbenchRecipe.DigModule => DigModule,
            _ => default
        };
        return definition.Energy != 0;
    }

    /// <summary>Work for one piece, or zero without a recipe.</summary>
    internal static int EnergyOf(WorkbenchRecipe recipe) => TryGet(recipe, out var definition) ? definition.Energy : 0;
}

/// <summary>
/// Orders at a workbench. The material of a piece leaves the carried inventory with the order and stays with the
/// piece until it is finished, so an order can always be returned in full.
/// </summary>
public static class WorkbenchOperations
{
    /// <summary>Orders all pieces or none. A workbench holds one recipe until its last piece is taken.</summary>
    public static PowerChange Order(PowerState power, InventoryState inventory, uint id, WorkbenchRecipe recipe, int pieces)
    {
        if (Find(power, id, out var device) is { } refusal)
            return new(refusal, power, inventory);
        if (pieces <= 0 || !WorkbenchRecipes.TryGet(recipe, out var definition))
            return new(PowerChangeStatus.Invalid, power, inventory);
        if (device.Recipe != WorkbenchRecipe.None && device.Recipe != recipe)
            return new(PowerChangeStatus.OtherRecipe, power, inventory);
        if (pieces > PowerRules.WorkbenchPieces - device.Input - device.Output)
            return new(PowerChangeStatus.NothingFits, power, inventory);
        return ConstructionOperations.Spend(inventory, Multiply(definition.Cost, pieces), out var paid) switch
        {
            ConstructionStatus.Applied => new(PowerChangeStatus.Applied, PowerOperations.Replace(power, device,
                device with { Recipe = recipe, Input = (byte)(device.Input + pieces) }), paid),
            ConstructionStatus.Invalid => new(PowerChangeStatus.Invalid, power, inventory),
            ConstructionStatus.SaveBudget => new(PowerChangeStatus.SaveBudget, power, inventory),
            _ => new(PowerChangeStatus.MissingMaterial, power, inventory)
        };
    }

    /// <summary>Returns the material of up to <paramref name="pieces"/> unfinished pieces. Finished pieces stay. The piece in work goes
    /// last, and only then its progress is lost.</summary>
    public static PowerChange Cancel(PowerState power, InventoryState inventory, uint id, int pieces = int.MaxValue,
        bool allowOverload = false)
    {
        if (Find(power, id, out var device) is { } refusal)
            return new(refusal, power, inventory);
        if (pieces <= 0)
            return new(PowerChangeStatus.Invalid, power, inventory);
        var left = Math.Max(0, device.Input - pieces);
        return device.Input == 0 ? new(PowerChangeStatus.NothingFits, power, inventory) :
            PowerOperations.Finish(power, inventory,
                PowerOperations.Replace(power, device, Emptied(device with { Energy = left == 0 ? 0 : device.Energy, Input = (byte)left })),
                InventoryOperations.Acquire(inventory, Material(device with { Input = (byte)(device.Input - left) }), allowOverload));
    }

    /// <summary>Material of the unfinished pieces.</summary>
    internal static ImmutableArray<InventoryAmount> Material(in PowerDevice device) =>
        device.Input != 0 && WorkbenchRecipes.TryGet(device.Recipe, out var definition) ? Multiply(definition.Cost, device.Input) : [];

    /// <summary>A workbench without pieces is free for another recipe.</summary>
    internal static PowerDevice Emptied(PowerDevice device) =>
        device.Input == 0 && device.Output == 0 ? device with { Recipe = WorkbenchRecipe.None } : device;

    private static PowerChangeStatus? Find(PowerState power, uint id, out PowerDevice device) =>
        !power.TryGetDevice(id, out device) ? PowerChangeStatus.NotFound :
        device.Kind != PowerDeviceKind.Workbench || !PowerOperations.CanEdit(power) ? PowerChangeStatus.Invalid : null;

    private static ImmutableArray<InventoryAmount> Multiply(ImmutableArray<InventoryAmount> cost, int pieces) =>
        [.. cost.Select(amount => amount with { Quantity = amount.Quantity * pieces })];
}
