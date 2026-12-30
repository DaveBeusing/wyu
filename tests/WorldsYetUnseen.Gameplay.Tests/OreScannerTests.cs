using Groundwork.Voxels;
using WorldsYetUnseen.Client;

namespace WorldsYetUnseen.Gameplay.Tests;

/// <summary>The scanner range is measured from the feet to the middle of each cell.</summary>
internal static class OreScannerTests
{
    private static readonly PlanetDescriptor Planet =
        new CavePlanet(new("5d0f6d0a-0c7c-4a53-9a0e-5a1f6f7a4c11"), CavePlanet.Seed).Field.Descriptor;
    private static readonly PlanetVector Foot = new(4094.5, 33.5, -34.5);
    private static readonly LatticeCoordinate Center = new(4094, 33, -35);

    internal static void ScannerFindsTheNearestOreInRange()
    {
        Check(Scan(_ => false) == default, "A place without ore has a result.");
        var near = Center with { Z = Center.Z - 2 };
        var far = Center with { X = Center.X + 4 };
        var scan = Scan(cell => cell == near || cell == far);
        Check(scan == new OreScan(2, new(4094.5, 33.5, -36.5)), $"The nearest ore is wrong: {scan}.");
        Check(Scan(cell => cell == Center).Nearest == Foot, "Ore at the feet was missed.");
    }

    internal static void ScannerStopsAtItsReach()
    {
        foreach (var (edge, beyond) in new[]
                 {
                     (Center with { X = Center.X + 5 }, Center with { X = Center.X + 6 }),
                     (Center with { Y = Center.Y - 5 }, Center with { Y = Center.Y - 6 }),
                     (Center with { Z = Center.Z + 5 }, Center with { Z = Center.Z + 6 }),
                     (Center with { X = Center.X - 3, Z = Center.Z - 4 }, Center with { X = Center.X - 4, Z = Center.Z - 4 }),
                 })
        {
            Check(Scan(cell => cell == edge).Cells == 1, $"Ore at exactly 5 m was missed: {edge}.");
            Check(Scan(cell => cell == beyond) == default, $"Ore beyond 5 m was shown: {beyond}.");
        }
        Check(Scan(cell => cell == Center with { X = Center.X - 10 }, OreScanner.ModuleReachMeters).Cells == 1 &&
            Scan(cell => cell == Center with { X = Center.X - 11 }, OreScanner.ModuleReachMeters) == default, "The module does not end at 10 m.");

        // 515 whole cells have their middle within 5 cells of another middle.
        var asked = new HashSet<LatticeCoordinate>();
        Check(Scan(asked.Add).Cells == 515 && asked.Count == 515, $"The range has {asked.Count} cells.");
    }

    internal static void DepositsAreFoundInOnePass()
    {
        var found = new OreScan[] { new(9, Foot), new(9, Foot) };
        OreScanner.Scan(Planet, Foot, OreScanner.ReachMeters, cell => cell == Center with { Y = Center.Y + 3 } ? 0 :
            cell == Center with { X = Center.X + 1 } || cell == Center with { X = Center.X + 2 } ? 1 : -1, found);
        Check(found.SequenceEqual([new(1, new(4094.5, 36.5, -34.5)), new(2, new(4095.5, 33.5, -34.5))]), "Two deposits are mixed up.");

        var carried = InventoryOperations.Acquire(InventoryState.Empty, [new(InventoryItem.ScannerModule, 1)]).State;
        Check(OreScanner.ReachOf(carried) == 5, "A carried module already works.");
        Check(InventoryOperations.Equip(carried, 0).Status == InventoryChangeStatus.Invalid, "A module was fitted without a workbench.");
        var fitted = InventoryOperations.Equip(carried, 0, atWorkbench: true);
        Check(fitted.Status == InventoryChangeStatus.Applied && fitted.State.IsValid() && fitted.State.Carried.IsEmpty &&
            OreScanner.ReachOf(fitted.State) == 10 && fitted.State.Load == carried.Load, "A fitted module does not work.");
        Check(InventoryOperations.Unequip(fitted.State, 4).Status == InventoryChangeStatus.Invalid, "A module was removed without a workbench.");
        var removed = InventoryOperations.Unequip(fitted.State, 4, atWorkbench: true);
        Check(removed.Status == InventoryChangeStatus.Applied && removed.State.Count(InventoryItem.ScannerModule) == 1 &&
            OreScanner.ReachOf(removed.State) == 5, "A removed module is gone or still works.");
    }

    private static OreScan Scan(Func<LatticeCoordinate, bool> holdsOre, double reach = OreScanner.ReachMeters)
    {
        var found = new OreScan[1];
        OreScanner.Scan(Planet, Foot, reach, cell => holdsOre(cell) ? 0 : -1, found);
        return found[0];
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
