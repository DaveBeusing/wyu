using System.Collections.Immutable;
using System.Diagnostics;
using Groundwork.Core;
using WorldsYetUnseen.Client;
using WorldsYetUnseen.Interface;
using static WorldsYetUnseen.Gameplay.Tests.PackExample;

namespace WorldsYetUnseen.Gameplay.Tests;

internal static class PackScreenTests
{
    private static InventoryStack Stack(ushort slot, InventoryItem item, int quantity = 1) => new(slot, item, (ushort)quantity);

    internal static void EveryActionHasItsKey()
    {
        var pack = new PackExample(Pack([Stack(0, InventoryItem.Ore, 30), Stack(1, InventoryItem.Tool), Stack(2, InventoryItem.Chest)], [], Chest(1, 2))).Open();
        Done(pack.Press(InputControl.T), InventoryAction.Transfer, "Moved: Ore ×30. Stayed: Tool ×1, Chest ×1.", destination: 1, quantity: 30);
        Done(pack.Press(InputControl.E), InventoryAction.Equip, "Put on: Tool ×1.", slot: 1);
        Done(pack.Press(InputControl.B), InventoryAction.PlaceChest, "The chest is set up.", slot: 2);
        // The nearest chest is the new one, but the chosen one stays.
        Check(pack.Press(InputControl.Left).Show() is { Source: MenuRegion.Slots, Selected.Label: "No backpack" }, "Worn things lie to the left");
        Done(pack.Press(InputControl.Right, InputControl.Right, InputControl.E), InventoryAction.Unequip, "Taken off: Tool ×1.", slot: 2);
        pack.Press(InputControl.Tab);
        Check(pack.Show() is { Source: MenuRegion.Beside, Selected.Label: "Ore" }, "Tab goes to the chosen chest");
        Done(pack.Press(InputControl.A), InventoryAction.MoveAll, "Moved: Ore ×30. Nothing stayed.", source: 1, quantity: 30);
        pack.Press(InputControl.Minus);
        Done(pack.Press(InputControl.Down, InputControl.Minus, InputControl.Minus, InputControl.G), InventoryAction.Drop, null, slot: null, quantity: null);
        Done(pack.Press(InputControl.X), InventoryAction.Dismantle, "The chest and its contents lie in one bundle.", source: 1, quantity: null, slot: null);
        pack.Items = Pack([Stack(0, InventoryItem.Ore, 40), Stack(1, InventoryItem.Ore, 40), Stack(2, InventoryItem.Ore, 40)], []);
        pack.Show();
        Check(pack.Items.Load.MovementHeld, "The example is light");
        Done(pack.Press(InputControl.R), InventoryAction.Relieve, "Everything you carried lies in one bundle.", quantity: null, slot: null);
        Check(pack.Press(InputControl.I).Screen.IsOpen == false, "The key of the inventory closes it");
        var unseen = new PackExample(InventoryState.Empty);
        unseen.Screen.Open();
        Check(!unseen.Press(InputControl.Escape).Screen.IsOpen, "Escape closes a pack that was never shown");

        static void Done(PackExample pack, InventoryAction action, string? notice, ulong source = 0, ulong destination = 0, int? slot = 0, int? quantity = 1)
        {
            Check(pack.Command is { } command && command.Action == action && command.Source == source && command.Destination == destination &&
                (slot is null || command.Slot == slot) && (quantity is null || command.Quantity == quantity) && !command.AllowOverload, $"{action}: {pack.Show().Page.Notice}");
            Check(notice is null || pack.Show().Page.Notice == notice, $"{action} tells {pack.Show().Page.Notice}");
        }
    }

