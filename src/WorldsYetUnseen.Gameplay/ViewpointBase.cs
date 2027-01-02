using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay;

/// <summary>A small supplied base for image checks: a shelter that is open to the viewer, with every power device,
/// a bed and a generator beside it. Nothing of it depends on a player or a clock.</summary>
public static class ViewpointBase
{
    // In grid cells of 25 cm. The shelter is 6 m wide, 4 m deep and 2.5 m high inside.
    private const int Left = -12, Right = 12, Back = -8, Front = 8, Roof = 11;
    // The ground of the chosen place varies by a few centimetres.
    private const double Sunk = .1;

    /// <param name="ground">The place on the ground under the middle of the base.</param>
    public static (ConstructionState Construction, PowerState Power) Build(PlanetVector ground)
    {
        var length = ConstructionMath.Length(ground);
        if (!ConstructionAnchor.TryCreate(ConstructionMath.Scale(ground, (length - Sunk) / length), out var anchor))
            throw new ArgumentOutOfRangeException(nameof(ground));
        var blocks = new List<ConstructionBlock>();
        uint id = 1;
        for (var z = Back; z < Front; z++)
            for (var x = Left; x < Right; x += 2)
            {
                Add(x, 0, z, ConstructionBlockType.StoneLong);
                Add(x, Roof, z, ConstructionBlockType.StoneLong);
            }
        for (var y = 1; y < Roof; y++)
        {
            for (var x = Left; x < Right; x += 2)
                Add(x, y, Back, ConstructionBlockType.StoneLong);
            for (var z = Back + 1; z < Front; z++)
                Add(Left, y, z, ConstructionBlockType.StoneCube);
            Add(Right - 1, y, Front - 1, ConstructionBlockType.StoneCube);
        }
        Add(-10, 1, 1, ConstructionBlockType.Bed);
        PowerDevice[] devices =
        [
            new(Add(14, 0, -3, ConstructionBlockType.FuelGenerator), PowerDeviceKind.FuelGenerator, 0, PowerRules.CoalCapacity),
            new(Add(8, 1, -6, ConstructionBlockType.Heater), PowerDeviceKind.Heater, PowerRules.HeaterCapacity),
            new(Add(2, 1, -6, ConstructionBlockType.Workbench), PowerDeviceKind.Workbench),
            new(Add(-4, 1, -6, ConstructionBlockType.Smelter), PowerDeviceKind.Smelter, 0, PowerRules.OreCapacity),
            new(Add(-10, 1, -6, ConstructionBlockType.Battery), PowerDeviceKind.Battery, PowerRules.BatteryCapacity),
        ];
        return (new(1, id + 1, [anchor with { Id = 1 }], [.. blocks]),
            new(1, [.. devices], [.. devices.Zip(devices.Skip(1), static (first, second) => new PowerCable(first.Id, second.Id))]));

        uint Add(int x, int y, int z, ConstructionBlockType type)
        {
            blocks.Add(new(++id, 1, (short)x, (short)y, (short)z, type, 0));
            return id;
        }
    }
}
