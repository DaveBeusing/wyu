using WorldsYetUnseen.Client;
using WorldsYetUnseen.Interface;
using WorldsYetUnseen.Interface.Tests;
using static WorldsYetUnseen.Gameplay.Tests.BuildExample;

namespace WorldsYetUnseen.Gameplay.Tests;

/// <summary>Values of the devices and the building strip against the rules.</summary>
internal static class BuildStripTests
{
    internal static void DevicesShowTheirValuesAsBars()
    {
        var smelter = Device(Grid(Generator, Battery, FullSmelter), 3).Reading!;
        Check(smelter.Bars[0] == new HudBar("ORE", $"{PowerRules.OreCapacity} / {PowerRules.OreCapacity}", 1) &&
            smelter.Bars[1] is { Name: "METAL", Value: 1 } && smelter.Bars[2] is { Name: "NEXT", Value: 0 } && smelter.Bars[3].Name == "STORED" &&
            smelter.Warning is null, $"A full smelter shows {string.Join(", ", smelter.Bars)}");
        foreach (var (name, state) in All())
            if (state.Target is { Reading: { } reading, Details: { } text })
            {
                var bars = reading.Bars;
                for (var index = 0; index < bars.Count; index++)
                    Check(bars[index].Value is >= 0 and <= 1 && (bars[index].Name != "MADE" || index % 2 == 0 && bars[index + 1].Name == "USED"), $"{name}: {bars[index]} at {index}");
                // Both forms tell the same trouble.
                Check(reading.Warning is null ? !text.Contains("SHORTAGE", StringComparison.Ordinal) && !text.Contains("Not connected", StringComparison.Ordinal)
                    : text.Contains(reading.Warning, StringComparison.Ordinal), $"{name}: {reading.Warning}");
            }
        Check(Device(Grid(Generator with { Input = 0 }, Smelter), 3).Reading is { Warning: "POWER SHORTAGE: 1.0 kW missing" } empty &&
            empty.Bars[5] is { Name: "USED", Level: HudLevel.Warning, Value: 0 }, "A shortage has no warning.");
        Check(Device(Grid(Smelter), 3).Reading is { Warning: "Not connected. Press B, then C to lay a cable.", Bars.Count: 3 }, "A loose device shows a network.");
        Check(Device(Grid(Generator, Heater with { Input = 1 }), 5, "Air here 4 °C").Reading!.State == "Off\nAir here 4 °C", "A heater that is off");
        var lamp = Device(Grid(Battery, WallLamp, FloorLamp), 6);
        Check(lamp is { Name: "Wall lamp", Reading: { State: "Uses 0.1 of 0.1 kW", Warning: null } lit } && lamp.Actions[0].Label == "switch off" &&
            lit.Bars[0] == new HudBar("LIGHT", "100 %", 1) && lit.Bars[1].Name == "STORED", $"A lamp shows {lamp.Details}");
        Check(Device(Grid(Battery, WallLamp with { Input = 1 }), 6) is { Reading.State: "Off" } off && off.Actions[0].Label == "switch on" && off.Details!.StartsWith("Off\n", StringComparison.Ordinal), "A lamp that is off");
    }

