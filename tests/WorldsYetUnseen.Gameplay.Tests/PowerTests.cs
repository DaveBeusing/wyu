using System.Diagnostics;

namespace WorldsYetUnseen.Gameplay.Tests;

internal static class PowerTests
{
    private const uint Generator = 1, Smelter = 2, Battery = 3;

    internal static void StartingValuesGiveTheDocumentedStart()
    {
        var power = Build([new(Generator, PowerDeviceKind.FuelGenerator, Input: 2), new(Smelter, PowerDeviceKind.Smelter, Input: 8)],
            [(Generator, Smelter)]);
        Require(Device(PowerGrid.Advance(power, 11_999), Smelter) is { Output: 3, Input: 2 },
            "Four metal need two pieces of coal and all 200 seconds.");
        Require(Device(PowerGrid.Advance(power, 12_000), Smelter) is { Output: 4, Input: 0, Energy: 0 },
            "Two pieces of coal smelt eight ore into four metal in 200 seconds.");
        Require(Device(PowerGrid.Advance(power, 12_000), Generator) is { Input: 0, Energy: 0 }, "The coal is used up.");

        var buffered = Build([.. power.Devices, new(Battery, PowerDeviceKind.Battery)], [(Generator, Smelter), (Smelter, Battery)]);
        var half = PowerGrid.Advance(buffered, 6_000);
        Require(Device(half, Generator) is { Input: 0, Energy: 0 } &&
                Device(half, Battery).Energy == 4 * PowerRules.KilowattHour && Device(half, Smelter).Output == 2,
            "At full power the coal lasts 100 seconds and half of it charges the battery.");
        Require(PowerGrid.Read(half).Networks is [{ Generation: 0, Supplied: 1_000, Battery: 1_000, IsShort: false }],
            "The battery takes over without any action.");
        var done = PowerGrid.Advance(half, 6_000);
        Require(Device(done, Smelter).Output == 4 && Device(done, Battery).Energy == 0, "The battery finishes the work.");
        Require(ReferenceEquals(PowerGrid.Advance(done, 60), done), "An idle supply publishes nothing.");
    }

    internal static void EveryStepBalancesForAnyCallLengthAndBuildOrder()
    {
        var random = new Random(8);
        for (var world = 0; world < 60; world++)
        {
            var devices = new PowerDevice[random.Next(2, PowerState.MaximumDevices + 1)];
            for (var i = 0; i < devices.Length; i++)
                devices[i] = RandomDevice(random, (uint)(3 * i + 1));
            var cables = new HashSet<(uint, uint)>();
            for (var i = random.Next(PowerState.MaximumCables); i > 0; i--)
            {
                var (a, b) = (devices[random.Next(devices.Length)].Id, devices[random.Next(devices.Length)].Id);
                if (a < b)
                    cables.Add((a, b));
            }
            var first = Build(devices, cables);
            var second = Build([.. devices.Reverse()], cables.Reverse().Select(static cable => (cable.Item2, cable.Item1)));
            Require(first.Devices.SequenceEqual(second.Devices) && first.Cables.SequenceEqual(second.Cables),
                "The build order cannot change the supply.");

            var single = first;
            const int steps = 400;
            for (var i = 0; i < steps; i++)
            {
                var reading = PowerGrid.Read(single);
                var next = PowerGrid.Advance(single, 1);
                Require(next.IsValid(), "A step cannot leave its limits.");
                Require(reading.Devices.Sum(static flow => flow.Watts) == 0, "Supply and use are equal in every step.");
                Require(Energy(next) == Energy(single), "Energy is neither lost nor created.");
                foreach (var network in reading.Networks)
                    Require(!network.IsShort || network.Battery >= 0, "Batteries cannot charge during a shortage.");
                single = next;
            }
            var split = first;
            for (var left = steps; left > 0;)
            {
                var part = Math.Min(left, random.Next(1, 90));
                split = PowerGrid.Advance(split, part);
                left -= part;
            }
            Require(single.Devices.SequenceEqual(split.Devices) &&
                    single.Devices.SequenceEqual(PowerGrid.Advance(first, steps).Devices),
                "Call length and frame rate cannot change the result.");
        }
    }

