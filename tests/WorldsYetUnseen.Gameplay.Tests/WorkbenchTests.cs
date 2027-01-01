using System.Collections.Immutable;

namespace WorldsYetUnseen.Gameplay.Tests;

internal static class WorkbenchTests
{
    private const uint Generator = 1, Bench = 2;

    internal static void AChestTakesItsTimeAndMaterial()
    {
        Require(WorkbenchRecipes.All.SequenceEqual(Enum.GetValues<WorkbenchRecipe>().Skip(1)), "Every recipe can be chosen.");
        Require(WorkbenchRecipes.TryGet(WorkbenchRecipe.Chest, out var chest) && chest.Product == InventoryItem.Chest &&
                chest.Cost.SequenceEqual([new(InventoryItem.Metal, 4), new(InventoryItem.Stone, 5)]) &&
                chest.Cost.Sum(static cost => Grams(cost.Item) * cost.Quantity) == Grams(InventoryItem.Chest),
            "A chest costs 4 metal and 5 stone, which weigh as much as the chest.");

        var ordered = Applied(WorkbenchOperations.Order(Supply(coal: 1), Stock(8, 10), Bench, WorkbenchRecipe.Chest, 2));
        Require(ordered.Inventory.Carried.IsEmpty && Device(ordered.Power) is { Input: 2, Output: 0, Recipe: WorkbenchRecipe.Chest },
            "The material leaves the bag with the order.");
        Require(Device(PowerGrid.Advance(ordered.Power, 599)) is { Input: 2, Output: 0, Energy: 599_000 } &&
                Device(PowerGrid.Advance(ordered.Power, 600)) is { Input: 1, Output: 1, Energy: 0 }, "A chest takes 10 seconds at 1 kW.");
        var done = PowerGrid.Advance(ordered.Power, 1_200);
        Require(Device(done) is { Input: 0, Output: 2, Energy: 0 } && done.Devices[0].Energy == PowerRules.CoalEnergy - 1_200_000 &&
                ReferenceEquals(PowerGrid.Advance(done, 60), done), "Two chests use 0.8 kWh, and a finished bench uses nothing.");
        var taken = Applied(PowerOperations.Take(done, ordered.Inventory, Bench, InventoryItem.Chest, 1));
        Require(Device(taken.Power) is { Output: 1, Recipe: WorkbenchRecipe.Chest }, "The last piece keeps the recipe.");
        taken = Applied(PowerOperations.Take(taken.Power, taken.Inventory, Bench, InventoryItem.Chest, 8));
        Require(Device(taken.Power) == new PowerDevice(Bench, PowerDeviceKind.Workbench) && taken.Inventory.Count(InventoryItem.Chest) == 2,
            "An empty bench is free for another recipe.");
    }

    internal static void AModuleTakesItsTimeAndMaterial()
    {
        Require(WorkbenchRecipes.TryGet(WorkbenchRecipe.ScannerModule, out var module) && module.Product == InventoryItem.ScannerModule &&
                module.Cost.SequenceEqual([new(InventoryItem.Metal, 6), new(InventoryItem.Coal, 4)]), "A module costs 6 metal and 4 coal.");
        Require(WorkbenchRecipes.TryGet(WorkbenchRecipe.DigModule, out var dig) && dig is { Product: InventoryItem.DigModule, Energy: PowerRules.KilowattHour } &&
                dig.Cost.SequenceEqual([new(InventoryItem.Metal, 8), new(InventoryItem.Coal, 6)]) && WorkbenchRecipes.All.Length == 3, "A dig module costs 8 metal, 6 coal and 1 kWh.");
        var stock = InventoryOperations.Acquire(Stock(10, 5), [new(InventoryItem.Coal, 4)]).State;
        var ordered = Applied(WorkbenchOperations.Order(Supply(coal: 1), stock, Bench, WorkbenchRecipe.ScannerModule, 1));
        Require(ordered.Inventory.Count(InventoryItem.Metal) == 4 && ordered.Inventory.Count(InventoryItem.Coal) == 0, "The order takes another material.");
        Require(WorkbenchOperations.Order(ordered.Power, ordered.Inventory, Bench, WorkbenchRecipe.Chest, 1).Status == PowerChangeStatus.OtherRecipe,
            "A bench mixes two recipes.");
        Require(Device(PowerGrid.Advance(ordered.Power, 1_199)).Output == 0, "A module takes 20 seconds at 1 kW.");
        var done = PowerGrid.Advance(ordered.Power, 1_200);
        Require(PowerOperations.Take(done, ordered.Inventory, Bench, InventoryItem.Chest, 1).Status == PowerChangeStatus.Invalid, "The bench gives another item.");
        var taken = Applied(PowerOperations.Take(done, ordered.Inventory, Bench, InventoryItem.ScannerModule, 1));
        Require(taken.Inventory.Count(InventoryItem.ScannerModule) == 1, "The module is gone.");
        Applied(WorkbenchOperations.Order(taken.Power, taken.Inventory, Bench, WorkbenchRecipe.Chest, 1));
        var canceled = Applied(WorkbenchOperations.Cancel(PowerGrid.Advance(ordered.Power, 700), ordered.Inventory, Bench));
        Require(canceled.Inventory.Count(InventoryItem.Metal) == 10 && canceled.Inventory.Count(InventoryItem.Coal) == 4, "A canceled module lost material.");
    }

