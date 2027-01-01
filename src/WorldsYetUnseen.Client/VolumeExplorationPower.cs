using System.Collections.Immutable;
using System.Text;
using Groundwork.Core;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using WorldsYetUnseen.Interface;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    // The supply runs in simulation steps, but one world change a second is enough to show and save it.
    private const int PowerCommitSteps = 60;
    private static readonly ImmutableArray<ConstructionBlockType> BuildTypes =
    [
        ConstructionBlockType.StoneCube, ConstructionBlockType.StoneLong, ConstructionBlockType.FuelGenerator,
        ConstructionBlockType.Battery, ConstructionBlockType.Smelter, ConstructionBlockType.Junction, ConstructionBlockType.Workbench,
        ConstructionBlockType.Heater, ConstructionBlockType.Bed
    ];
    private int _powerSteps;
    private bool _powerShort;
    private uint _cableFrom;
    private long _nextPowerHint;
    private HudTarget? _usableTarget;

    /// <summary>Runs the steps since the last call. They stand still in menus, lists and a closed world.</summary>
    private async Task AdvancePowerAsync(VolumeStreamingCoordinator terrain, CancellationToken token)
    {
        if (_powerSteps < PowerCommitSteps || ReadInventory() is not { } current)
            return;
        var next = slot?.ReadOnly == true ? current.Power : PowerGrid.Advance(current.Power, _powerSteps);
        if (!ReferenceEquals(next, current.Power))
        {
            // A refused commit keeps the steps for the next frame.
            if (!await CommitStateAsync(terrain, current, current with { Power = next }, token).ConfigureAwait(false))
                return;
        }
        _powerSteps = 0;
        // A device without a cable is not short of power. Its own display says that it is not connected.
        var isShort = !next.Cables.IsEmpty && PowerGrid.Read(next).Networks.Any(network => network.IsShort &&
            next.Cables.Any(cable => cable.First == network.Id));
        if (isShort && !_powerShort)
            Notice("Power shortage. Refuel a generator or build another one.", HudTopic.Power, HudSeverity.Warning);
        _powerShort = isShort;
    }

    private async Task<bool> CommitStateAsync(VolumeStreamingCoordinator terrain, CaveInventory current, CaveInventory next, CancellationToken token)
    {
        terrain.BeginTick(await BeginAsync(token).ConfigureAwait(false));
        var cut = await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false);
        if (!CommitInventoryRoot(cut, current, next, token))
            return false;
        KeepBuildPreview(current, next);
        _nextPowerHint = 0;
        return true;
    }

    /// <summary>The shown preview does not depend on the charge or on health, so it stays valid for the next state.</summary>
    private void KeepBuildPreview(CaveInventory current, CaveInventory next)
    {
        if (_buildPreview is { Command: { } command } preview && ReferenceEquals(command.Base, current) &&
            ReferenceEquals(current.Items, next.Items))
            _buildPreview = preview with { Command = command with { Base = next } };
    }

    /// <summary>U puts coal or ore into the device in view. Shift+U takes finished metal, or else the coal or ore.
    /// At a workbench U opens its recipes and Shift+U takes finished pieces. A heater is switched on and off.</summary>
    private async Task<bool> HandlePowerAsync(VolumeStreamingCoordinator terrain, PlanetWalkState player, InputSnapshot input,
        CancellationToken token)
    {
        if (!Keys.Pressed(input, GameKey.UseDevice))
            return false;
        if (await HandleBedAsync(terrain, player, token).ConfigureAwait(false) ||
            await HandleOutpostAsync(terrain, player, token).ConfigureAwait(false))
            return true;
        if (ReadInventory() is not { } current || AimPowerDevice(terrain, player, current) is not { } device)
        {
            Notice("Aim at a device or a bed within 4 m to use it.", HudTopic.Device, HudSeverity.Warning);
            return true;
        }
        if (slot?.ReadOnly == true)
        {
            Notice("This world is read-only.", HudTopic.Device, HudSeverity.Warning);
            return true;
        }
        var take = Keys.Held(input, GameKey.Second);
        if (device.Kind == PowerDeviceKind.Workbench && !take)
        {
            OpenWorkbench(device.Id);
            return true;
        }
        var (change, message) = UsePowerDevice(current, device, take);
        var done = change is { } applied && await CommitStateAsync(terrain, current,
            current with { Power = applied.Power, Items = applied.Inventory, OreApproval = null }, token).ConfigureAwait(false);
        if (change is not null && !done)
            message = "The change was held. Nothing changed. Try again.";
        Notice(message, HudTopic.Device, done ? HudSeverity.Hint : HudSeverity.Warning);
        return true;
    }

    /// <summary>Moves as much as fits. Without a change the message names the reason.</summary>
    internal static (PowerChange? Change, string Message) UsePowerDevice(CaveInventory current, PowerDevice device, bool take)
    {
        if (device.Kind == PowerDeviceKind.Workbench)
            return device.Output == 0 ? (null, "Nothing is finished yet.") :
                TakeFrom(current, device, PowerOperations.OutputOf(device)!.Value, device.Output);
        if (device.Kind == PowerDeviceKind.Heater)
            return PowerOperations.Switch(current.Power, device.Id, out var switched) == PowerChangeStatus.Applied
                ? (new(PowerChangeStatus.Applied, switched, current.Items), $"Heater {(device.Input == 0 ? "off" : "on")}.") : (null, "The heater cannot be switched now.");
        if (device.Kind is not (PowerDeviceKind.FuelGenerator or PowerDeviceKind.Smelter))
            return (null, $"The {DeviceName(device.Kind)} holds no items.");
        var input = device.Kind == PowerDeviceKind.Smelter ? InventoryItem.Ore : InventoryItem.Coal;
        var item = take && device.Output != 0 ? InventoryItem.Metal : input;
        var name = item.ToString().ToLowerInvariant();
        if (!take)
        {
            var filled = PowerOperations.Fill(current.Power, current.Items, device.Id, int.MaxValue);
            if (filled.Status == PowerChangeStatus.Applied)
                return (filled, $"Added {current.Items.Count(item) - filled.Inventory.Count(item)} {name}.");
            return (null, filled.Status == PowerChangeStatus.NothingFits
                ? current.Items.Count(item) == 0 ? $"You carry no {name}." : $"The {DeviceName(device.Kind)} is full."
                : "The device cannot be filled now.");
        }
        var available = item == InventoryItem.Metal ? device.Output : device.Input;
        if (available == 0)
            return (null, $"The {DeviceName(device.Kind)} is empty.");
        return TakeFrom(current, device, item, available);
    }

    private static (PowerChange? Change, string Message) TakeFrom(CaveInventory current, PowerDevice device, InventoryItem item, int available)
    {
        var name = LowerName(item);
        // Take what fits without an overload.
        for (int quantity = available; quantity > 0; quantity--)
        {
            var taken = PowerOperations.Take(current.Power, current.Items, device.Id, item, quantity);
            if (taken.Status == PowerChangeStatus.Applied)
                return (taken, $"Took {quantity} {name}.{(quantity < available ? $" {available - quantity} stay, your load is full." : "")}");
            if (taken.Status is not (PowerChangeStatus.OverloadConfirmation or PowerChangeStatus.CapacityExceeded or
                PowerChangeStatus.SaveBudget))
                return (null, "Nothing can be taken now.");
        }
        return (null, "Your load is full. Make room first.");
    }

    private PowerDevice? AimPowerDevice(VolumeStreamingCoordinator terrain, PlanetWalkState player, CaveInventory current)
    {
        if (current.Power.Devices.IsEmpty)
            return null;
        using var lease = terrain.TryRead();
        return lease is not null && lease.Info == _published && !terrain.Statistics.MovementHeld &&
            current.Power.TryGetDevice(CurrentDismantleTarget(terrain, lease, current.Construction, player), out var device) ? device : null;
    }

    /// <summary>The device or bed in view with its values and keys. It is read five times a second.</summary>
    private HudTarget? FindUsableTarget(VolumeStreamingCoordinator terrain, PlanetWalkState player)
    {
        var now = Environment.TickCount64;
        if (now < _nextPowerHint)
            return _usableTarget;
        _nextPowerHint = now + 200;
        if (ReadInventory() is not { } current || AimPowerDevice(terrain, player, current) is not { } device)
            return _usableTarget = FindBedTarget(terrain, player) ?? FindOutpostTarget(terrain, player);
        var room = device.Kind == PowerDeviceKind.Heater ? DescribeRoom(device.Id) : null;
        var key = (current.Power, device.Id, Keys, room);
        return _usableTarget = _deviceMemo.TryGet(key, out var known) ? known : _deviceMemo.Set(key, ReadPowerDevice(current.Power, device, Keys, room));
    }

    private HudMemo<(PowerState, uint, KeyBindings, string?), HudTarget> _deviceMemo;

    internal static string DescribePowerDevice(PowerState power, PowerDevice device, KeyBindings keys, string? room = null) =>
        HudText.Target(ReadPowerDevice(power, device, keys, room));

    private static HudTarget ReadPowerDevice(PowerState power, PowerDevice device, KeyBindings keys, string? room)
    {
        var reading = PowerGrid.Read(power);
        var flow = reading.Devices.First(candidate => candidate.Id == device.Id);
        var network = reading.Networks.First(candidate => candidate.Id == flow.Network);
        var text = new StringBuilder();
        switch (device.Kind)
        {
            case PowerDeviceKind.FuelGenerator:
                text.Append(FormattableString.Invariant(
                    $"Supplies {Kilowatts(flow.Watts)} of {Kilowatts(PowerRules.GeneratorWatts)} kW\nCoal {device.Input}/{PowerRules.CoalCapacity} · {KilowattHours(device.Energy + (long)device.Input * PowerRules.CoalEnergy)} kWh left\n"));
                break;
            case PowerDeviceKind.Battery:
                text.Append(FormattableString.Invariant($"{KilowattHours(device.Energy)}/{KilowattHours(PowerRules.BatteryCapacity)} kWh · "))
                    .Append(flow.Watts == 0 ? "idle" : FormattableString.Invariant($"{(flow.Watts > 0 ? "supplies" : "charges with")} {Kilowatts(Math.Abs(flow.Watts))} kW")).Append('\n');
                break;
            case PowerDeviceKind.Smelter:
                text.Append(FormattableString.Invariant(
                    $"Uses {Kilowatts(-flow.Watts)} of {Kilowatts(PowerRules.SmelterWatts)} kW\nOre {device.Input}/{PowerRules.OreCapacity} · metal {device.Output}/{PowerRules.MetalCapacity} · next {100L * device.Energy / PowerRules.MetalEnergy} %\n"));
                break;
            case PowerDeviceKind.Workbench:
                text.Append(FormattableString.Invariant($"Uses {Kilowatts(-flow.Watts)} of {Kilowatts(PowerRules.WorkbenchWatts)} kW\n{DescribeOrder(device)}\n"));
                break;
            case PowerDeviceKind.Heater:
                text.Append(device.Input != 0 ? "Off" : FormattableString.Invariant($"Uses {Kilowatts(-flow.Watts)} of {Kilowatts(PowerRules.HeaterWatts)} kW"))
                    .Append(FormattableString.Invariant($"\nHeat {Math.Floor(100 * RoomHeat.Level(device)):0} %\n{(room is null ? "" : $"{room}\n")}"));
                break;
        }
        if (!power.Cables.Any(cable => cable.First == device.Id || cable.Second == device.Id))
            text.Append(FormattableString.Invariant($"Not connected. Press {keys.Name(GameKey.Build)}, then {keys.Name(GameKey.Cable)} to lay a cable."));
        else
        {
            text.Append(FormattableString.Invariant($"\nNetwork: {Kilowatts(network.Generation)} kW made · {Kilowatts(network.Supplied)} kW used"));
            if (network.Capacity != 0)
                text.Append(FormattableString.Invariant($"\nStored {KilowattHours(network.Stored)}/{KilowattHours(network.Capacity)} kWh"));
            if (network.IsShort)
                text.Append(FormattableString.Invariant($"\nPOWER SHORTAGE: {Kilowatts(network.Demand - network.Supplied)} kW missing"));
        }
        var name = DeviceName(device.Kind);
        return new(HudTargetKind.Device, $"{char.ToUpperInvariant(name[0])}{name.AsSpan(1)}", device.Kind switch
        {
            PowerDeviceKind.FuelGenerator => [Use("add coal"), Take("take coal")],
            PowerDeviceKind.Smelter => [Use("add ore"), Take("take metal or ore")],
            PowerDeviceKind.Workbench => [Use("recipes"), Take("take finished")],
            PowerDeviceKind.Heater => [Use(device.Input == 0 ? "switch off" : "switch on")],
            _ => [],
        }, text.ToString());

        HudAction Use(string label) => new(HudActionKind.Use, keys.Name(GameKey.UseDevice), label);
        HudAction Take(string label) => new(HudActionKind.Take, $"{keys.Name(GameKey.Second)}+{keys.Name(GameKey.UseDevice)}", label);
        static string Kilowatts(int watts) => (watts / 1000d).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
        static string KilowattHours(long energy) => ((double)energy / PowerRules.KilowattHour).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>The first C marks a device, the second one lays or removes the cable between both.</summary>
    private BuildCommand? PickCable(CaveInventory current, VolumePublicationInfo terrain, BuildHit? hit, string? hold, ulong input)
    {
        if (!current.Power.TryGetDevice(_cableFrom, out _))
            _cableFrom = 0;
        if (hit is not { BlockId: > 0 } aimed || !current.Power.TryGetDevice(aimed.BlockId, out _))
            Notice(hold ?? "Aim at a generator, battery, smelter, workbench, heater or junction within 4 m.", HudTopic.Build, HudSeverity.Warning);
        else if (_cableFrom == aimed.BlockId)
        {
            _cableFrom = 0;
            Notice("Cable canceled.", HudTopic.Build);
        }
        else if (_cableFrom == 0)
            _cableFrom = aimed.BlockId;
        else
            return new(_buildSession, input, current, terrain, null, 0, false, _cableFrom, aimed.BlockId);
        return null;
    }

    private static BaseChange? PlanCable(VolumeStreamingLease lease, CaveInventory current, BuildCommand command,
        OutpostScene? outposts, out string? hold)
    {
        hold = null;
        var (from, to) = (command.CableFrom, command.CableTo);
        var laid = BaseOperations.Connect(current.Construction, current.Power, current.Items, from, to);
        if (laid.Status == ConstructionStatus.AlreadyConnected)
            return BaseOperations.Disconnect(current.Construction, current.Power, current.Items, from, to, command.AllowOverload);
        if (laid.Status != ConstructionStatus.Applied)
            return laid;
        if (!BaseOperations.TryGetCenter(current.Construction, from, out var start) || !BaseOperations.TryGetCenter(current.Construction, to, out var end))
            return null;
        if (!new ConstructionCollision(current.Construction, outposts?.Boxes()).IsFree(start, end, from, to))
        {
            hold = "Another block is in the way of the cable. Use a junction to lead it around.";
            return null;
        }
        Span<VolumeRayHit> hits = stackalloc VolumeRayHit[1];
        hold = lease.Raycast(start, end, hits).Status switch
        {
            VolumeQueryStatus.Clear => null,
            VolumeQueryStatus.CoverageUnavailable => "Waiting for terrain coverage along the cable.",
            VolumeQueryStatus.BudgetExceeded => "Terrain query held. Move closer and try again.",
            _ => "Terrain is in the way of the cable. Use a junction to lead it around.",
        };
        return hold is null ? laid : null;
    }

    private static string DeviceName(CaveInventory current, uint id) =>
        current.Power.TryGetDevice(id, out var device) ? DeviceName(device.Kind) : "device";

    private static string DeviceName(PowerDeviceKind kind) => kind switch
    {
        PowerDeviceKind.FuelGenerator => "coal generator",
        PowerDeviceKind.Battery => "battery",
        PowerDeviceKind.Smelter => "smelter",
        PowerDeviceKind.Workbench => "workbench",
        PowerDeviceKind.Heater => "heater",
        _ => "junction"
    };

    private static string ItemName(InventoryItem item) => item switch
    {
        InventoryItem.ScannerModule => "Scanner module",
        InventoryItem.DigModule => "Dig module",
        _ => item.ToString()
    };

    private static string LowerName(InventoryItem item) => ItemName(item).ToLowerInvariant();

    private static string BlockName(ConstructionBlockType type) =>
        ConstructionBlocks.TryGet(type, out var block) && block.Device is { } device ? DeviceName(device) :
            type is ConstructionBlockType.Long or ConstructionBlockType.StoneLong ? "long block" : type == ConstructionBlockType.Bed ? "bed" : "cube";

    private static string BlockCost(ConstructionBlockType type) => ConstructionBlocks.TryGet(type, out var block)
        ? string.Join(" + ", block.Cost.Select(static cost => FormattableString.Invariant($"{cost.Quantity} {cost.Item.ToString().ToLowerInvariant()}"))) : "";
}