    internal static void TheStripCountsWhatIsMissing()
    {
        foreach (var (type, index) in BuildStrip.Types.Select(static (type, index) => (type, index)))
            foreach (var items in new[] { WorkbenchExample.Carry(), Rich, WorkbenchExample.Carry(new InventoryStack(0, InventoryItem.Ore, 9)) })
            {
                var build = Build(items, type, "Placement valid.", ready: true);
                ConstructionBlocks.TryGet(type, out var block);
                Check(build.Chosen == index && build.Cost.Count == block.Cost.Length, $"{type} is at {build.Chosen}.");
                var fits = int.MaxValue;
                for (var cost = 0; cost < block.Cost.Length; cost++)
                {
                    Check(build.Cost[cost].Needed == block.Cost[cost].Quantity && build.Cost[cost].Carried == items.Count(block.Cost[cost].Item), $"{type}: {build.Cost[cost]}");
                    fits = Math.Min(fits, items.Count(block.Cost[cost].Item) / block.Cost[cost].Quantity);
                }
                Check(build.Blocks[index].Affordable == fits && fits > 0 == (build.Cost.Span.ToArray().Sum(static cost => cost.Missing) == 0), $"{type}: {build.Blocks[index]}");
            }
        Check(Build(Rich, ConstructionBlockType.Bed, null).Actions[3].Key == "R" && Build(Rich, ConstructionBlockType.Battery, null).Actions[3].Key != "R", "A bed only turns level.");

        // Both lamps share the last key. Every other key keeps its block.
        for (var index = 0; index < BuildStrip.Types.Length; index++)
        {
            var first = BuildStrip.Choose(index, index == 0 ? ConstructionBlockType.Bed : ConstructionBlockType.StoneCube);
            var again = BuildStrip.Choose(index, first);
            Check(first == BuildStrip.Types[index] && BuildStrip.Choose(index, again) == first &&
                again == (first == ConstructionBlockType.WallLamp ? ConstructionBlockType.FloorLamp : first), $"Key {index + 1} gives {first} and {again}.");
        }
        var floor = Build(Rich, ConstructionBlockType.FloorLamp, null);
        Check(floor is { Name: "floor lamp", Chosen: 9 } && floor.Blocks[9] is { Key: "0", Name: "lamp", Icon: Icon.FloorLamp, Affordable: 4 } && floor.Cost.Count == 2 &&
            floor.Actions.Span.ToArray().Any(static action => action is { Kind: HudActionKind.Other, Key: "0", Label: "wall lamp" }), $"The floor lamp is shown as {floor.Blocks[9]}.");
        foreach (var (type, snap, turns) in new[] { (ConstructionBlockType.WallLamp, true, false), (ConstructionBlockType.WallLamp, false, true), (ConstructionBlockType.FloorLamp, true, true) })
            Check(Build(Rich, type, null, snap: snap).Actions.Span.ToArray().Any(static action => action.Kind == HudActionKind.Turn) == turns, $"{type} offers a turn that does nothing, or none.");
        Check(Build(Rich, ConstructionBlockType.Bed, null).Actions.Span.ToArray().All(static action => action.Kind != HudActionKind.Other), "A bed has no other form.");
    }

    internal static void TheSidebarKeepsTheWordsOfBuilding()
    {
        var calm = new HudState("Far Horizon", HudSurvival.Read(SurvivalState.Healthy, default, false, null, null));
        string Text(HudBuild build) => HudText.Sidebar(calm with { Build = build })!;
        var text = Text(Build(WorkbenchExample.Carry(new InventoryStack(0, InventoryItem.Ore, 5)), ConstructionBlockType.Workbench, "Carry the ore required by the block.", cable: "coal generator", snap: false));
        Check(text.StartsWith("Build · workbench · 8 ore (3 missing) + 20 stone (20 missing) · Snap off\nCarry the ore required by the block.\n" +
            "Cable from the coal generator. Aim at the other device and press C.\n\n1 cube · 2 long · 3 generator\n4 battery · 5 smelter", StringComparison.Ordinal), text);
        var question = Text(Build(Rich, ConstructionBlockType.Battery, null) with { Question = BuildStrip.AskOverload("34 kg") });
        Check(question == "Dismantle would overload you\n34 kg\nEnter confirm · Esc cancel", question);
    }

    internal static void EveryStateFitsEveryWindow()
    {
        foreach (var (name, state) in All())
        {
            var frame = Still(state);
            ViewTests.Fits(name, page =>
            {
                var view = new HudView(new ViewTests.WideMeasure());
                view.Update(frame, page);
                return view;
            });
            // What is wrong and how to help stays also in the smallest window.
            var small = new HudView(new ViewTests.WideMeasure());
            small.Update(frame, InterfacePage.Fit(960, 540));
            var words = string.Join('\n', small.Marks.ToArray().Select(static mark => mark.Text));
            if (state.Target?.Reading?.Warning is { } warning)
                Check(words.Contains(warning, StringComparison.Ordinal), $"{name} hides {warning}");
            foreach (var block in state.Build is { Question: null } strip ? strip.Blocks.Span : default)
                Check(small.Marks.ToArray().Any(mark => mark.Text == block.Key && mark.Box.Width >= new ViewTests.WideMeasure().Measure(block.Key, mark.Style).Width), $"{name} cuts the key {block.Key}");
            if (state.Build is { Question: null } build)
                foreach (var cost in build.Cost.Span)
                    Check(cost.Missing == 0 || words.Contains($"{cost.Missing} MISSING", StringComparison.Ordinal), $"{name} hides {cost}");
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
