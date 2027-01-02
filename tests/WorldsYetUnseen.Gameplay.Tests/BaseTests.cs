using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay.Tests;

internal static class BaseTests
{
    private static readonly ConstructionAnchor Draft = new(0, 4_096_000, 0, 0, ConstructionAnchor.CurrentFrameVersion);
    private static readonly InventoryState Tool = ConstructionTests.EquippedTool();

    internal static void EveryBlockHasItsSizeAndCost()
    {
        (ConstructionBlockType Type, PlanetVector Half, int Ore, int Metal, int Stone)[] expected =
        [
            (ConstructionBlockType.Cube, new(0.125, 0.125, 0.125), 1, 0, 0),
            (ConstructionBlockType.Long, new(0.25, 0.125, 0.125), 2, 0, 0),
            (ConstructionBlockType.FuelGenerator, new(0.5, 0.375, 0.375), 12, 0, 0),
            (ConstructionBlockType.Battery, new(0.25, 0.375, 0.25), 4, 4, 0),
            (ConstructionBlockType.Smelter, new(0.375, 0.5, 0.375), 16, 0, 0),
            (ConstructionBlockType.Junction, new(0.125, 0.125, 0.125), 1, 0, 0),
            (ConstructionBlockType.StoneCube, new(0.125, 0.125, 0.125), 0, 0, 1),
            (ConstructionBlockType.StoneLong, new(0.25, 0.125, 0.125), 0, 0, 2),
            (ConstructionBlockType.Workbench, new(0.5, 0.5, 0.375), 8, 0, 20),
            (ConstructionBlockType.Heater, new(0.25, 0.375, 0.25), 6, 4, 0),
            (ConstructionBlockType.Bed, new(1, 0.25, 0.5), 0, 0, 20),
            (ConstructionBlockType.WallLamp, new(0.125, 0.125, 0.125), 1, 1, 0),
            (ConstructionBlockType.FloorLamp, new(0.125, 0.875, 0.125), 2, 2, 0)
        ];
        Require(expected.Select(static row => row.Type).SequenceEqual(Enum.GetValues<ConstructionBlockType>()), "Every type is covered.");
        foreach (var (type, half, ore, metal, stone) in expected)
        {
            for (byte orientation = 0; orientation < ConstructionOrientation.Count; orientation++)
            {
                var target = new ConstructionTarget(Draft, -4, 3, 2, type, orientation);
                var turns = target.TryGetGridBounds(out var bounds);
                Require(turns == (type is not (ConstructionBlockType.Bed or ConstructionBlockType.FloorLamp) || ConstructionOrientation.IsLevel(orientation)), "Every block turns in all directions, and a bed and a floor lamp stay level.");
                if (!turns)
                {
                    Require(BaseOperations.Place(ConstructionState.Empty, PowerState.Empty, Stock(ore, metal, stone: stone), target).Status == ConstructionStatus.Invalid, $"{type} stands on its end.");
                    continue;
                }
                double[] turned = [bounds.MaxX - bounds.MinX, bounds.MaxY - bounds.MinY, bounds.MaxZ - bounds.MinZ];
                Require(turned.Order().SequenceEqual(new[] { half.X * 8, half.Y * 8, half.Z * 8 }.Order()), "Turning keeps the size.");
            }
            Require(new ConstructionTarget(Draft, 0, 0, 0, type, 0).Box.HalfExtent == half, "The unturned block has its documented size.");
            var stock = Stock(ore, metal, stone: stone);
            var placed = BaseOperations.Place(ConstructionState.Empty, PowerState.Empty, stock, new(Draft, 0, 0, 0, type, 0));
            Require(placed.Status == ConstructionStatus.Applied && placed.Inventory.OreCount == 0 &&
                    placed.Inventory.Count(InventoryItem.Metal) == 0 && placed.Inventory.Count(InventoryItem.Stone) == 0 && placed.Construction.IsValid() && placed.Power.IsValid() &&
                    BaseOperations.Matches(placed.Construction, placed.Power), $"{type} takes its cost.");
            Require((ConstructionOperations.Place(ConstructionState.Empty, stock, new(Draft, 0, 0, 0, type, 0)).Status ==
                    ConstructionStatus.Applied) == placed.Power.Devices.IsEmpty, "A device is never placed without its power state.");
            var removed = BaseOperations.Remove(placed.Construction, placed.Power, placed.Inventory, placed.Construction.Blocks[0].Id);
            Require(removed.Status == ConstructionStatus.Applied && removed.Construction.Blocks.IsEmpty && removed.Power.Devices.IsEmpty &&
                    removed.Inventory.OreCount == ore && removed.Inventory.Count(InventoryItem.Metal) == metal &&
                    removed.Inventory.Count(InventoryItem.Stone) == stone, $"{type} returns its cost.");
        }
    }

