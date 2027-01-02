using System.Collections.Immutable;

namespace WorldsYetUnseen.Gameplay;

/// <param name="Device">Power device that a block of this type carries, or null.</param>
/// <param name="SizeX">Length in grid cells of 25 cm before rotation.</param>
/// <param name="StaysLevel">Turns only around the vertical axis.</param>
/// <param name="Hangs">Turns its front away from the surface that it is placed on.</param>
public readonly record struct ConstructionBlockDefinition(PowerDeviceKind? Device, byte SizeX, byte SizeY, byte SizeZ,
    ImmutableArray<InventoryAmount> Cost, bool StaysLevel = false, bool Hangs = false);

/// <summary>Size and cost of every block type. Placed blocks depend on the sizes, so a type never changes its size.</summary>
public static class ConstructionBlocks
{
    private static readonly ConstructionBlockDefinition Cube = new(null, 1, 1, 1, [new(InventoryItem.Ore, 1)]);
    private static readonly ConstructionBlockDefinition LongBlock = new(null, 2, 1, 1, [new(InventoryItem.Ore, 2)]);
    private static readonly ConstructionBlockDefinition StoneCube = new(null, 1, 1, 1, [new(InventoryItem.Stone, 1)]);
    private static readonly ConstructionBlockDefinition StoneLong = new(null, 2, 1, 1, [new(InventoryItem.Stone, 2)]);
    private static readonly ConstructionBlockDefinition Generator = new(PowerDeviceKind.FuelGenerator, 4, 3, 3, [new(InventoryItem.Ore, 12)]);
    private static readonly ConstructionBlockDefinition Battery = new(PowerDeviceKind.Battery, 2, 3, 2,
        [new(InventoryItem.Ore, 4), new(InventoryItem.Metal, 4)]);
    private static readonly ConstructionBlockDefinition Smelter = new(PowerDeviceKind.Smelter, 3, 4, 3, [new(InventoryItem.Ore, 16)]);
    private static readonly ConstructionBlockDefinition Junction = new(PowerDeviceKind.Junction, 1, 1, 1, [new(InventoryItem.Ore, 1)]);

    private static readonly ConstructionBlockDefinition Workbench = new(PowerDeviceKind.Workbench, 4, 4, 3,
        [new(InventoryItem.Ore, 8), new(InventoryItem.Stone, 20)]);
    private static readonly ConstructionBlockDefinition Heater = new(PowerDeviceKind.Heater, 2, 3, 2,
        [new(InventoryItem.Ore, 6), new(InventoryItem.Metal, 4)]);
    // Stone lies in every world, also in those without ore.
    private static readonly ConstructionBlockDefinition Bed = new(null, 8, 2, 4, [new(InventoryItem.Stone, 20)], StaysLevel: true);
    private static readonly ConstructionBlockDefinition WallLamp = new(PowerDeviceKind.WallLamp, 1, 1, 1,
        [new(InventoryItem.Ore, 1), new(InventoryItem.Metal, 1)], Hangs: true);
    private static readonly ConstructionBlockDefinition FloorLamp = new(PowerDeviceKind.FloorLamp, 1, 7, 1,
        [new(InventoryItem.Ore, 2), new(InventoryItem.Metal, 2)], StaysLevel: true);

    public static bool TryGet(ConstructionBlockType type, out ConstructionBlockDefinition definition)
    {
        definition = type switch
        {
            ConstructionBlockType.Cube => Cube,
            ConstructionBlockType.Long => LongBlock,
            ConstructionBlockType.FuelGenerator => Generator,
            ConstructionBlockType.Battery => Battery,
            ConstructionBlockType.Smelter => Smelter,
            ConstructionBlockType.Junction => Junction,
            ConstructionBlockType.StoneCube => StoneCube,
            ConstructionBlockType.StoneLong => StoneLong,
            ConstructionBlockType.Workbench => Workbench,
            ConstructionBlockType.Heater => Heater,
            ConstructionBlockType.Bed => Bed,
            ConstructionBlockType.WallLamp => WallLamp,
            ConstructionBlockType.FloorLamp => FloorLamp,
            _ => default
        };
        return definition.SizeX != 0;
    }
}