    internal static void NetworksStaySeparateAndShortageKeepsProgress()
    {
        PowerDevice[] devices =
        [
            new(1, PowerDeviceKind.FuelGenerator, Input: 1), new(2, PowerDeviceKind.Smelter, Input: 40),
            new(3, PowerDeviceKind.Smelter, Input: 40), new(4, PowerDeviceKind.Smelter, Input: 40),
            new(5, PowerDeviceKind.Smelter, Input: 40), new(6, PowerDeviceKind.Junction),
            new(7, PowerDeviceKind.FuelGenerator, Input: 1), new(8, PowerDeviceKind.Smelter, Input: 40)
        ];
        var power = Build(devices, [(1, 6), (6, 2), (6, 3), (6, 4), (6, 5)]);
        var reading = PowerGrid.Read(power);
        Require(reading.Networks is [{ Id: 1, Demand: 4_000, Supplied: 2_000, IsShort: true }, { Id: 7 }, { Id: 8, IsShort: true }],
            "Devices without a cable are not part of a network.");
        Require(reading.Devices.Where(static flow => flow.Id is >= 2 and <= 5).All(static flow => flow.Watts == -500),
            "A shortage affects all consumers alike.");

        var worked = PowerGrid.Advance(power, 100);
        Require(Device(worked, 8) == devices[7] && Device(worked, 7) == devices[6], "Other devices do not move.");
        Applied(PowerOperations.Disconnect(worked, 6, 1, out var cut));
        Require(ReferenceEquals(PowerGrid.Advance(cut, 500), cut) && Device(cut, 2) is { Energy: 50_000, Input: 40 },
            "Without power, progress and material stay.");
        Applied(PowerOperations.Connect(cut, 1, 6, out var joined));
        Require(PowerGrid.Advance(joined, 100).Devices.SequenceEqual(PowerGrid.Advance(power, 200).Devices),
            "Work continues where it stopped.");

        var charging = Build([new(1, PowerDeviceKind.FuelGenerator, Input: 40), new(2, PowerDeviceKind.Battery),
            new(3, PowerDeviceKind.Smelter)], [(1, 2), (2, 3)]);
        var full = PowerGrid.Advance(charging, 20_000);
        Require(Device(full, 2).Energy == PowerRules.BatteryCapacity && Device(full, 1) is { Input: 38, Energy: 0 },
            "A generator burns only what the network takes.");
    }

    internal static void TransfersAndRemovalMoveEveryItemOnce()
    {
        var inventory = Stock(InventoryState.Empty, new(InventoryItem.Coal, 45), new(InventoryItem.Ore, 5));
        var power = Build([new(1, PowerDeviceKind.FuelGenerator), new(2, PowerDeviceKind.Smelter), new(3, PowerDeviceKind.Battery)],
            [(1, 2), (2, 3)]);
        var fueled = Applied(PowerOperations.Fill(power, inventory, 1, 45));
        Require(Device(fueled.Power, 1).Input == 40 && fueled.Inventory.Count(InventoryItem.Coal) == 5,
            "A generator takes only what fits.");
        Unchanged(PowerOperations.Fill(fueled.Power, fueled.Inventory, 1, 1), fueled, PowerChangeStatus.NothingFits);
        Unchanged(PowerOperations.Fill(fueled.Power, fueled.Inventory, 3, 1), fueled, PowerChangeStatus.Invalid);
        Unchanged(PowerOperations.Fill(fueled.Power, fueled.Inventory, 9, 1), fueled, PowerChangeStatus.NotFound);

        var loaded = Applied(PowerOperations.Fill(fueled.Power, fueled.Inventory, 2, 5));
        var worked = loaded with { Power = PowerGrid.Advance(loaded.Power, 4_000) };
        Require(Device(worked.Power, 2) is { Input: 3, Output: 1, Energy: 1_000_000 }, "Ore is used when its metal is done.");
        Unchanged(PowerOperations.Take(worked.Power, worked.Inventory, 2, InventoryItem.Coal, 1), worked, PowerChangeStatus.Invalid);
        var taken = Applied(PowerOperations.Take(worked.Power, worked.Inventory, 2, InventoryItem.Metal, 10));
        Require(taken.Inventory.Count(InventoryItem.Metal) == 1 && Device(taken.Power, 2).Output == 0, "Take moves what is there.");

        var removed = Applied(PowerOperations.Remove(worked.Power, worked.Inventory, 2, [new(InventoryItem.Ore, 16)]));
        Require(removed.Inventory.Count(InventoryItem.Ore) == 19 && removed.Inventory.Count(InventoryItem.Metal) == 1 &&
                removed.Power.Devices.Length == 2 && removed.Power.Cables.IsEmpty && removed.Power.IsValid(),
            "Removal returns the refund, the contents and every cable end.");

        var burdened = worked with { Inventory = Stock(worked.Inventory, new InventoryAmount(InventoryItem.Ore, 70)) };
        var warned = PowerOperations.Remove(burdened.Power, burdened.Inventory, 1, [new(InventoryItem.Ore, 12)]);
        Require(warned is { Status: PowerChangeStatus.CapacityExceeded or PowerChangeStatus.OverloadConfirmation } &&
                ReferenceEquals(warned.Power, burdened.Power) && ReferenceEquals(warned.Inventory, burdened.Inventory),
            "A refused removal changes neither side.");
    }

