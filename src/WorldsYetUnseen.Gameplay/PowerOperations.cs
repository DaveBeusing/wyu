using System.Collections.Immutable;

namespace WorldsYetUnseen.Gameplay;

public enum PowerChangeStatus
{
    Applied,
    Invalid,
    NotFound,
    Limit,
    AlreadyConnected,
    NothingFits,
    OverloadConfirmation,
    CapacityExceeded,
    SaveBudget,
    MissingMaterial,
    OtherRecipe
}

public readonly record struct PowerChange(PowerChangeStatus Status, PowerState Power, InventoryState Inventory,
    InventoryLoad? ProjectedLoad = null);

/// <summary>Stages power and inventory together. A caller can publish them only as one world change.</summary>
public static class PowerOperations
{
    /// <summary>Adds an empty device for a placed construction block.</summary>
    public static PowerChangeStatus Add(PowerState power, uint id, PowerDeviceKind kind, out PowerState changed)
    {
        changed = power;
        var device = new PowerDevice(id, kind);
        var index = power.DeviceIndex(id);
        if (!CanEdit(power) || !device.IsValid() || index >= 0)
            return PowerChangeStatus.Invalid;
        if (power.Devices.Length == PowerState.MaximumDevices)
            return PowerChangeStatus.Limit;
        changed = Next(power) with { Devices = power.Devices.Insert(~index, device) };
        return PowerChangeStatus.Applied;
    }

    /// <summary>
    /// Removes a device with its cables and returns its coal, ore, metal, material and pieces together with the construction refund.
    /// Battery charge, burning coal, heat and unfinished progress are lost.
    /// </summary>
    public static PowerChange Remove(PowerState power, InventoryState inventory, uint id,
        ImmutableArray<InventoryAmount> refund, bool allowOverload = false)
    {
        if (!CanEdit(power) || refund.IsDefault)
            return new(PowerChangeStatus.Invalid, power, inventory);
        if (!power.TryGetDevice(id, out var device))
            return new(PowerChangeStatus.NotFound, power, inventory);
        var returned = refund;
        if (device.Kind == PowerDeviceKind.Workbench)
            returned = returned.AddRange(WorkbenchOperations.Material(device));
        else if (device.Input != 0 && InputOf(device.Kind) is { } input)
            returned = returned.Add(new(input, device.Input));
        if (device.Output != 0)
            returned = returned.Add(new(OutputOf(device)!.Value, device.Output));
        var changed = Next(power) with
        {
            Devices = power.Devices.Remove(device),
            Cables = power.Cables.RemoveAll(cable => cable.First == id || cable.Second == id)
        };
        return returned.IsEmpty ? new(PowerChangeStatus.Applied, changed, inventory) :
            Finish(power, inventory, changed, InventoryOperations.Acquire(inventory, returned, allowOverload));
    }

    public static PowerChangeStatus Connect(PowerState power, uint from, uint to, out PowerState changed)
    {
        changed = power;
        if (!CanEdit(power) || from == to)
            return PowerChangeStatus.Invalid;
        if (power.DeviceIndex(from) < 0 || power.DeviceIndex(to) < 0)
            return PowerChangeStatus.NotFound;
        var cable = Cable(from, to);
        var index = 0;
        while (index < power.Cables.Length && PowerState.Compare(power.Cables[index], cable) < 0)
            index++;
        if (index < power.Cables.Length && power.Cables[index] == cable)
            return PowerChangeStatus.AlreadyConnected;
        if (power.Cables.Length == PowerState.MaximumCables)
            return PowerChangeStatus.Limit;
        changed = Next(power) with { Cables = power.Cables.Insert(index, cable) };
        return PowerChangeStatus.Applied;
    }

    public static PowerChangeStatus Disconnect(PowerState power, uint from, uint to, out PowerState changed)
    {
        changed = power;
        if (!CanEdit(power))
            return PowerChangeStatus.Invalid;
        var cables = power.Cables.Remove(Cable(from, to));
        if (cables.Length == power.Cables.Length)
            return PowerChangeStatus.NotFound;
        changed = Next(power) with { Cables = cables };
        return PowerChangeStatus.Applied;
    }