    internal static void AnOverloadIsConfirmedForWhatWasShown()
    {
        PackExample Near(int metal) => new PackExample(Pack([Stack(0, InventoryItem.Ore, 40), Stack(1, InventoryItem.Ore, 36)], [], Chest(1, 2, Stack(0, InventoryItem.Metal, metal)))).Open().Press(InputControl.Tab);

        var pack = Near(6);
        Check(pack.Show().Page.Gauges[0] is { Planned: > 1.09f and < 1.11f, Text: "19.0 → 22.0 / 20 kg" }, $"{pack.Show().Page.Gauges[0]}");
        pack.Press(InputControl.T);
        Check(pack.Command is null && pack.Show() is { Mode: MenuMode.Ask, OnConfirm: true }, "An overload needs an answer");
        pack.Press(InputControl.Escape);
        Check(pack.Command is null && pack.Screen.IsOpen && pack.Show() is { Mode: MenuMode.Browse, Page.Notice: "Nothing was moved." }, "Escape cancels only the move");
        pack.Press(InputControl.T, InputControl.Enter);
        Check(pack.Command is { AllowOverload: true, Quantity: 6, Source: 1 } && pack.Items.Load.Overloaded, "Enter confirms");

        // The answer never belongs to another state of the world.
        pack = Near(6).Press(InputControl.T);
        pack.Items = pack.Items with { Revision = 2 };
        Check(pack.Press(InputControl.Enter).Command is not { } late || late.Revision == 1 && pack.Items.Revision == 2, "An old answer moved something");
        pack = Near(6).Press(InputControl.T);
        pack.Items = pack.Items with { Revision = 2 };
        Check(pack.Show().Mode == MenuMode.Browse && pack.Press(InputControl.Right).Command is null, "A changed world ends the question");
        // The chest leaves the reach, and another one stays. Enter must take nothing from that one.
        pack = Near(6);
        pack.Items = pack.Items with { Containers = [.. pack.Items.Containers, Chest(2, 2.5, Stack(0, InventoryItem.Metal, 6))] };
        pack.Show();
        pack.Press(InputControl.T);
        Check(pack.Show().Mode == MenuMode.Ask, "The first chest");
        pack.Items = pack.Items with { Containers = pack.Items.Containers.RemoveAt(0) };
        Check(pack.Show().Mode == MenuMode.Browse && pack.Press(InputControl.Enter).Command is not { AllowOverload: true }, "The answer went to another chest");

        pack = Near(12);
        Check(pack.Press(InputControl.T).Command is null && pack.Show() is { Mode: MenuMode.Browse, Page.Notice.Length: > 0 }, "More than 120 % is never offered");
        Check(pack.Press(InputControl.Minus).Show().Page.Actions[0] is { Label: "Take 11" }, "The amount");
        pack.Press(InputControl.A);
        Check(pack.Show().Mode == MenuMode.Ask, "All of it needs an answer too");
        Check(pack.Press(InputControl.Enter).Command is { Action: InventoryAction.MoveAll, AllowOverload: true } &&
            pack.Show().Page.Notice.Contains("Stayed: Metal ×", StringComparison.Ordinal), $"All that fits: {pack.Show().Page.Notice}");
    }

    internal static void TheSelectionStaysWithItsStack()
    {
        var pack = new PackExample(Pack([Stack(0, InventoryItem.Coal, 5), Stack(1, InventoryItem.Ore, 30), Stack(2, InventoryItem.Stone, 90), Stack(3, InventoryItem.Coal, 7)], [], Chest(1, 2))).Open();
        pack.Press(InputControl.Down, InputControl.Down, InputControl.Minus);
        Check(pack.Show().Selected is MenuButton { Label: "Stone", Value: "×90" }, "The third row");
        // A device takes the first stack and adds to another one.
        pack.Items = pack.Items with { Revision = 2, Carried = [Stack(1, InventoryItem.Ore, 31), Stack(2, InventoryItem.Stone, 90), Stack(3, InventoryItem.Coal, 7)] };
        Check(pack.Show() is { Selection: 1, Selected.Label: "Stone" } && pack.Show().Page.Actions[0].Label == "Store 89", "The selection moved to another stack");
        // By name, weight and amount.
        pack.Press(InputControl.Right);
        for (var step = 0; step < 20 && pack.Show().Focused?.Id != "sort"; step++)
            pack.Press(InputControl.Down);
        foreach (var first in new[] { "Coal", "Stone", "Stone", "Ore" })
        {
            pack.Press(InputControl.Enter);
            Check(pack.Show() is { Selected.Label: "Stone" } state && state.Page.Items[0].Label == first && pack.Items.Carried[0].Item == InventoryItem.Ore, $"{first}: the order is only for the display");
        }

        // When the stack is gone, the neighbor is selected as a whole.
        pack = new PackExample(Pack([Stack(0, InventoryItem.Coal, 5), Stack(1, InventoryItem.Ore, 30), Stack(2, InventoryItem.Stone, 90)], [], Chest(1, 2))).Open();
        pack.Press(InputControl.Down, InputControl.Minus, InputControl.Minus);
        pack.Items = pack.Items with { Revision = 2, Carried = [Stack(0, InventoryItem.Coal, 5), Stack(2, InventoryItem.Stone, 90)] };
        Check(pack.Show().Selected?.Label == "Stone" && pack.Show().Page.Actions[0].Label == "Store 90", pack.Show().Page.Actions[0].Label);
    }