    internal static void LimitsAndRestoredStatesAreChecked()
    {
        var power = PowerState.Empty;
        for (uint id = 1; id <= PowerState.MaximumDevices; id++)
            Applied(PowerOperations.Add(power, id, PowerDeviceKind.Junction, out power));
        Require(PowerOperations.Add(power, 99, PowerDeviceKind.Battery, out var same) == PowerChangeStatus.Limit &&
                ReferenceEquals(same, power), "The device limit holds.");
        Require(PowerOperations.Add(PowerState.Empty, 1, (PowerDeviceKind)9, out _) == PowerChangeStatus.Invalid &&
                PowerOperations.Add(PowerState.Empty, 0, PowerDeviceKind.Battery, out _) == PowerChangeStatus.Invalid,
            "Unknown devices are refused.");
        for (var i = 0; i < PowerState.MaximumCables; i++)
            Applied(PowerOperations.Connect(power, (uint)(i % 47 + 1), (uint)(i % 47 + 2 + i / 47 * (i % 47 < 40 ? 1 : -9)), out power));
        Require(PowerOperations.Connect(power, 1, 48, out _) == PowerChangeStatus.Limit, "The cable limit holds.");
        Require(PowerOperations.Connect(power, 2, 1, out _) == PowerChangeStatus.AlreadyConnected &&
                PowerOperations.Connect(power, 1, 1, out _) == PowerChangeStatus.Invalid &&
                PowerOperations.Connect(power, 1, 77, out _) == PowerChangeStatus.NotFound &&
                PowerOperations.Disconnect(power, 1, 48, out _) == PowerChangeStatus.NotFound, "Every refusal has its reason.");
        Require(power.IsValid(), "A full supply is valid.");

        PowerDevice generator = new(1, PowerDeviceKind.FuelGenerator), battery = new(2, PowerDeviceKind.Battery);
        PowerState[] damaged =
        [
            PowerState.Empty with { Revision = 0 },
            PowerState.Empty with { Devices = [battery, generator] },
            PowerState.Empty with { Devices = [generator, generator] },
            PowerState.Empty with { Devices = [generator with { Energy = PowerRules.CoalEnergy }] },
            PowerState.Empty with { Devices = [generator with { Input = 41 }] },
            PowerState.Empty with { Devices = [battery with { Energy = PowerRules.BatteryCapacity + 1 }] },
            PowerState.Empty with { Devices = [battery with { Energy = -1 }] },
            PowerState.Empty with { Devices = [new(1, PowerDeviceKind.Smelter, Output: 41)] },
            PowerState.Empty with { Devices = [new(1, PowerDeviceKind.Junction, Energy: 1)] },
            PowerState.Empty with { Devices = [generator, battery], Cables = [new(2, 1)] },
            PowerState.Empty with { Devices = [generator, battery], Cables = [new(1, 2), new(1, 2)] },
            PowerState.Empty with { Devices = [generator, battery], Cables = [new(1, 3)] }
        ];
        for (var i = 0; i < damaged.Length; i++)
            Require(!damaged[i].IsValid(), $"Damaged state {i} is refused.");
    }

