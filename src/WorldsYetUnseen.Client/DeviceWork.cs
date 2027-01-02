using System.Globalization;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

/// <summary>
/// What the player can do with a device, with the message for each result. Without a change the message names the reason,
/// so a screen can tell beforehand why something is not possible. Nothing here changes the world.
/// </summary>
internal static class DeviceWork
{
    internal static (PowerChange? Change, string Message) Order(PowerState power, InventoryState items, PowerDevice bench, WorkbenchRecipe recipe)
    {
        var ordered = WorkbenchOperations.Order(power, items, bench.Id, recipe, 1);
        return ordered.Status switch
        {
            PowerChangeStatus.Applied => (ordered, $"{Name(recipe)} ordered."),
            PowerChangeStatus.MissingMaterial => (null, "You do not carry enough material."),
            PowerChangeStatus.OtherRecipe => (null, $"The workbench still holds {Name(bench.Recipe).ToLowerInvariant()}. Take or cancel it first."),
            PowerChangeStatus.NothingFits => (null, bench.Output == 0 ? $"The workbench holds up to {PowerRules.WorkbenchPieces} pieces."
                : $"The workbench holds up to {PowerRules.WorkbenchPieces} pieces. Take the finished ones first."),
            _ => (null, "Nothing can be ordered now.")
        };
    }

    internal static (PowerChange? Change, string Message) CancelOrder(PowerState power, InventoryState items, PowerDevice bench)
    {
        if (bench.Input == 0)
            return (null, "There is no order to cancel.");
        // Cancel what fits without an overload, so that a full order never needs a larger bag.
        for (int pieces = bench.Input; pieces > 0; pieces--)
        {
            var canceled = WorkbenchOperations.Cancel(power, items, bench.Id, pieces);
            if (canceled.Status == PowerChangeStatus.Applied)
                return (canceled, pieces == bench.Input ? "Order canceled. Material returned."
                    : $"{pieces} canceled, material returned. {bench.Input - pieces} stay, your load is full.");
            if (canceled.Status is not (PowerChangeStatus.OverloadConfirmation or PowerChangeStatus.CapacityExceeded or PowerChangeStatus.SaveBudget))
                return (null, "The order cannot be canceled now.");
        }
        return (null, "Your load is full. Make room first.");
    }

    /// <summary>Fits the carried module of the recipe, or removes the fitted one.</summary>
    internal static (PowerChange? Change, string Message) FitModule(PowerState power, InventoryState items, WorkbenchRecipe recipe)
    {
        if (!IsModule(recipe, out var module))
            return (null, "Select a module in the list first.");
        var fitted = IsFitted(items, module);
        var stack = (fitted ? items.Equipped : items.Carried).FirstOrDefault(stack => stack.Item == module);
        if (stack.Quantity == 0)
            return (null, $"You carry no {LowerName(module)}.");
        var moved = fitted ? InventoryOperations.Unequip(items, stack.Slot, atWorkbench: true) : InventoryOperations.Equip(items, stack.Slot, atWorkbench: true);
        return moved.Status switch
        {
            InventoryChangeStatus.Applied => (new(PowerChangeStatus.Applied, power, moved.State),
                $"{PackText.Name(module)} {(fitted ? "removed" : "fitted")}. {DescribeModule(module, moved.State)}."),
            InventoryChangeStatus.CapacityExceeded => (null, "No free slot for the module. Make room first."),
            _ => (null, "The module cannot be moved now.")
        };
    }

    /// <summary>Fills, empties or switches the device. It moves as much as fits.</summary>
    internal static (PowerChange? Change, string Message) Use(PowerState power, InventoryState items, PowerDevice device, bool take)
    {
        if (device.Kind == PowerDeviceKind.Workbench)
            return device.Output == 0 ? (null, "Nothing is finished yet.") : Take(power, items, device, PowerOperations.OutputOf(device)!.Value, device.Output);
        if (PowerOperations.HasSwitch(device.Kind))
            return PowerOperations.Switch(power, device.Id, out var switched) == PowerChangeStatus.Applied
                ? (new(PowerChangeStatus.Applied, switched, items), $"{CapitalName(device.Kind)} {(device.Input == 0 ? "off" : "on")}.") : (null, $"The {Name(device.Kind)} cannot be switched now.");
        if (device.Kind is not (PowerDeviceKind.FuelGenerator or PowerDeviceKind.Smelter))
            return (null, $"The {Name(device.Kind)} holds no items.");
        var input = device.Kind == PowerDeviceKind.Smelter ? InventoryItem.Ore : InventoryItem.Coal;
        var item = take && device.Output != 0 ? InventoryItem.Metal : input;
        var name = LowerName(item);
        if (!take)
        {
            var filled = PowerOperations.Fill(power, items, device.Id, int.MaxValue);
            if (filled.Status == PowerChangeStatus.Applied)
                return (filled, $"Added {items.Count(item) - filled.Inventory.Count(item)} {name}.");
            return (null, filled.Status == PowerChangeStatus.NothingFits
                ? items.Count(item) == 0 ? $"You carry no {name}." : $"The {Name(device.Kind)} is full."
                : "The device cannot be filled now.");
        }
        var available = item == InventoryItem.Metal ? device.Output : device.Input;
        return available == 0 ? (null, $"The {Name(device.Kind)} is empty.") : Take(power, items, device, item, available);
    }