    internal static void EveryContainerInReachCanBeChosen()
    {
        var pack = new PackExample(Pack([Stack(0, InventoryItem.Ore, 5)], [], Bundle(1, 2.6, Stack(0, InventoryItem.Coal, 20)), Chest(2, 1.2, Stack(0, InventoryItem.Metal)), Bundle(3, 2.1, Stack(0, InventoryItem.Weapon)))).Open();
        string Heading() => pack.Show().Page.Beside!.Heading.Title;
        Check(Heading() == "CHEST 2/3", $"The nearest one comes first: {Heading()}");
        Check(pack.Press(InputControl.Tab).Show().Selected?.Label == "Metal" && pack.Press(InputControl.Tab).Show().Selected?.Label == "Weapon" &&
            pack.Press(InputControl.Tab).Show().Selected?.Label == "Coal", "Tab goes around");
        pack.Press(InputControl.Left);
        Check(pack.Press(InputControl.T).Command is null && pack.Show().Page.Notice.StartsWith("A bundle takes nothing", StringComparison.Ordinal), "A refusal says why");
        // The last stack of a bundle removes it, and the nearest one is next.
        Check(pack.Press(InputControl.Tab, InputControl.A).Command is { Source: 1 } && Heading() == "CHEST 1/2", Heading());

        pack = new PackExample(Pack([Stack(0, InventoryItem.Ore, 5)], [])).Open();
        pack.Press(InputControl.T);
        Check(pack.Command is null && pack.Show().Page.Notice == "No chest or bundle is in reach.", "Nothing is near");
        pack.ReadOnly = true;
        pack.Show();
        Check(pack.Press(InputControl.G).Command is null && pack.Show().Page.Actions.Where(static action => action.Shortcut is not null and not { Name: "-" }).All(static action => action.Unavailable is not null),
            "A world that is read-only changes");
    }