    internal static void MeasureFullSupply()
    {
        var random = new Random(4);
        var devices = Enumerable.Range(1, PowerState.MaximumDevices).Select(id => new PowerDevice((uint)id,
            (PowerDeviceKind)(id % 3 + 1), id % 3 == 1 ? 0 : random.Next(1_000_000), (byte)(id % 3 == 1 ? 0 : 40))).ToArray();
        var power = Build(devices, Enumerable.Range(1, PowerState.MaximumDevices - 1).Select(static id => ((uint)id, (uint)id + 1)));
        PowerGrid.Advance(power, 20_000);
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var clock = Stopwatch.StartNew();
        for (var i = 0; i < 1_000; i++)
            PowerGrid.Advance(power, 1);
        var single = clock.Elapsed.TotalMicroseconds / 1_000;
        allocated = (GC.GetAllocatedBytesForCurrentThread() - allocated) / 1_000;
        clock.Restart();
        for (var i = 0; i < 200; i++)
            PowerGrid.Advance(power, 60);
        Console.WriteLine(FormattableString.Invariant(
            $"Power 48 devices: {single:F2} us and {allocated} B per single step, {clock.Elapsed.TotalMicroseconds / 200:F1} us per 60 steps"));
    }

    private static PowerDevice RandomDevice(Random random, uint id) => (PowerDeviceKind)random.Next(1, 6) switch
    {
        PowerDeviceKind.FuelGenerator => new(id, PowerDeviceKind.FuelGenerator, random.Next(5_000), (byte)random.Next(2)),
        PowerDeviceKind.Battery => new(id, PowerDeviceKind.Battery,
            random.Next(2) == 0 ? random.Next(5_000) : PowerRules.BatteryCapacity - random.Next(5_000)),
        PowerDeviceKind.Smelter => new(id, PowerDeviceKind.Smelter, PowerRules.MetalEnergy - 1 - random.Next(5_000),
            (byte)random.Next(8), (byte)random.Next(38, 41)),
        PowerDeviceKind.Workbench => new(id, PowerDeviceKind.Workbench, 595_000 + random.Next(5_000), (byte)random.Next(1, 5), 3, WorkbenchRecipe.Chest),
        _ => new(id, PowerDeviceKind.Junction)
    };

    private static long Energy(PowerState power) => power.Devices.Sum(static device => device.Energy + device.Kind switch
    {
        PowerDeviceKind.FuelGenerator => (long)device.Input * PowerRules.CoalEnergy,
        PowerDeviceKind.Smelter => (long)device.Output * PowerRules.MetalEnergy,
        PowerDeviceKind.Workbench => device.Output * 600_000L,
        _ => 0
    });

    private static PowerState Build(IReadOnlyList<PowerDevice> devices, IEnumerable<(uint From, uint To)> cables)
    {
        var power = PowerState.Empty;
        foreach (var device in devices)
        {
            Applied(PowerOperations.Add(power, device.Id, device.Kind, out power));
            power = power with { Devices = power.Devices.Replace(new(device.Id, device.Kind), device) };
        }
        foreach (var (from, to) in cables)
            Applied(PowerOperations.Connect(power, from, to, out power));
        Require(power.IsValid(), "The test supply is valid.");
        return power;
    }

    private static PowerDevice Device(PowerState power, uint id) =>
        power.TryGetDevice(id, out var device) ? device : throw new InvalidOperationException($"Device {id} is missing.");

    private static InventoryState Stock(InventoryState inventory, params InventoryAmount[] amounts)
    {
        var change = InventoryOperations.Acquire(inventory, [.. amounts], allowOverload: true);
        Require(change.Status == InventoryChangeStatus.Applied, "The test stock fits.");
        return change.State;
    }

    private static void Applied(PowerChangeStatus status) => Require(status == PowerChangeStatus.Applied, $"Unexpected {status}.");

    private static PowerChange Applied(PowerChange change)
    {
        Applied(change.Status);
        Require(change.Power.IsValid() && change.Inventory.IsValid(), "An applied change is valid.");
        return change;
    }

    private static void Unchanged(PowerChange change, PowerChange before, PowerChangeStatus status) =>
        Require(change.Status == status && ReferenceEquals(change.Power, before.Power) &&
                ReferenceEquals(change.Inventory, before.Inventory), $"Expected {status} without a change, got {change.Status}.");

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