    private static (PowerChange? Change, string Message) Take(PowerState power, InventoryState items, PowerDevice device, InventoryItem item, int available)
    {
        // Take what fits without an overload.
        for (var quantity = available; quantity > 0; quantity--)
        {
            var taken = PowerOperations.Take(power, items, device.Id, item, quantity);
            if (taken.Status == PowerChangeStatus.Applied)
                return (taken, $"Took {quantity} {LowerName(item)}.{(quantity < available ? $" {available - quantity} stay, your load is full." : "")}");
            if (taken.Status is not (PowerChangeStatus.OverloadConfirmation or PowerChangeStatus.CapacityExceeded or PowerChangeStatus.SaveBudget))
                return (null, "Nothing can be taken now.");
        }
        return (null, "Your load is full. Make room first.");
    }

    internal static bool IsModule(WorkbenchRecipe recipe, out InventoryItem module)
    {
        module = WorkbenchRecipes.TryGet(recipe, out var definition) ? definition.Product : default;
        return InventoryItems.TryGet(module, out var item) && item.NeedsWorkbench;
    }

    internal static bool IsFitted(InventoryState items, InventoryItem module) => items.Equipped.Any(stack => stack.Item == module);

    /// <summary>What the multitool can do now in the place of a module.</summary>
    internal static string DescribeModule(InventoryItem module, InventoryState items) => module == InventoryItem.DigModule
        ? $"The tool digs {(items.HasDigModule ? "small and large" : "small")} holes"
        : FormattableString.Invariant($"The scanner reaches {OreScanner.ReachOf(items):0} m");

    internal static string DescribeOrder(PowerDevice bench) => bench.Recipe == WorkbenchRecipe.None ? "No order" :
        bench.Input != 0 ? $"{Name(bench.Recipe)}: {bench.Output} finished · {bench.Input} to do · next {Progress(bench)} %"
            : $"{Name(bench.Recipe)}: {bench.Output} finished";

    /// <summary>Finished part of the next piece in percent.</summary>
    internal static int Progress(PowerDevice bench) => WorkbenchRecipes.TryGet(bench.Recipe, out var definition) ? (int)(100L * bench.Energy / definition.Energy) : 0;

    internal static bool IsConnected(PowerState power, uint id) => power.Cables.Any(cable => cable.First == id || cable.Second == id);

    internal static string Name(WorkbenchRecipe recipe) => WorkbenchRecipes.TryGet(recipe, out var definition) ? PackText.Name(definition.Product) : "";

    internal static string Name(PowerDeviceKind kind) => kind switch
    {
        PowerDeviceKind.FuelGenerator => "coal generator",
        PowerDeviceKind.Battery => "battery",
        PowerDeviceKind.Smelter => "smelter",
        PowerDeviceKind.Workbench => "workbench",
        PowerDeviceKind.Heater => "heater",
        PowerDeviceKind.WallLamp => "wall lamp",
        PowerDeviceKind.FloorLamp => "floor lamp",
        _ => "junction"
    };

    internal static string CapitalName(PowerDeviceKind kind)
    {
        var name = Name(kind);
        return $"{char.ToUpperInvariant(name[0])}{name.AsSpan(1)}";
    }

    internal static string LowerName(InventoryItem item) => PackText.Name(item).ToLowerInvariant();

    internal static string Kilowatts(int watts) => (watts / 1000d).ToString("0.0", CultureInfo.InvariantCulture);

    internal static string KilowattHours(long energy) => ((double)energy / PowerRules.KilowattHour).ToString("0.0", CultureInfo.InvariantCulture);
}
