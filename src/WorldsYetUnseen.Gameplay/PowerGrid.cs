using System.Collections.Immutable;

namespace WorldsYetUnseen.Gameplay;

/// <param name="Network">Lowest device ID in the same network.</param>
/// <param name="Watts">Positive for supply to the network, negative for use.</param>
public readonly record struct PowerFlow(uint Id, uint Network, int Watts);

/// <param name="Battery">Positive while batteries discharge, negative while they charge.</param>
/// <param name="Stored">Battery charge in the unit of <see cref="PowerRules"/>.</param>
public readonly record struct PowerNetwork(uint Id, int Generation, int Demand, int Supplied, int Battery,
    long Stored, long Capacity)
{
    public bool IsShort => Supplied < Demand;
}

public sealed record PowerReading(ImmutableArray<PowerFlow> Devices, ImmutableArray<PowerNetwork> Networks);

/// <summary>
/// Balances every cable network once per simulation step. Generators serve the consumers first and charge batteries
/// with the rest. Batteries fill a gap. In a shortage all consumers get the same share of their demand.
/// </summary>
public static class PowerGrid
{
    /// <summary>Runs whole steps. Any split into calls gives the same devices. An idle supply is returned unchanged.</summary>
    public static PowerState Advance(PowerState state, int steps)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentOutOfRangeException.ThrowIfNegative(steps);
        var count = state.Devices.Length;
        if (steps == 0 || state.Cables.IsEmpty && !state.Devices.Any(static device => device is { Kind: PowerDeviceKind.Heater, Energy: > 0 }))
            return state;

