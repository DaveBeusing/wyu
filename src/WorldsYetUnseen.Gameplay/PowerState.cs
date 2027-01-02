using System.Collections.Immutable;

namespace WorldsYetUnseen.Gameplay;

public enum PowerDeviceKind : byte
{
    FuelGenerator = 1,
    Battery = 2,
    Smelter = 3,
    Junction = 4,
    Workbench = 5,
    Heater = 6,
    WallLamp = 7,
    FloorLamp = 8
}

/// <summary>
/// Starting values of the first power supply. Energy is counted in watts per simulation step, so every step adds and
/// subtracts whole numbers. One kWh is one kilowatt for one in-game hour, which is 1,500 steps or 25 seconds.
/// </summary>
public static class PowerRules
{
    public const int StepsPerHour = 1_500;
    public const int KilowattHour = 1_000 * StepsPerHour;

    public const int GeneratorWatts = 2_000;
    public const int CoalEnergy = 4 * KilowattHour;
    public const int CoalCapacity = 40;

    public const int BatteryWatts = 2_000;
    public const int BatteryCapacity = 8 * KilowattHour;

    public const int SmelterWatts = 1_000;
    public const int MetalEnergy = 2 * KilowattHour;
    public const int OrePerMetal = 2;
    public const int OreCapacity = 40;
    public const int MetalCapacity = 40;

    public const int WorkbenchWatts = 1_000;
    /// <summary>Pieces that one workbench holds, unfinished and finished together.</summary>
    public const int WorkbenchPieces = 8;

    public const int HeaterWatts = 1_000;
    /// <summary>Heat that a heater and its surroundings give off in every step.</summary>
    public const int HeaterLossWatts = 200;
    /// <summary>Full heat. It takes one hour at full power and is gone four hours after the last power.</summary>
    public const int HeaterCapacity = 4 * StepsPerHour * HeaterLossWatts;
}

/// <param name="Id">Construction block that this device belongs to.</param>
/// <param name="Energy">Rest of the burning coal, battery charge, progress of the current metal or piece, or heat of a heater.</param>
/// <param name="Input">Coal of a generator or ore of a smelter, or unfinished pieces of a workbench. One for a heater or a lamp that is switched off.</param>
/// <param name="Output">Finished metal of a smelter or finished pieces of a workbench.</param>
/// <param name="Recipe">What a workbench makes, as long as it holds a piece.</param>
public readonly record struct PowerDevice(uint Id, PowerDeviceKind Kind, int Energy = 0, byte Input = 0, byte Output = 0,
    WorkbenchRecipe Recipe = WorkbenchRecipe.None)
{
    public bool IsValid() => Id != 0 && Energy >= 0 &&
        (Kind == PowerDeviceKind.Workbench || Recipe == WorkbenchRecipe.None) && Kind switch
    {
        PowerDeviceKind.FuelGenerator => Energy < PowerRules.CoalEnergy && Input <= PowerRules.CoalCapacity && Output == 0,
        PowerDeviceKind.Battery => Energy <= PowerRules.BatteryCapacity && Input == 0 && Output == 0,
        PowerDeviceKind.Smelter => Energy < PowerRules.MetalEnergy && Input <= PowerRules.OreCapacity &&
            Output <= PowerRules.MetalCapacity,
        PowerDeviceKind.Junction => Energy == 0 && Input == 0 && Output == 0,
        PowerDeviceKind.Workbench when Input == 0 && Output == 0 => Energy == 0 && Recipe == WorkbenchRecipe.None,
        PowerDeviceKind.Workbench => Input + Output <= PowerRules.WorkbenchPieces &&
            (Input == 0 ? Energy == 0 && WorkbenchRecipes.EnergyOf(Recipe) != 0 : Energy < WorkbenchRecipes.EnergyOf(Recipe)),
        PowerDeviceKind.Heater => Energy <= PowerRules.HeaterCapacity && Input <= 1 && Output == 0,
        PowerDeviceKind.WallLamp or PowerDeviceKind.FloorLamp => Energy == 0 && Input <= 1 && Output == 0,
        _ => false
    };
}

/// <summary>A laid cable. The lower device ID comes first.</summary>
public readonly record struct PowerCable(uint First, uint Second);

/// <summary>Immutable power supply of one world. Devices are ordered by ID and cables by both ends.</summary>
public sealed record PowerState(ulong Revision, ImmutableArray<PowerDevice> Devices, ImmutableArray<PowerCable> Cables)
{
    public const int MaximumDevices = 48;
    public const int MaximumCables = 96;
    public static PowerState Empty { get; } = new(1, [], []);

    public bool TryGetDevice(uint id, out PowerDevice device)
    {
        var index = DeviceIndex(id);
        device = index >= 0 ? Devices[index] : default;
        return index >= 0;
    }

    public bool IsValid()
    {
        if (Revision == 0 || Devices.IsDefault || Cables.IsDefault || Devices.Length > MaximumDevices ||
            Cables.Length > MaximumCables)
            return false;
        uint previousId = 0;
        foreach (var device in Devices)
        {
            if (!device.IsValid() || device.Id <= previousId)
                return false;
            previousId = device.Id;
        }
        PowerCable previous = default;
        foreach (var cable in Cables)
        {
            if (cable.First >= cable.Second || Compare(previous, cable) >= 0 ||
                DeviceIndex(cable.First) < 0 || DeviceIndex(cable.Second) < 0)
                return false;
            previous = cable;
        }
        return true;
    }

    /// <summary>Index of a device, or the complement of the index where it belongs.</summary>
    internal int DeviceIndex(uint id)
    {
        var (lower, upper) = (0, Devices.Length - 1);
        while (lower <= upper)
        {
            var middle = (lower + upper) / 2;
            var candidate = Devices[middle].Id;
            if (candidate == id)
                return middle;
            if (candidate < id)
                lower = middle + 1;
            else
                upper = middle - 1;
        }
        return ~lower;
    }

    internal static int Compare(PowerCable left, PowerCable right) =>
        left.First != right.First ? left.First.CompareTo(right.First) : left.Second.CompareTo(right.Second);
}