    internal static void DevicesCablesAndCostsChangeTogether()
    {
        var (construction, power, inventory) = (ConstructionState.Empty, PowerState.Empty, Stock(35, 0, 2));
        var generator = Place(ConstructionBlockType.FuelGenerator, 0);
        var smelter = Place(ConstructionBlockType.Smelter, 10);
        var junction = Place(ConstructionBlockType.Junction, 20);
        Require(inventory.OreCount == 6, "Three devices cost 29 ore.");
        Apply(BaseOperations.Connect(construction, power, inventory, generator, smelter));
        Apply(BaseOperations.Connect(construction, power, inventory, junction, smelter));
        Require(inventory.OreCount == 4 && power.Cables.Length == 2, "Each cable costs one ore.");
        Apply(BaseOperations.Disconnect(construction, power, inventory, smelter, junction));
        Require(inventory.OreCount == 5 && power.Cables.Length == 1, "A removed cable returns its ore.");

        var coal = PowerOperations.Fill(power, inventory, generator, 2);
        var ore = PowerOperations.Fill(coal.Power, coal.Inventory, smelter, 4);
        Require(ore.Status == PowerChangeStatus.Applied, "Both devices are filled.");
        (power, inventory) = (PowerGrid.Advance(ore.Power, PowerRules.StepsPerHour * 2), ore.Inventory);
        Require(power.TryGetDevice(smelter, out var running) && running is { Input: 2, Output: 1 }, "The generator runs the smelter through its cable.");
        Require(BaseOperations.Matches(construction, power), "Work keeps devices and blocks together.");

        Apply(BaseOperations.Remove(construction, power, inventory, smelter));
        Require(inventory.OreCount == 1 + 16 + 1 + 2 && inventory.Count(InventoryItem.Metal) == 1 && power.Cables.IsEmpty,
            "The smelter returns its cost, its cable, its ore and its metal.");
        Require(BaseOperations.Matches(construction, power) && power.IsValid() && construction.IsValid(), "The rest stays intact.");
        Require(!BaseOperations.Matches(construction, PowerState.Empty) && !BaseOperations.Matches(ConstructionState.Empty, power) &&
                !BaseOperations.Matches(construction, power with { Devices = [.. power.Devices.Select(static device =>
                    new PowerDevice(device.Id, PowerDeviceKind.Battery))] }), "A device and a block without each other are found.");

        uint Place(ConstructionBlockType type, short x)
        {
            Apply(BaseOperations.Place(construction, power, inventory, new(construction.Anchors.IsEmpty ? Draft : construction.Anchors[0], x, 0, 0, type, 0)));
            return construction.Blocks[^1].Id;
        }

        void Apply(BaseChange change)
        {
            Require(change.Status == ConstructionStatus.Applied, $"The change was refused: {change.Status}.");
            (construction, power, inventory) = (change.Construction, change.Power, change.Inventory);
        }
    }

