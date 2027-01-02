using System.Collections.Immutable;
using Groundwork.Core;
using WorldsYetUnseen.Client;
using WorldsYetUnseen.Interface;

namespace WorldsYetUnseen.Gameplay.Tests;

/// <summary>Devices in view and the building strip with values of the real rules. The tests and the previews use them.</summary>
internal static class BuildExample
{
    internal static readonly PowerDevice
        Generator = new(1, PowerDeviceKind.FuelGenerator, 0, 5),
        Battery = new(2, PowerDeviceKind.Battery, PowerRules.BatteryCapacity / 3),
        Smelter = new(3, PowerDeviceKind.Smelter, PowerRules.MetalEnergy / 2, 7, 3),
        FullSmelter = new(3, PowerDeviceKind.Smelter, 0, (byte)PowerRules.OreCapacity, (byte)PowerRules.MetalCapacity),
        Workbench = new(4, PowerDeviceKind.Workbench, 1, 2, 1, WorkbenchRecipe.DigModule),
        Heater = new(5, PowerDeviceKind.Heater),
        WallLamp = new(6, PowerDeviceKind.WallLamp),
        FloorLamp = new(7, PowerDeviceKind.FloorLamp);

    /// <summary>Everything hangs on the first device.</summary>
    internal static PowerState Grid(params ImmutableArray<PowerDevice> devices) =>
        new(1, devices, [.. devices.Skip(1).Select(device => new PowerCable(devices[0].Id, device.Id))]);

    internal static HudTarget Device(PowerState power, uint id, string? room = null) =>
        DeviceTarget.Read(power, power.Devices.First(device => device.Id == id), KeyBindings.Standard, room);

    internal static HudBuild Build(InventoryState items, ConstructionBlockType type, string? reason, bool ready = false, string? cable = null, bool snap = true) =>
        BuildStrip.Read(items, type, snap, ready, reason, cable, KeyBindings.Standard);

    internal static InventoryState Rich { get; } = WorkbenchExample.Carry(new(0, InventoryItem.Ore, 20), new(1, InventoryItem.Stone, 60), new(2, InventoryItem.Metal, 9));

    internal static IEnumerable<(string Name, HudState State)> All()
    {
        var calm = new HudState("Far Horizon", HudSurvival.Read(SurvivalState.Healthy, default, false, 12, null),
            Tool: new(HudToolKind.Dig, 3, "basalt"), Load: new(8_400, 30_000, 9_000, 40_000, HudLevel.Normal));
        yield return ("device-generator", calm with { Target = Device(Grid(Generator, Battery, Smelter), 1) });
        yield return ("device-battery", calm with { Target = Device(Grid(Battery, Smelter), 2) });
        yield return ("device-full", calm with { Target = Device(Grid(Generator, Battery, FullSmelter), 3) });
        yield return ("device-shortage", calm with { Target = Device(Grid(Generator with { Input = 0 }, Battery with { Energy = 0 }, Smelter), 3) });
        yield return ("device-workbench", calm with { Target = Device(Grid(Generator, Workbench), 4) });
        yield return ("device-heater", calm with { Target = Device(Grid(Generator, Heater), 5, "Air here 4 °C\nThe room is open, larger than 60 m³ for each heater\nor longer than 12 m. Only the air within 3 m gets warmer.") });
        yield return ("device-lamp", calm with { Target = Device(Grid(Battery, WallLamp, FloorLamp), 6) });
        yield return ("device-loose", calm with { Target = Device(Grid(Smelter), 3) });
        var building = calm with { Tool = new(HudToolKind.Build, 0, "coal generator") };
        yield return ("build-nothing", building with { Build = Build(WorkbenchExample.Carry(), ConstructionBlockType.Workbench, "Carry the ore required by the block.") });
        yield return ("build-everything", building with { Build = Build(Rich, ConstructionBlockType.FuelGenerator, "Placement valid.", ready: true) });
        yield return ("build-cable", building with { Build = Build(Rich, ConstructionBlockType.Battery, "Placement valid.", ready: true, cable: "coal generator", snap: false) });
        // The number pad is a natural place for the nine blocks, and its keys have long names.
        var pad = KeyBindings.Standard;
        for (var index = 0; index < 9; index++)
            pad = pad.With(GameKey.Block1 + index, InputControl.Numpad1 + index);
        yield return ("build-number-pad", building with { Build = BuildStrip.Read(Rich, ConstructionBlockType.Battery, true, true, "Placement valid.", null, pad) });
        yield return ("build-lamp", building with { Build = Build(Rich, ConstructionBlockType.FloorLamp, "Placement valid.", ready: true) });
        yield return ("build-question", building with { Build = Build(Rich, ConstructionBlockType.Battery, null) with { Question = BuildStrip.AskOverload("34.2/30 kg · 31/40 L\nLoad 114% · weight limits") } });
        var notices = new HudNotices();
        notices.Raise("Autosave failed. Your earlier saves were kept.\nCheck storage access and free space, or press F5 to save.", HudTopic.Autosave, HudSeverity.Error, 1);
        notices.Raise("Power shortage. Refuel a generator or build another one.", HudTopic.Power, HudSeverity.Warning, 1);
        notices.Raise("Aim at a generator, battery, smelter, workbench, heater, lamp or junction within 4 m.", HudTopic.Build, HudSeverity.Warning, 1);
        yield return ("build-trouble", building with
        {
            Vitals = HudSurvival.Read(new(6_100, -10_000, 0, 0), default, false, -38, null), Load = new(34_200, 30_000, 31_000, 40_000, HudLevel.Warning),
            Build = Build(Rich, ConstructionBlockType.Bed, "A placed block occupies the footprint."), Notices = notices.Read(1), Latest = notices.Latest(1)
        });
    }

    /// <summary>A second after the state has begun, so everything has appeared.</summary>
    internal static HudFrame Still(HudState state)
    {
        var display = new HudDisplay();
        for (var now = 1; now < 1_000; now += 100)
            display.Update(state, HudMode.Contextual, false, now);
        return display.Update(state, HudMode.Contextual, false, 1_000);
    }
}
