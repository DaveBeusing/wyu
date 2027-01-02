using System.Globalization;
using System.Text;
using WorldsYetUnseen.Gameplay;
using WorldsYetUnseen.Interface;

namespace WorldsYetUnseen.Client;

/// <summary>What the display shows about a device in view, as text and as values.</summary>
internal static class DeviceTarget
{
    internal static HudTarget Read(PowerState power, PowerDevice device, KeyBindings keys, string? room)
    {
        var reading = PowerGrid.Read(power);
        var flow = reading.Devices.First(candidate => candidate.Id == device.Id);
        var network = reading.Networks.First(candidate => candidate.Id == flow.Network);
        var text = new StringBuilder();
        switch (device.Kind)
        {
            case PowerDeviceKind.FuelGenerator:
                text.Append(FormattableString.Invariant(
                    $"Supplies {DeviceWork.Kilowatts(flow.Watts)} of {DeviceWork.Kilowatts(PowerRules.GeneratorWatts)} kW\nCoal {device.Input}/{PowerRules.CoalCapacity} · {DeviceWork.KilowattHours(device.Energy + (long)device.Input * PowerRules.CoalEnergy)} kWh left\n"));
                break;
            case PowerDeviceKind.Battery:
                text.Append(FormattableString.Invariant($"{DeviceWork.KilowattHours(device.Energy)}/{DeviceWork.KilowattHours(PowerRules.BatteryCapacity)} kWh · "))
                    .Append(flow.Watts == 0 ? "idle" : FormattableString.Invariant($"{(flow.Watts > 0 ? "supplies" : "charges with")} {DeviceWork.Kilowatts(Math.Abs(flow.Watts))} kW")).Append('\n');
                break;
            case PowerDeviceKind.Smelter:
                text.Append(FormattableString.Invariant(
                    $"Uses {DeviceWork.Kilowatts(-flow.Watts)} of {DeviceWork.Kilowatts(PowerRules.SmelterWatts)} kW\nOre {device.Input}/{PowerRules.OreCapacity} · metal {device.Output}/{PowerRules.MetalCapacity} · next {100L * device.Energy / PowerRules.MetalEnergy} %\n"));
                break;
            case PowerDeviceKind.Workbench:
                text.Append(FormattableString.Invariant($"Uses {DeviceWork.Kilowatts(-flow.Watts)} of {DeviceWork.Kilowatts(PowerRules.WorkbenchWatts)} kW\n{DeviceWork.DescribeOrder(device)}\n"));
                break;
            case PowerDeviceKind.Heater:
                text.Append(device.Input != 0 ? "Off" : FormattableString.Invariant($"Uses {DeviceWork.Kilowatts(-flow.Watts)} of {DeviceWork.Kilowatts(PowerRules.HeaterWatts)} kW"))
                    .Append(FormattableString.Invariant($"\nHeat {Math.Floor(100 * RoomHeat.Level(device)):0} %\n{(room is null ? "" : $"{room}\n")}"));
                break;
            case PowerDeviceKind.WallLamp or PowerDeviceKind.FloorLamp:
                text.Append(device.Input != 0 ? "Off\n" : FormattableString.Invariant(
                    $"Uses {DeviceWork.Kilowatts(-flow.Watts)} of {DeviceWork.Kilowatts(LampRules.Of(device.Kind)!.Watts)} kW\nLight {Math.Floor(100 * BaseLamps.LevelOf(device, flow)):0} %\n"));
                break;
        }
        if (!power.Cables.Any(cable => cable.First == device.Id || cable.Second == device.Id))
            text.Append(FormattableString.Invariant($"Not connected. Press {keys.Name(GameKey.Build)}, then {keys.Name(GameKey.Cable)} to lay a cable."));
        else
        {
            text.Append(FormattableString.Invariant($"\nNetwork: {DeviceWork.Kilowatts(network.Generation)} kW made · {DeviceWork.Kilowatts(network.Supplied)} kW used"));
            if (network.Capacity != 0)
                text.Append(FormattableString.Invariant($"\nStored {DeviceWork.KilowattHours(network.Stored)}/{DeviceWork.KilowattHours(network.Capacity)} kWh"));
            if (network.IsShort)
                text.Append(FormattableString.Invariant($"\nPOWER SHORTAGE: {DeviceWork.Kilowatts(network.Demand - network.Supplied)} kW missing"));
        }
        return new(HudTargetKind.Device, DeviceWork.CapitalName(device.Kind), device.Kind switch
        {
            PowerDeviceKind.FuelGenerator => [Use("add coal"), Take("take coal")],
            PowerDeviceKind.Smelter => [Use("add ore"), Take("take metal or ore")],
            PowerDeviceKind.Workbench => [Use("recipes"), Take("take finished")],
            PowerDeviceKind.Heater or PowerDeviceKind.WallLamp or PowerDeviceKind.FloorLamp => [Use(device.Input == 0 ? "switch off" : "switch on")],
            _ => [],
        }, text.ToString(), ReadValues(power, device, keys, room, flow, network));

        HudAction Use(string label) => new(HudActionKind.Use, keys.Name(GameKey.UseDevice), label);
        HudAction Take(string label) => new(HudActionKind.Take, $"{keys.Name(GameKey.Second)}+{keys.Name(GameKey.UseDevice)}", label);
    }