    /// <summary>Puts up to <paramref name="quantity"/> carried coal into a generator or ore into a smelter.</summary>
    public static PowerChange Fill(PowerState power, InventoryState inventory, uint id, int quantity)
    {
        if (!CanEdit(power) || quantity <= 0)
            return new(PowerChangeStatus.Invalid, power, inventory);
        if (!power.TryGetDevice(id, out var device))
            return new(PowerChangeStatus.NotFound, power, inventory);
        if (InputOf(device.Kind) is not { } item)
            return new(PowerChangeStatus.Invalid, power, inventory);
        var capacity = device.Kind == PowerDeviceKind.Smelter ? PowerRules.OreCapacity : PowerRules.CoalCapacity;
        var moved = Math.Min(Math.Min(quantity, capacity - device.Input), inventory.Count(item));
        return moved == 0 ? new(PowerChangeStatus.NothingFits, power, inventory) :
            Finish(power, inventory, Replace(power, device, device with { Input = (byte)(device.Input + moved) }),
                InventoryOperations.Spend(inventory, item, moved));
    }

    /// <summary>Takes up to <paramref name="quantity"/> coal, ore, metal or finished pieces out of a device.</summary>
    public static PowerChange Take(PowerState power, InventoryState inventory, uint id, InventoryItem item, int quantity,
        bool allowOverload = false)
    {
        if (!CanEdit(power) || quantity <= 0)
            return new(PowerChangeStatus.Invalid, power, inventory);
        if (!power.TryGetDevice(id, out var device))
            return new(PowerChangeStatus.NotFound, power, inventory);
        var output = OutputOf(device) == item;
        if (!output && InputOf(device.Kind) != item)
            return new(PowerChangeStatus.Invalid, power, inventory);
        var moved = Math.Min(quantity, output ? device.Output : device.Input);
        if (moved == 0)
            return new(PowerChangeStatus.NothingFits, power, inventory);
        var changed = output ? WorkbenchOperations.Emptied(device with { Output = (byte)(device.Output - moved) }) :
            device with { Input = (byte)(device.Input - moved) };
        return Finish(power, inventory, Replace(power, device, changed),
            InventoryOperations.Acquire(inventory, [new(item, moved)], allowOverload));
    }

    /// <summary>Switches a heater or a lamp on or off. A new one is on.</summary>
    public static PowerChangeStatus Switch(PowerState power, uint id, out PowerState changed)
    {
        changed = power;
        if (!power.TryGetDevice(id, out var device))
            return PowerChangeStatus.NotFound;
        if (!CanEdit(power) || !HasSwitch(device.Kind))
            return PowerChangeStatus.Invalid;
        changed = Replace(power, device, device with { Input = (byte)(1 - device.Input) });
        return PowerChangeStatus.Applied;
    }

    /// <summary>A device with a switch is off while its input is one. It holds no items.</summary>
    public static bool HasSwitch(PowerDeviceKind kind) => kind is PowerDeviceKind.Heater or PowerDeviceKind.WallLamp or PowerDeviceKind.FloorLamp;

    private static InventoryItem? InputOf(PowerDeviceKind kind) => kind switch
    {
        PowerDeviceKind.FuelGenerator => InventoryItem.Coal,
        PowerDeviceKind.Smelter => InventoryItem.Ore,
        _ => null
    };

    /// <summary>What a device makes, or null.</summary>
    public static InventoryItem? OutputOf(in PowerDevice device) => device.Kind switch
    {
        PowerDeviceKind.Smelter => InventoryItem.Metal,
        PowerDeviceKind.Workbench when WorkbenchRecipes.TryGet(device.Recipe, out var recipe) => recipe.Product,
        _ => null
    };

    private static PowerCable Cable(uint from, uint to) => new(Math.Min(from, to), Math.Max(from, to));

    internal static bool CanEdit(PowerState power) => power.Revision < ulong.MaxValue;

    private static PowerState Next(PowerState power) => power with { Revision = power.Revision + 1 };

    internal static PowerState Replace(PowerState power, PowerDevice before, PowerDevice after) =>
        Next(power) with { Devices = power.Devices.Replace(before, after) };

    internal static PowerChange Finish(PowerState before, InventoryState inventory, PowerState changed, InventoryChange stock) =>
        stock.Status == InventoryChangeStatus.Applied
            ? new(PowerChangeStatus.Applied, changed, stock.State, stock.ProjectedLoad)
            : new(stock.Status switch
            {
                InventoryChangeStatus.NothingFits => PowerChangeStatus.NothingFits,
                InventoryChangeStatus.OverloadConfirmation => PowerChangeStatus.OverloadConfirmation,
                InventoryChangeStatus.CapacityExceeded => PowerChangeStatus.CapacityExceeded,
                InventoryChangeStatus.SaveBudget => PowerChangeStatus.SaveBudget,
                _ => PowerChangeStatus.Invalid
            }, before, inventory, stock.ProjectedLoad);
}