    internal static void TheMouseSelectsAndMoves()
    {
        foreach (var room in new[] { InterfacePage.Fit(1920, 1080), InterfacePage.Fit(960, 540) })
        {
            var pack = new PackExample(Pack([Stack(0, InventoryItem.Coal, 5), Stack(1, InventoryItem.Ore, 30)], [Stack(2, InventoryItem.Tool)], Chest(1, 2, Stack(0, InventoryItem.Metal, 9)))) { Room = room }.Open();
            MenuLayout Layout() => pack.Show() is var state ? new(state.Page, room, state.First, state.FirstBeside, state.BesideInUse) : default;
            void Click(Box box, bool twice = false, float across = 0.5f)
            {
                var (x, y) = ((box.Left + box.Width * across) * room.Scale, (box.Top + box.Bottom) / 2 * room.Scale);
                pack.Send(MenuEvent.Down(x, y)).Send(MenuEvent.Up(x, y));
                if (twice)
                    pack.Send(MenuEvent.DownTwice(x, y)).Send(MenuEvent.Up(x, y));
            }

            // Without a chest in reach, the first thing to do with clothes and tools is to put them on.
            PackExample ClickTool(params InventoryContainer[] near)
            {
                var example = new PackExample(Pack([Stack(0, InventoryItem.Coal, 5), Stack(1, InventoryItem.Tool)], [], [.. near])) { Room = room }.Open();
                var tool = new MenuLayout(example.Show().Page, room, 0).Item(1);
                foreach (var press in new Func<float, float, MenuEvent>[] { MenuEvent.Down, MenuEvent.Up, MenuEvent.DownTwice, MenuEvent.Up })
                    example.Send(press((tool.Left + tool.Right) / 2 * room.Scale, (tool.Top + tool.Bottom) / 2 * room.Scale));
                return example;
            }

            var alone = ClickTool();
            Check(alone.Items.Equipped is [{ Item: InventoryItem.Tool }] && alone.Items.Carried.Length == 1, $"A double click puts the tool on: {alone.Show().Page.Notice}");
            Check(ClickTool(Bundle(2, 1, Stack(0, InventoryItem.Coal, 2))).Items.Equipped.Length == 1, "Also beside a bundle, which takes nothing");
            Check(ClickTool(Chest(1, 2)).Items is { Equipped.IsEmpty: true, Carried.Length: 1 }, "A chest in reach takes the tool");
            var full = ClickTool(Chest(1, 2, [.. Enumerable.Range(0, InventoryState.ChestSlots).Select(static slot => Stack((ushort)slot, InventoryItem.Tool))]));
            Check(full.Items is { Equipped.IsEmpty: true, Carried.Length: 2 } && full.Show().Page.Notice.Length > 0, "A full chest refuses it, and the player wears nothing unasked");

            Click(Layout().Item(1));
            Check(pack.Show().Selected?.Label == "Ore" && pack.Command is null, "A click only selects");
            var amount = pack.Show().Page.Actions.ToList().FindIndex(static action => action is MenuAmount);
            Click(Layout().Action(amount), across: 0.75f);
            Check(pack.Show().Page.Actions[amount] is MenuAmount { Amount: 1 }, "From all to one");
            Click(Layout().Action(amount), across: 0.75f);
            Click(Layout().Action(amount), across: 0.93f);
            Check(pack.Show().Page.Actions[amount] is MenuAmount { Amount: 16 }, "Half and one more");
            var (x, y) = ((Layout().Action(amount).Left + 20) * room.Scale, (Layout().Action(amount).Top + 20) * room.Scale);
            pack.Send(MenuEvent.Move(x, y), MenuEvent.Wheel(-360));
            Check(pack.Show().Page.Actions[amount] is MenuAmount { Amount: 13 }, "The wheel");
            Click(Layout().Item(1), twice: true);
            Check(pack.Command is { Action: InventoryAction.Transfer, Quantity: 13, Slot: 1, Destination: 1 }, "A double click moves the amount");
            if (room.IsCompact)
            {
                Click(Layout().BesideHeading);
                Check(pack.Show().Source == MenuRegion.Beside, "The heading opens the other list");
            }
            Click(Layout().Beside(0), twice: true);
            Check(pack.Command is { Action: InventoryAction.Transfer, Source: 1, Quantity: 9 }, "And back");
            Click(Layout().Slot(2), twice: true);
            Check(pack.Command is { Action: InventoryAction.Unequip, Slot: 2 }, "And takes off");
        }
    }

    /// <summary>PlayCheck reads these words.</summary>
    internal static void ThePresentPanelShowsTheSelection()
    {
        var pack = new PackExample(InventoryState.Starter).Open();
        var text = PackScreen.Panel(pack.Show());
        Check(text.StartsWith("Inventory · Carried\n", StringComparison.Ordinal) && text.Contains("\n> Chest ×1\n  Backpack ×1\n", StringComparison.Ordinal), text);
        for (var row = 0; row < 8 && !PackScreen.Panel(pack.Show()).Contains("> Tool ×", StringComparison.Ordinal); row++)
            pack.Press(InputControl.Down);
        Check(PackScreen.Panel(pack.Press(InputControl.E).Show()).Contains("Put on: Tool ×1.", StringComparison.Ordinal) && pack.Items.Equipped.Length == 1, "The tool");
        foreach (var (name, show) in All())
        {
            var state = show(InterfacePage.Fit(1920, 1080));
            Check(new MenuLayout(state.Page, InterfacePage.Fit(960, 540), 0).Rows >= 3, $"{name}: too few rows in the smallest window");
            text = PackScreen.Panel(state);
            Check(text.Split('\n') is { Length: <= 20 } lines && lines.All(static line => line.Length <= 110), $"{name}: {text}");
            Check(state.Page.Actions.Count <= MenuPage.MaximumActions, name);
        }
    }