    internal static void AShortageSlowsAndKeepsTheWork()
    {
        // Four benches share 2 kW, so each gets half and needs twice the time.
        var power = PowerState.Empty with
        {
            Devices = [new(1, PowerDeviceKind.FuelGenerator, Input: 1), .. Enumerable.Range(2, 4).Select(static id =>
                new PowerDevice((uint)id, PowerDeviceKind.Workbench, Input: 1, Recipe: WorkbenchRecipe.Chest))],
            Cables = [new(1, 2), new(1, 3), new(1, 4), new(1, 5)]
        };
        Require(PowerGrid.Read(power).Networks is [{ Demand: 4_000, Supplied: 2_000, IsShort: true }], "The shortage is shown.");
        Require(PowerGrid.Advance(power, 1_199).Devices.Skip(1).All(static bench => bench is { Input: 1, Energy: 599_500 }) &&
                PowerGrid.Advance(power, 1_200).Devices.Skip(1).All(static bench => bench is { Output: 1, Energy: 0 }), "Half the power doubles the time.");

        var ordered = Applied(WorkbenchOperations.Order(Supply(coal: 1), Stock(4, 5), Bench, WorkbenchRecipe.Chest, 1));
        var worked = PowerGrid.Advance(ordered.Power, 100);
        Require(PowerOperations.Disconnect(worked, Generator, Bench, out var cut) == PowerChangeStatus.Applied &&
                ReferenceEquals(PowerGrid.Advance(cut, 5_000), cut) && Device(cut) is { Input: 1, Energy: 100_000 },
            "Without power, material and progress stay.");
    }

    internal static void NoMaterialAppearsOrVanishes()
    {
        var random = new Random(17);
        var reached = new HashSet<PowerChangeStatus>();
        for (var world = 0; world < 80; world++)
        {
            var inventory = Stock(random.Next(60), random.Next(90));
            var power = Supply(coal: random.Next(3));
            var (metal, stone) = Total(power, inventory);
            for (var turn = 0; turn < 60; turn++)
            {
                var overload = random.Next(2) == 0;
                // Ore picked up while the bench works leaves no room for some returns.
                if (random.Next(20) == 0)
                    inventory = InventoryOperations.Acquire(inventory, [new(InventoryItem.Ore, random.Next(1, 60))], allowOverload: true).State;
                var change = random.Next(5) switch
                {
                    0 or 1 => WorkbenchOperations.Order(power, inventory, Bench, WorkbenchRecipe.Chest, random.Next(1, 4)),
                    2 => WorkbenchOperations.Cancel(power, inventory, Bench, random.Next(1, 9), overload),
                    3 => PowerOperations.Take(power, inventory, Bench, InventoryItem.Chest, random.Next(1, 9), overload),
                    _ => new(PowerChangeStatus.Applied, PowerGrid.Advance(power, random.Next(900)), inventory)
                };
                reached.Add(change.Status);
                Require(change.Status == PowerChangeStatus.Applied || ReferenceEquals(change.Power, power) && ReferenceEquals(change.Inventory, inventory),
                    $"A refused change ({change.Status}) changed something.");
                (power, inventory) = (change.Power, change.Inventory);
                Require(power.IsValid() && inventory.IsValid() && Total(power, inventory) == (metal, stone), "Material appeared or vanished.");
            }
            ImmutableArray<InventoryAmount> cost = [new(InventoryItem.Ore, 8), new(InventoryItem.Stone, 20)];
            var ore = inventory.OreCount;
            var removed = PowerOperations.Remove(power, inventory, Bench, cost, allowOverload: true);
            if (removed.Status == PowerChangeStatus.Applied)
                Require(Total(removed.Power, removed.Inventory) == (metal, stone + 20) && removed.Inventory.OreCount == ore + 8,
                    "Dismantling returns the cost, the material and the finished pieces.");
            else
                Require(ReferenceEquals(removed.Power, power) && ReferenceEquals(removed.Inventory, inventory), "A refused removal changed something.");
        }
        foreach (var status in (PowerChangeStatus[])[PowerChangeStatus.Applied, PowerChangeStatus.NothingFits, PowerChangeStatus.MissingMaterial,
            PowerChangeStatus.OverloadConfirmation, PowerChangeStatus.CapacityExceeded])
            Require(reached.Contains(status), $"The random run never reached {status}.");
    }