    /// <summary>The same values for a view with bars. The own values come first, then the network.</summary>
    private static HudReading ReadValues(PowerState power, PowerDevice device, KeyBindings keys, string? room, PowerFlow flow, PowerNetwork network)
    {
        var connected = DeviceWork.IsConnected(power, device.Id);
        var used = Math.Abs(flow.Watts);
        List<HudBar> bars = [];
        string? state = null;
        switch (device.Kind)
        {
            case PowerDeviceKind.FuelGenerator:
                state = $"Supplies {Of(used, PowerRules.GeneratorWatts)}\n{DeviceWork.KilowattHours(device.Energy + (long)device.Input * PowerRules.CoalEnergy)} kWh left";
                bars.Add(Count("COAL", device.Input, PowerRules.CoalCapacity));
                break;
            case PowerDeviceKind.Battery:
                state = flow.Watts == 0 ? "Idle" : $"{(flow.Watts > 0 ? "Supplies" : "Charges with")} {DeviceWork.Kilowatts(used)} kW";
                bars.Add(Energy("CHARGE", device.Energy, PowerRules.BatteryCapacity));
                break;
            case PowerDeviceKind.Smelter:
                state = $"Uses {Of(used, PowerRules.SmelterWatts)}";
                bars.AddRange([Count("ORE", device.Input, PowerRules.OreCapacity), Count("METAL", device.Output, PowerRules.MetalCapacity),
                    Percent("NEXT", device.Energy / (double)PowerRules.MetalEnergy)]);
                break;
            case PowerDeviceKind.Workbench:
                state = $"{(device.Recipe == WorkbenchRecipe.None ? "No order" : DeviceWork.Name(device.Recipe))}\nUses {Of(used, PowerRules.WorkbenchWatts)}";
                if (device.Recipe != WorkbenchRecipe.None)
                    bars.AddRange([Count("FINISHED", device.Output, device.Output + device.Input), Percent("NEXT", DeviceWork.Progress(device) / 100d)]);
                break;
            case PowerDeviceKind.Heater:
                state = (device.Input != 0 ? "Off" : $"Uses {Of(used, PowerRules.HeaterWatts)}") + (string.IsNullOrEmpty(room) ? "" : $"\n{room}");
                bars.Add(Percent("HEAT", RoomHeat.Level(device)));
                break;
            case PowerDeviceKind.WallLamp or PowerDeviceKind.FloorLamp:
                state = device.Input != 0 ? "Off" : $"Uses {Of(used, LampRules.Of(device.Kind)!.Watts)}";
                bars.Add(Percent("LIGHT", BaseLamps.LevelOf(device, flow)));
                break;
        }
        if (!connected)
            return new(new([.. bars]), state, $"Not connected. Press {keys.Name(GameKey.Build)}, then {keys.Name(GameKey.Cable)} to lay a cable.");
        var stored = network.Capacity == 0 ? default : Energy("STORED", network.Stored, network.Capacity);
        // The charge stands beside a single own value. Made and used always share a row, so that they can be compared.
        if (bars.Count % 2 == 1)
            bars.Add(stored);
        var full = Math.Max(1, Math.Max(network.Generation, network.Demand));
        var strain = network.IsShort ? HudLevel.Warning : HudLevel.Normal;
        bars.AddRange([new("MADE", $"{DeviceWork.Kilowatts(network.Generation)} kW", Share(network.Generation, full)),
            new("USED", $"{DeviceWork.Kilowatts(network.Supplied)} kW", Share(network.Supplied, full), strain)]);
        if (stored != default && !bars.Contains(stored))
            bars.Add(stored);
        return new(new([.. bars]), state, network.IsShort ? $"POWER SHORTAGE: {DeviceWork.Kilowatts(network.Demand - network.Supplied)} kW missing" : null);

        static string Of(int watts, int most) => $"{DeviceWork.Kilowatts(watts)} of {DeviceWork.Kilowatts(most)} kW";
        static float Share(double value, double most) => most <= 0 ? 0 : (float)Math.Clamp(value / most, 0, 1);
        static HudBar Count(string name, int count, int most) => new(name, string.Create(CultureInfo.InvariantCulture, $"{count} / {most}"), Share(count, most));
        static HudBar Percent(string name, double part) => new(name, string.Create(CultureInfo.InvariantCulture, $"{Math.Floor(100 * part):0} %"), Share(part, 1));
        static HudBar Energy(string name, long energy, long most) => new(name, $"{DeviceWork.KilowattHours(energy)}/{DeviceWork.KilowattHours(most)} kWh", Share(energy, most));
    }
}