    /// <summary>Many keys in any order. The pack never loses or makes a thing, and it moves what its button names.</summary>
    internal static void NoOrderOfKeysLosesAThing()
    {
        InputControl[] keys = [InputControl.Up, InputControl.Down, InputControl.Left, InputControl.Right, InputControl.Tab, InputControl.Enter, InputControl.Escape,
            InputControl.T, InputControl.A, InputControl.E, InputControl.G, InputControl.B, InputControl.X, InputControl.R, InputControl.Minus, InputControl.Equals];
        var random = new Random(494);
        var commands = 0;
        for (var run = 0; run < 20; run++)
        {
            var pack = new PackExample(Pack([Stack(0, InventoryItem.Ore, 34), Stack(1, InventoryItem.Coal, 12), Stack(2, InventoryItem.Chest), Stack(3, InventoryItem.Tool)],
                [Stack(0, InventoryItem.Backpack), Stack(1, InventoryItem.Coat)], Chest(1, 2, Stack(0, InventoryItem.Metal, 40), Stack(1, InventoryItem.Stone, 62)), Bundle(2, 1, Stack(0, InventoryItem.Coal, 20)))).Open();
            var all = Things(pack.Items);
            for (var step = 0; step < 200; step++)
            {
                if (!pack.Screen.IsOpen)
                    pack.Open();
                var label = pack.Show().Page.Actions.FirstOrDefault(static action => action.Shortcut?.Name == "T")?.Label;
                var key = keys[random.Next(keys.Length)];
                pack.Press(key);
                if (pack.Command is not { } command)
                    continue;
                commands++;
                Check(key != InputControl.T || label!.EndsWith($" {command.Quantity}", StringComparison.Ordinal), $"{label} moved {command.Quantity}");
                Check(Things(pack.Items).SequenceEqual(all), $"Run {run}, step {step}: {command}");
            }
        }
        Check(commands > 100, $"Only {commands} commands");

        static IEnumerable<(InventoryItem, int)> Things(InventoryState items) => [.. items.Carried.Concat(items.Equipped).Concat(items.Containers.SelectMany(static owner => owner.Stacks))
            // A chest in the world is a thing too.
            .Concat(items.Containers.Where(static owner => owner.Kind == InventoryContainerKind.Chest).Select(static _ => Stack(0, InventoryItem.Chest)))
            .GroupBy(static stack => stack.Item).Select(static group => (group.Key, group.Sum(static stack => stack.Quantity))).OrderBy(static thing => thing.Key)];
    }

    internal static void AnUnchangedPackDoesNoWork()
    {
        var chest = Enumerable.Range(0, InventoryState.ChestSlots).Select(static slot => Stack((ushort)slot, InventoryItem.Stone, 100)).ToImmutableArray();
        var pack = new PackExample(Pack([.. Enumerable.Range(0, 24).Select(static slot => Stack((ushort)slot, InventoryItem.Ore, 4))], [Stack(0, InventoryItem.Backpack)], Chest(1, 2, chest))).Open();
        var state = pack.Show();
        Check(ReferenceEquals(state, pack.Show()), "An unchanged pack is built again");
        var start = Stopwatch.GetTimestamp();
        for (var round = 0; round < 50; round++)
            pack.Press(InputControl.Down);
        var time = Stopwatch.GetElapsedTime(start) / 50;
        Console.WriteLine($"Pack: {time.TotalMilliseconds:F3} ms for one step in a full pack and chest");
        Check(time < TimeSpan.FromMilliseconds(20), $"One step takes {time}");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