    internal static void RefusalsAndDamagedBenchesAreFound()
    {
        var power = Supply(coal: 1);
        var stock = Stock(39, 80);
        Refused(WorkbenchOperations.Order(power, stock, Bench, WorkbenchRecipe.Chest, 9), PowerChangeStatus.NothingFits);
        Refused(WorkbenchOperations.Order(power, stock, Bench, WorkbenchRecipe.Chest, 0), PowerChangeStatus.Invalid);
        Refused(WorkbenchOperations.Order(power, stock, Bench, WorkbenchRecipe.None, 1), PowerChangeStatus.Invalid);
        Refused(WorkbenchOperations.Order(power, stock, Bench, (WorkbenchRecipe)99, 1), PowerChangeStatus.Invalid);
        Refused(WorkbenchOperations.Order(power, stock, Generator, WorkbenchRecipe.Chest, 1), PowerChangeStatus.Invalid);
        Refused(WorkbenchOperations.Order(power, stock, 77, WorkbenchRecipe.Chest, 1), PowerChangeStatus.NotFound);
        Refused(WorkbenchOperations.Cancel(power, stock, Bench), PowerChangeStatus.NothingFits);
        Refused(PowerOperations.Take(power, stock, Bench, InventoryItem.Chest, 1), PowerChangeStatus.Invalid);
        Refused(PowerOperations.Fill(power, stock, Bench, 1), PowerChangeStatus.Invalid);
        var full = PowerGrid.Advance(WorkbenchOperations.Order(power, Stock(32, 40), Bench, WorkbenchRecipe.Chest, 8).Power, 100);
        var part = Applied(WorkbenchOperations.Cancel(full, InventoryState.Empty, Bench, 7));
        Require(Device(part.Power) is { Input: 1, Energy: 100_000 } && part.Inventory.Count(InventoryItem.Metal) == 28,
            "Canceling a part returns another amount or stops the piece in work.");
        // One missing stone refuses the whole order, also the metal that is there.
        stock = Stock(8, 9);
        Refused(WorkbenchOperations.Order(power, stock, Bench, WorkbenchRecipe.Chest, 2), PowerChangeStatus.MissingMaterial);
        var ordered = WorkbenchOperations.Order(power, stock, Bench, WorkbenchRecipe.Chest, 1);
        Require(Applied(ordered).Inventory is { } rest && rest.Count(InventoryItem.Metal) == 4 && rest.Count(InventoryItem.Stone) == 4, "The rest stays.");

        PowerDevice bench = new(1, PowerDeviceKind.Workbench), working = bench with { Input = 1, Recipe = WorkbenchRecipe.Chest };
        Require(bench.IsValid() && working.IsValid() && (working with { Energy = 599_999, Input = 7, Output = 1 }).IsValid() &&
                (working with { Input = 0, Output = 8 }).IsValid(), "Every state of a bench is valid.");
        PowerDevice[] damaged =
        [
            bench with { Energy = 1 }, bench with { Recipe = WorkbenchRecipe.Chest }, bench with { Input = 1 }, bench with { Output = 1 },
            working with { Recipe = (WorkbenchRecipe)99 }, working with { Input = 0, Output = 1, Recipe = (WorkbenchRecipe)99 },
            working with { Energy = 600_000 }, working with { Energy = -1 }, working with { Input = 8, Output = 1 },
            working with { Input = 0, Output = 1, Energy = 1 }, new(1, PowerDeviceKind.Smelter, Recipe: WorkbenchRecipe.Chest)
        ];
        for (var i = 0; i < damaged.Length; i++)
            Require(!damaged[i].IsValid(), $"Damaged bench {i} is refused.");

        void Refused(PowerChange change, PowerChangeStatus status) => Require(change.Status == status && ReferenceEquals(change.Power, power) &&
            ReferenceEquals(change.Inventory, stock), $"Expected {status} without a change, got {change.Status}.");
    }

    private static (int Metal, int Stone) Total(PowerState power, InventoryState inventory)
    {
        var chests = inventory.Count(InventoryItem.Chest) + (power.TryGetDevice(Bench, out var bench) ? bench.Input + bench.Output : 0);
        return (inventory.Count(InventoryItem.Metal) + 4 * chests, inventory.Count(InventoryItem.Stone) + 5 * chests);
    }

    private static int Grams(InventoryItem item) => InventoryItems.TryGet(item, out var definition) ? definition.Grams : 0;

    private static PowerState Supply(int coal) => PowerState.Empty with
    {
        Devices = [new(Generator, PowerDeviceKind.FuelGenerator, Input: (byte)coal), new(Bench, PowerDeviceKind.Workbench)],
        Cables = [new(Generator, Bench)]
    };

    private static InventoryState Stock(int metal, int stone)
    {
        var inventory = InventoryState.Empty;
        if (metal != 0)
            inventory = InventoryOperations.Acquire(inventory, [new(InventoryItem.Metal, metal)], allowOverload: true).State;
        return stone == 0 ? inventory : InventoryOperations.Acquire(inventory, [new(InventoryItem.Stone, stone)], allowOverload: true).State;
    }

    private static PowerDevice Device(PowerState power) => power.TryGetDevice(Bench, out var bench) ? bench : throw new InvalidOperationException("The bench is missing.");

    private static PowerChange Applied(PowerChange change)
    {
        Require(change.Status == PowerChangeStatus.Applied && change.Power.IsValid() && change.Inventory.IsValid(), $"The change was refused: {change.Status}.");
        return change;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