    internal static void RefusalsChangeNothing()
    {
        // Junctions along one axis: 32 cells are exactly 8 m.
        var construction = new ConstructionState(1, 6, [Draft with { Id = 1 }], [Junction(2, 0), Junction(3, 32), Junction(4, 33),
            new(5, 1, 100, 0, 0, ConstructionBlockType.Cube, 0)]);
        var power = PowerState.Empty;
        for (uint id = 2; id < 5; id++)
            Require(PowerOperations.Add(power, id, PowerDeviceKind.Junction, out power) == PowerChangeStatus.Applied, "The fixture is valid.");
        var stock = Stock(1, 0);
        var laid = BaseOperations.Connect(construction, power, stock, 2, 3);
        Require(laid.Status == ConstructionStatus.Applied, "A cable of exactly 8 m fits.");
        Refused(BaseOperations.Connect(construction, power, stock, 2, 4), construction, power, stock, ConstructionStatus.CableTooLong);
        Refused(BaseOperations.Connect(construction, power, stock, 2, 5), construction, power, stock, ConstructionStatus.NotFound);
        Refused(BaseOperations.Connect(construction, power, stock, 2, 2), construction, power, stock, ConstructionStatus.Invalid);
        Refused(BaseOperations.Connect(construction, power, Tool, 2, 3), construction, power, Tool, ConstructionStatus.InsufficientOre);
        Refused(BaseOperations.Connect(construction, power, InventoryState.Starter, 2, 3), construction, power, InventoryState.Starter,
            ConstructionStatus.ToolRequired);
        Refused(BaseOperations.Connect(construction, laid.Power, stock, 3, 2), construction, laid.Power, stock, ConstructionStatus.AlreadyConnected);
        Refused(BaseOperations.Disconnect(construction, power, stock, 2, 3), construction, power, stock, ConstructionStatus.NotFound);
        Refused(BaseOperations.Disconnect(construction, laid.Power, InventoryState.Starter, 2, 3), construction, laid.Power,
            InventoryState.Starter, ConstructionStatus.ToolRequired);

        Refused(BaseOperations.Place(construction, power, stock, new(construction.Anchors[0], 60, 0, 0, ConstructionBlockType.StoneLong, 0)),
            construction, power, stock, ConstructionStatus.InsufficientStone);
        var battery = new ConstructionTarget(construction.Anchors[0], 50, 0, 0, ConstructionBlockType.Battery, 0);
        var ore = Stock(4, 3);
        Refused(BaseOperations.Place(construction, power, ore, battery), construction, power, ore, ConstructionStatus.InsufficientMetal);
        var paid = Stock(4, 4);
        var full = power;
        for (uint id = 100; full.Devices.Length < PowerState.MaximumDevices; id++)
            PowerOperations.Add(full, id, PowerDeviceKind.Junction, out full);
        Refused(BaseOperations.Place(construction, full, paid, battery), construction, full, paid, ConstructionStatus.PowerLimit);
        Refused(BaseOperations.Place(construction, power, paid, battery with { X = 32 }), construction, power, paid, ConstructionStatus.Overlap);

        // 40 ore inside and a heavy load: the smelter comes back whole or not at all.
        var smelter = new ConstructionState(1, 3, [Draft with { Id = 1 }], [new(2, 1, 0, 0, 0, ConstructionBlockType.Smelter, 0)]);
        PowerOperations.Add(PowerState.Empty, 2, PowerDeviceKind.Smelter, out var loaded);
        loaded = loaded with { Devices = [new(2, PowerDeviceKind.Smelter, 0, 40, 0)] };
        var heavy = Stock(70, 0);
        Refused(BaseOperations.Remove(smelter, loaded, heavy, 2, allowOverload: true), smelter, loaded, heavy, ConstructionStatus.CapacityExceeded);
        var some = Stock(20, 0);
        var pending = BaseOperations.Remove(smelter, loaded, some, 2);
        Refused(pending, smelter, loaded, some, ConstructionStatus.OverloadConfirmation);
        Require(pending.ProjectedLoad is not null && BaseOperations.Remove(smelter, loaded, some, 2, allowOverload: true) is
            { Status: ConstructionStatus.Applied, Inventory.OreCount: 76, Power.Devices.IsEmpty: true }, "The confirmed removal returns everything.");
        var bare = InventoryState.Starter with { Carried = [], Equipped = [] };
        Require(BaseOperations.Remove(smelter, loaded with { Devices = [new(2, PowerDeviceKind.Smelter, 0, 1, 0)] }, bare, 2) is
            { Status: ConstructionStatus.Applied, Inventory.OreCount: 17, Power.Devices.IsEmpty: true }, "Bare hands dismantle a device as well.");
        Require(ConstructionOperations.Remove(smelter, some, 2).Status == ConstructionStatus.Invalid, "A device is never removed without its power state.");

        static ConstructionBlock Junction(uint id, short x) => new(id, 1, x, 0, 0, ConstructionBlockType.Junction, 0);
    }

    private static InventoryState Stock(int ore, int metal, int coal = 0, int stone = 0)
    {
        var state = Tool;
        foreach (var (item, quantity) in new[] { (InventoryItem.Ore, ore), (InventoryItem.Metal, metal), (InventoryItem.Coal, coal), (InventoryItem.Stone, stone) })
            if (quantity != 0)
                state = InventoryOperations.Acquire(state, [new(item, quantity)], allowOverload: true).State;
        Require(state.OreCount == ore && state.Count(InventoryItem.Metal) == metal, "The stock fits.");
        return state;
    }

    private static void Refused(BaseChange change, ConstructionState construction, PowerState power, InventoryState inventory,
        ConstructionStatus expected) => Require(change.Status == expected && ReferenceEquals(change.Construction, construction) &&
        ReferenceEquals(change.Power, power) && ReferenceEquals(change.Inventory, inventory), $"{change.Status} instead of {expected}, or a refusal changed the world.");

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