        Span<PowerDevice> devices = stackalloc PowerDevice[PowerState.MaximumDevices];
        Span<int> networks = stackalloc int[PowerState.MaximumDevices];
        Span<int> order = stackalloc int[PowerState.MaximumDevices];
        Span<int> flows = stackalloc int[PowerState.MaximumDevices];
        devices = devices[..count];
        state.Devices.CopyTo(devices);
        FindNetworks(state, networks[..count], order[..count]);
        var changed = false;
        while (steps-- > 0)
        {
            var moved = false;
            for (var start = 0; start < count;)
            {
                var end = NetworkEnd(networks, order, start, count);
                // A device without a cable partner can neither supply nor use anything.
                if (end - start > 1)
                {
                    var network = Step(devices, order[start..end], flows);
                    moved |= network.Supplied != 0 || network.Battery != 0;
                }
                start = end;
            }
            moved |= Cool(devices);
            // Without any flow the next step has the same inputs.
            if (!moved)
                break;
            changed = true;
        }
        return changed ? state with { Revision = checked(state.Revision + 1), Devices = [.. devices] } : state;
    }

    /// <summary>Heat is lost with and without power. More than the full heat is not kept.</summary>
    private static bool Cool(Span<PowerDevice> devices)
    {
        var cooled = false;
        foreach (ref var device in devices)
        {
            if (device is not { Kind: PowerDeviceKind.Heater, Energy: > 0 })
                continue;
            device = device with { Energy = Math.Clamp(device.Energy - PowerRules.HeaterLossWatts, 0, PowerRules.HeaterCapacity) };
            cooled = true;
        }
        return cooled;
    }

    /// <summary>The flows of the next step, without running it.</summary>
    public static PowerReading Read(PowerState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var count = state.Devices.Length;
        var devices = state.Devices.ToArray();
        var networks = new int[count];
        var order = new int[count];
        var flows = new int[count];
        FindNetworks(state, networks, order);
        var readings = ImmutableArray.CreateBuilder<PowerNetwork>();
        for (var start = 0; start < count;)
        {
            var end = NetworkEnd(networks, order, start, count);
            readings.Add(Step(devices, order.AsSpan(start..end), flows));
            start = end;
        }
        var result = ImmutableArray.CreateBuilder<PowerFlow>(count);
        for (var i = 0; i < count; i++)
            result.Add(new(state.Devices[i].Id, state.Devices[networks[i]].Id, flows[i]));
        return new(result.MoveToImmutable(), readings.ToImmutable());
    }

    private static PowerNetwork Step(Span<PowerDevice> devices, ReadOnlySpan<int> members, Span<int> flows)
    {
        long generation = 0, demand = 0, charge = 0, room = 0, stored = 0;
        var batteries = 0;
        foreach (var index in members)
        {
            ref readonly var device = ref devices[index];
            switch (device.Kind)
            {
                case PowerDeviceKind.FuelGenerator:
                    generation += Available(device);
                    break;
                case PowerDeviceKind.Battery:
                    batteries++;
                    stored += device.Energy;
                    charge += Charge(device);
                    room += Room(device);
                    break;
                case PowerDeviceKind.Smelter or PowerDeviceKind.Workbench or PowerDeviceKind.Heater or
                    PowerDeviceKind.WallLamp or PowerDeviceKind.FloorLamp:
                    demand += Demand(device);
                    break;
            }
        }

        var direct = Math.Min(generation, demand);
        var discharged = Math.Min(demand - direct, charge);
        var charged = Math.Min(generation - direct, room);
        var generated = new Split(direct + charged, generation);
        var supplied = new Split(direct + discharged, demand);
        var given = new Split(discharged, charge);
        var taken = new Split(charged, room);
        foreach (var index in members)
        {
            ref var device = ref devices[index];
            var flow = 0;
            switch (device.Kind)
            {
                case PowerDeviceKind.FuelGenerator:
                    flow = generated.Next(Available(device));
                    // Coal is lit only when the rest of the last piece is not enough.
                    device = flow <= device.Energy ? device with { Energy = device.Energy - flow } :
                        device with { Energy = device.Energy + PowerRules.CoalEnergy - flow, Input = (byte)(device.Input - 1) };
                    break;
                case PowerDeviceKind.Battery:
                    flow = given.Next(Charge(device)) - taken.Next(Room(device));
                    device = device with { Energy = device.Energy - flow };
                    break;
                case PowerDeviceKind.Smelter:
                    flow = -supplied.Next(Demand(device));
                    var progress = device.Energy - flow;
                    // The ore stays in the smelter until its metal is finished.
                    device = progress < PowerRules.MetalEnergy ? device with { Energy = progress } :
                        device with
                        {
                            Energy = 0,
                            Input = (byte)(device.Input - PowerRules.OrePerMetal),
                            Output = (byte)(device.Output + 1)
                        };
                    break;
                case PowerDeviceKind.Workbench:
                    flow = -supplied.Next(Demand(device));
                    var work = device.Energy - flow;
                    device = device.Input == 0 || work < WorkbenchRecipes.EnergyOf(device.Recipe) ? device with { Energy = work } :
                        device with { Energy = 0, Input = (byte)(device.Input - 1), Output = (byte)(device.Output + 1) };
                    break;
                case PowerDeviceKind.Heater:
                    flow = -supplied.Next(Demand(device));
                    device = device with { Energy = device.Energy - flow };
                    break;
                case PowerDeviceKind.WallLamp or PowerDeviceKind.FloorLamp:
                    // Light is gone at once, so a lamp keeps nothing.
                    flow = -supplied.Next(Demand(device));
                    break;
            }
            flows[index] = flow;
        }
        return new(devices[members[0]].Id, (int)(direct + charged), (int)demand, (int)(direct + discharged),
            (int)(discharged - charged), stored, (long)batteries * PowerRules.BatteryCapacity);
    }

    private static int Available(in PowerDevice device) =>
        device.Input > 0 ? PowerRules.GeneratorWatts : Math.Min(PowerRules.GeneratorWatts, device.Energy);

    private static int Charge(in PowerDevice device) => Math.Min(PowerRules.BatteryWatts, device.Energy);

    private static int Room(in PowerDevice device) =>
        Math.Min(PowerRules.BatteryWatts, PowerRules.BatteryCapacity - device.Energy);

    private static int Demand(in PowerDevice device) => device.Kind switch
    {
        PowerDeviceKind.Heater => device.Input == 0 ? PowerRules.HeaterWatts : 0,
        PowerDeviceKind.WallLamp => device.Input == 0 ? LampRules.Wall.Watts : 0,
        PowerDeviceKind.FloorLamp => device.Input == 0 ? LampRules.Floor.Watts : 0,
        PowerDeviceKind.Workbench => device.Input == 0 ? 0 : Math.Min(PowerRules.WorkbenchWatts, WorkbenchRecipes.EnergyOf(device.Recipe) - device.Energy),
        _ => device.Input >= PowerRules.OrePerMetal && device.Output < PowerRules.MetalCapacity
            ? Math.Min(PowerRules.SmelterWatts, PowerRules.MetalEnergy - device.Energy) : 0
    };

    /// <summary>Divides a total in proportion to the limits. The parts add up exactly and none exceeds its limit.</summary>
    private struct Split(long total, long limits)
    {
        private long _limit;
        private long _given;

        internal int Next(int limit)
        {
            if (limit == 0)
                return 0;
            _limit += limit;
            var given = total * _limit / limits;
            var part = given - _given;
            _given = given;
            return (int)part;
        }
    }

    // Writes the lowest member index of every device's network and the device indices grouped by network.
    private static void FindNetworks(PowerState state, Span<int> networks, Span<int> order)
    {
        for (var i = 0; i < networks.Length; i++)
            networks[i] = i;
        foreach (var cable in state.Cables)
        {
            var first = Root(networks, state.DeviceIndex(cable.First));
            var second = Root(networks, state.DeviceIndex(cable.Second));
            networks[Math.Max(first, second)] = Math.Min(first, second);
        }
        // A parent always has a lower index, so one ascending pass resolves every chain.
        Span<int> next = stackalloc int[PowerState.MaximumDevices];
        next.Clear();
        for (var i = 0; i < networks.Length; i++)
        {
            networks[i] = networks[networks[i]];
            next[networks[i]]++;
        }
        var start = 0;
        for (var i = 0; i < networks.Length; i++)
            (next[i], start) = (start, start + next[i]);
        for (var i = 0; i < networks.Length; i++)
            order[next[networks[i]]++] = i;
    }

    private static int Root(ReadOnlySpan<int> networks, int index)
    {
        while (networks[index] != index)
            index = networks[index];
        return index;
    }

    private static int NetworkEnd(ReadOnlySpan<int> networks, ReadOnlySpan<int> order, int start, int count)
    {
        var end = start + 1;
        while (end < count && networks[order[end]] == networks[order[start]])
            end++;
        return end;
    }
}
