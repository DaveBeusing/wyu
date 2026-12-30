using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Gameplay.Tests;

internal static class TerrainDiggingTests
{
    internal static void OnlyAFittedModuleDigsLargeHoles()
    {
        var carried = InventoryOperations.Acquire(InventoryState.Empty, [new(InventoryItem.DigModule, 1), new(InventoryItem.ScannerModule, 1)]).State;
        Check(TerrainDigging.HalfWidthOf(carried, preferSmall: false) == 1, "A carried module already works.");
        Check(InventoryOperations.Equip(carried, Slot(carried)).Status == InventoryChangeStatus.Invalid, "A module was fitted without a workbench.");
        var fitted = InventoryOperations.Equip(carried, Slot(carried), atWorkbench: true).State;
        Check(fitted.IsValid() && fitted.HasDigModule && !fitted.HasScannerModule && TerrainDigging.HalfWidthOf(fitted, preferSmall: false) == 2 &&
            TerrainDigging.HalfWidthOf(fitted, preferSmall: true) == 1, "A fitted module does not work.");
        var both = InventoryOperations.Equip(fitted, fitted.Carried[0].Slot, atWorkbench: true).State;
        Check(both.IsValid() && both is { HasDigModule: true, HasScannerModule: true, Carried.IsEmpty: true }, "Both modules do not fit together.");
        Check(TerrainDigging.Points(1) == 27 && TerrainDigging.Points(2) == 125 && TerrainDigging.NearestAim(1) == 3.5 &&
            TerrainDigging.NearestAim(2) == 4.5, "The holes have another size.");

        static ushort Slot(InventoryState inventory) => inventory.Carried.First(static stack => stack.Item == InventoryItem.DigModule).Slot;
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
