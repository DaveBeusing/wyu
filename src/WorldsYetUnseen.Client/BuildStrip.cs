using System.Collections.Immutable;
using WorldsYetUnseen.Gameplay;
using WorldsYetUnseen.Interface;

namespace WorldsYetUnseen.Client;

/// <summary>The blocks behind the number keys, and what the display shows while the player builds.</summary>
internal static class BuildStrip
{
    /// <summary>In the order of the keys. The last key stands for both lamps.</summary>
    internal static readonly ImmutableArray<ConstructionBlockType> Types =
    [
        ConstructionBlockType.StoneCube, ConstructionBlockType.StoneLong, ConstructionBlockType.FuelGenerator,
        ConstructionBlockType.Battery, ConstructionBlockType.Smelter, ConstructionBlockType.Junction, ConstructionBlockType.Workbench,
        ConstructionBlockType.Heater, ConstructionBlockType.Bed, ConstructionBlockType.WallLamp
    ];

    /// <summary>The block that a key chooses. The key of the chosen lamp changes to the other one.</summary>
    internal static ConstructionBlockType Choose(int index, ConstructionBlockType chosen) =>
        Types[index] == chosen ? Other(chosen) ?? chosen : Types[index];

    private static ConstructionBlockType? Other(ConstructionBlockType type) => type switch
    {
        ConstructionBlockType.WallLamp => ConstructionBlockType.FloorLamp,
        ConstructionBlockType.FloorLamp => ConstructionBlockType.WallLamp,
        _ => null
    };

    /// <param name="reason">Why the preview can or cannot be placed, or null while nothing is known.</param>
    /// <param name="cableFrom">Name of the device where a cable begins, or null.</param>
    internal static HudBuild Read(InventoryState items, ConstructionBlockType type, bool snap, bool ready, string? reason, string? cableFrom, KeyBindings keys)
    {
        var blocks = new HudBlock[Types.Length];
        var other = Other(type);
        var chosen = Types.IndexOf(type == ConstructionBlockType.FloorLamp ? ConstructionBlockType.WallLamp : type);
        for (var index = 0; index < blocks.Length; index++)
        {
            var shown = index == chosen ? type : Types[index];
            blocks[index] = new(Picture(shown), keys.Name(GameKey.Block1 + index), ShortName(shown), CountAffordable(items, shown));
        }
        ConstructionBlocks.TryGet(type, out var block);
        return new(Name(type), chosen, new([.. block.Cost.Select(cost => new HudCost(DeviceWork.LowerName(cost.Item), cost.Quantity, items.Count(cost.Item)))]),
            snap, ready, reason, cableFrom is null ? null : $"Cable from the {cableFrom}. Aim at the other device and press {keys.Name(GameKey.Cable)}.", new(blocks),
            [
                new(HudActionKind.Place, keys.Name(GameKey.Place), "place"), new(HudActionKind.Dismantle, keys.Name(GameKey.Dismantle), "dismantle"),
                new(HudActionKind.Cable, keys.Name(GameKey.Cable), "cable"),
                // A lamp on a wall looks away from it, whatever key is pressed.
                .. block.Hangs && snap ? Array.Empty<HudAction>() :
                [
                    new(HudActionKind.Turn, block.StaysLevel ? keys.Name(GameKey.Turn) : $"{keys.Name(GameKey.Turn)}/{keys.Name(GameKey.Second)}+{keys.Name(GameKey.Turn)}", "turn")
                ],
                new(HudActionKind.Snap, keys.Name(GameKey.Snap), "snap"), new(HudActionKind.NewGrid, keys.Name(GameKey.NewGrid), "new grid"),
                .. other is { } lamp ? [new HudAction(HudActionKind.Other, keys.Name(GameKey.Block1 + chosen), Name(lamp))] : Array.Empty<HudAction>(),
                new(HudActionKind.Close, $"{keys.Name(GameKey.Build)}/Esc", "close")
            ]);
    }

    /// <summary>Asks before the returned material slows the player down.</summary>
    internal static HudQuestion AskOverload(string load) =>
        new("Dismantle would overload you", load, [new(HudActionKind.Confirm, "Enter", "confirm"), new(HudActionKind.Cancel, "Esc", "cancel")]);

    internal static string Name(ConstructionBlockType type) =>
        ConstructionBlocks.TryGet(type, out var block) && block.Device is { } device ? DeviceWork.Name(device) :
            type is ConstructionBlockType.Long or ConstructionBlockType.StoneLong ? "long block" : type == ConstructionBlockType.Bed ? "bed" : "cube";

    private static string ShortName(ConstructionBlockType type) => type switch
    {
        ConstructionBlockType.Long or ConstructionBlockType.StoneLong => "long",
        ConstructionBlockType.FuelGenerator => "generator",
        ConstructionBlockType.WallLamp or ConstructionBlockType.FloorLamp => "lamp",
        _ => Name(type),
    };

    private static Icon Picture(ConstructionBlockType type) => type switch
    {
        ConstructionBlockType.Long or ConstructionBlockType.StoneLong => Icon.LongBlock,
        ConstructionBlockType.FuelGenerator => Icon.Generator,
        ConstructionBlockType.Battery => Icon.Battery,
        ConstructionBlockType.Smelter => Icon.Smelter,
        ConstructionBlockType.Junction => Icon.Junction,
        ConstructionBlockType.Workbench => Icon.Workbench,
        ConstructionBlockType.Heater => Icon.Heater,
        ConstructionBlockType.Bed => Icon.Bed,
        ConstructionBlockType.WallLamp => Icon.WallLamp,
        ConstructionBlockType.FloorLamp => Icon.FloorLamp,
        _ => Icon.Block,
    };

    private static int CountAffordable(InventoryState items, ConstructionBlockType type) =>
        ConstructionBlocks.TryGet(type, out var block) ? block.Cost.Min(cost => items.Count(cost.Item) / cost.Quantity) : 0;
}
