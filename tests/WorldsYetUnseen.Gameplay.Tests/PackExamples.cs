using System.Collections.Immutable;
using Groundwork.Core;
using Groundwork.Voxels;
using WorldsYetUnseen.Client;
using WorldsYetUnseen.Interface;

namespace WorldsYetUnseen.Gameplay.Tests;

/// <summary>A player with a pack and a world that does every command at once. The tests and the previews use it.</summary>
internal sealed class PackExample(InventoryState items)
{
    internal static readonly PlanetVector Home = new(100_000, 0, 0);
    private readonly Queue<PackCommand> _commands = [];
    internal readonly PackScreen Screen = new();
    internal InventoryState Items = items;
    internal KeyBindings Keys = KeyBindings.Standard;
    internal InterfacePage Room = InterfacePage.Fit(1920, 1080);
    internal bool ReadOnly { get; set; }

    internal static PlanetVector At(double distance) => Home with { Y = distance };
    internal static InventoryContainer Chest(ulong id, double distance, params ImmutableArray<InventoryStack> stacks) => new(id, InventoryContainerKind.Chest, At(distance), stacks);
    internal static InventoryContainer Bundle(ulong id, double distance, params ImmutableArray<InventoryStack> stacks) => new(id, InventoryContainerKind.Drop, At(distance), stacks);
    internal static InventoryState Pack(ImmutableArray<InventoryStack> carried, ImmutableArray<InventoryStack> worn, params ImmutableArray<InventoryContainer> near) =>
        new(1, 100, carried, worn, near);

    internal PackCommand? Command => _commands.TryDequeue(out var command) ? command : null;

    internal MenuState Show() => Screen.Show(new(Items, 1, Home, Items.Containers, ReadOnly), Keys, Room);

    internal PackExample Open()
    {
        Screen.Open();
        Show();
        return this;
    }

    /// <summary>One press per picture.</summary>
    internal PackExample Press(params InputControl[] controls)
    {
        foreach (var control in controls)
            Send(MenuKeys.Read(new(1, [new(InputEventKind.Pressed, InputDevice.Keyboard, control, 1, 0, default, 0)], [], null, false)));
        return this;
    }

    internal PackExample Send(params MenuEvent[] events)
    {
        if (Screen.Handle(events, Keys) is { } command)
        {
            _commands.Enqueue(command);
            var change = Do(Items, command);
            Items = change.State;
            Screen.Tell(PackText.Result(change, command.Action));
        }
        if (Screen.IsOpen)
            Show();
        return this;
    }

    private static InventoryChange Do(InventoryState items, PackCommand command) => command.Revision != items.Revision
        ? new(InventoryChangeStatus.Invalid, items, [], [])
        : command.Action switch
        {
            InventoryAction.Transfer => InventoryOperations.Transfer(items, command.Source, command.Destination, command.Slot, command.Quantity, command.AllowOverload),
            InventoryAction.MoveAll => InventoryOperations.MoveAll(items, command.Source, command.Destination, command.AllowOverload),
            InventoryAction.Equip => InventoryOperations.Equip(items, command.Slot),
            InventoryAction.Unequip => InventoryOperations.Unequip(items, command.Slot),
            InventoryAction.Drop => InventoryOperations.Drop(items, command.Slot, command.Quantity, At(1)),
            InventoryAction.PlaceChest => InventoryOperations.PlaceChest(items, command.Slot, At(1)),
            InventoryAction.Dismantle => InventoryOperations.Dismantle(items, command.Source, At(1)),
            _ => InventoryOperations.Relieve(items, At(1)),
        };

    /// <summary>The pack in every typical state, for the previews.</summary>
    internal static IEnumerable<(string Name, Func<InterfacePage, MenuState> Show)> All()
    {
        ImmutableArray<InventoryStack> worn = [new(0, InventoryItem.Backpack, 1), new(1, InventoryItem.Coat, 1), new(2, InventoryItem.Tool, 1), new(4, InventoryItem.ScannerModule, 1)];
        ImmutableArray<InventoryStack> some = [new(0, InventoryItem.Ore, 34), new(1, InventoryItem.Coal, 12), new(2, InventoryItem.Stone, 100), new(3, InventoryItem.Metal, 8), new(4, InventoryItem.Chest, 1)];
        var full = Enumerable.Range(0, InventoryState.BaseSlots).Select(static slot => new InventoryStack((ushort)slot, (slot % 3) switch { 0 => InventoryItem.Stone, 1 => InventoryItem.Coal, _ => InventoryItem.Ore }, (ushort)(slot % 3 == 0 ? 15 : 3 + slot % 4))).ToImmutableArray();
        var stored = Enumerable.Range(0, 14).Select(static slot => new InventoryStack((ushort)slot, slot % 2 == 0 ? InventoryItem.Stone : InventoryItem.Metal, (ushort)(slot % 2 == 0 ? 100 : 3 - slot % 3 / 2))).ToImmutableArray();
        yield return ("empty", With(Pack([], [])));
        yield return ("chest", With(Pack(some, worn, Chest(1, 2.1, new(0, InventoryItem.Metal, 40), new(1, InventoryItem.Stone, 62)))));
        yield return ("action", With(Pack(some, worn, Chest(1, 2.1)), InputControl.Down, InputControl.Equals, InputControl.Minus, InputControl.Minus, InputControl.Right));
        yield return ("full", With(Pack(full, worn[1..], Chest(1, 1.4, stored)), InputControl.T));
        yield return ("bundles", With(Pack(some, worn, Bundle(1, 2.6, new(0, InventoryItem.Coal, 20), new(1, InventoryItem.Ore, 5)), Chest(2, 1.2), Bundle(3, 2.1, new InventoryStack(0, InventoryItem.Weapon, 1))),
            InputControl.Tab, InputControl.Tab));
        yield return ("overloaded", With(Pack([new(0, InventoryItem.Ore, 40), new(1, InventoryItem.Ore, 40), new(2, InventoryItem.Chest, 1)], [], Chest(1, 2, new InventoryStack(0, InventoryItem.Metal, 4)))));
        yield return ("question", With(Pack([new(0, InventoryItem.Ore, 40), new(1, InventoryItem.Ore, 30)], [], Chest(1, 2, new InventoryStack(0, InventoryItem.Metal, 8))), InputControl.Tab, InputControl.T));
        // The most actions at once: too heavy to walk, an empty chest and a second place.
        yield return ("held", With(Pack([.. some.Select(static stack => stack with { Quantity = stack.Item == InventoryItem.Chest ? (ushort)1 : (ushort)40 })], [], Chest(1, 0.5), Bundle(2, 2, new InventoryStack(0, InventoryItem.Tool, 1)))));
        yield return ("worn", With(Pack(some, worn), InputControl.Left));

        static Func<InterfacePage, MenuState> With(InventoryState items, params InputControl[] controls) => room =>
            new PackExample(items) { Room = room }.Open().Press(controls).Show();
    }
}
