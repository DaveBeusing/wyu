using System.Diagnostics;
using Groundwork.Voxels;
using WorldsYetUnseen.Client;

namespace WorldsYetUnseen.Gameplay.Tests;

internal static class LampTests
{
    private const uint Generator = 1, Wall = 2, Floor = 3, Battery = 4;
    private const int Hour = PowerRules.StepsPerHour;
    private static readonly ConstructionAnchor Anchor = new(100, 3_000_000, 2_000_000, 1_000_000, ConstructionAnchor.CurrentFrameVersion);

    internal static void ALampFollowsTheNetworkAndItsSwitch()
    {
        var power = Build(new(Generator, PowerDeviceKind.FuelGenerator, Input: 1), new(Wall, PowerDeviceKind.WallLamp));
        Require(Level(power, Wall) == 0 && ReferenceEquals(PowerGrid.Advance(power, Hour), power), "A lamp without a cable is dark and uses nothing.");
        Applied(PowerOperations.Connect(power, Generator, Wall, out power));
        Require(Level(power, Wall) == 1 && PowerGrid.Read(power).Networks[0] is { Demand: 100, Supplied: 100 }, "A wall lamp uses 0.1 kW.");
        var last = PowerGrid.Advance(power, 40 * Hour - 1);
        Require(Level(last, Wall) == 1 && Level(PowerGrid.Advance(last, 1), Wall) == 0, "One coal lights a wall lamp for exactly forty hours.");

        Applied(PowerOperations.Switch(power, Wall, out var off));
        Require(Level(off, Wall) == 0 && ReferenceEquals(PowerGrid.Advance(off, Hour), off), "A lamp that is off uses nothing.");
        Applied(PowerOperations.Switch(off, Wall, out var on));
        Require(on.Devices.SequenceEqual(power.Devices), "Switching twice changes nothing else.");
        var removed = PowerOperations.Remove(off, InventoryState.Empty, Wall, []);
        Require(removed.Status == PowerChangeStatus.Applied && ReferenceEquals(removed.Inventory, InventoryState.Empty), "A lamp that is off holds no items.");

        var stored = Build(new(Floor, PowerDeviceKind.FloorLamp), new(Battery, PowerDeviceKind.Battery, PowerRules.BatteryCapacity));
        Applied(PowerOperations.Connect(stored, Battery, Floor, out stored));
        Require(Level(PowerGrid.Advance(stored, 40 * Hour - 1), Floor) == 1 && Level(PowerGrid.Advance(stored, 40 * Hour), Floor) == 0,
            "A full battery lights a floor lamp for forty hours.");

        // Two full consumers and a floor lamp want 2.2 kW of a generator with 2 kW.
        var shared = Build(new(Generator, PowerDeviceKind.FuelGenerator, Input: 9), new(Floor, PowerDeviceKind.FloorLamp),
            new(5, PowerDeviceKind.Heater), new(6, PowerDeviceKind.Heater));
        foreach (var id in new uint[] { Floor, 5, 6 })
            Applied(PowerOperations.Connect(shared, Generator, id, out shared));
        Require(Math.Abs(Level(shared, Floor) - 2_000 / 2_200f) < .01f, $"In a shortage a lamp has {Level(shared, Floor)} of its light.");

        foreach (var damaged in new PowerDevice[] { new(1, PowerDeviceKind.WallLamp, 1), new(1, PowerDeviceKind.WallLamp, 0, 2), new(1, PowerDeviceKind.FloorLamp, 0, 0, 1),
            new(1, PowerDeviceKind.FloorLamp, -1), new(1, PowerDeviceKind.FloorLamp, Recipe: WorkbenchRecipe.Chest) })
            Require(!damaged.IsValid(), "A damaged lamp is found.");
    }

    internal static void LampsBalanceForAnyCallLength()
    {
        var random = new Random(503);
        for (var world = 0; world < 40; world++)
        {
            var first = Build([.. Enumerable.Range(1, 14).Select(id => random.Next(5) switch
            {
                0 => new PowerDevice((uint)id, PowerDeviceKind.FuelGenerator, random.Next(300_000), (byte)random.Next(2)),
                1 => new PowerDevice((uint)id, PowerDeviceKind.Battery, random.Next(300_000)),
                2 => new PowerDevice((uint)id, PowerDeviceKind.Junction),
                3 => new PowerDevice((uint)id, PowerDeviceKind.FloorLamp, 0, (byte)random.Next(2)),
                _ => new PowerDevice((uint)id, PowerDeviceKind.WallLamp, 0, (byte)random.Next(2)),
            })]);
            for (var cable = 0; cable < 11; cable++)
                if (PowerOperations.Connect(first, (uint)random.Next(1, 15), (uint)random.Next(1, 15), out var joined) == PowerChangeStatus.Applied)
                    first = joined;
            var (single, split) = (first, first);
            for (var step = 0; step < 600; step++)
            {
                var reading = PowerGrid.Read(single);
                var light = -reading.Devices.Where((_, index) => LampRules.Of(single.Devices[index].Kind) is not null).Sum(static flow => flow.Watts);
                var next = PowerGrid.Advance(single, 1);
                Require(reading.Devices.Sum(static flow => flow.Watts) == 0 && Energy(single) - Energy(next) == light, "What the lamps use is exactly what leaves generators and batteries.");
                Require(reading.Devices.Zip(single.Devices).All(static pair => BaseLamps.LevelOf(pair.Second, pair.First) is >= 0 and <= 1), "No lamp gives more than its full light.");
                single = next;
            }
            for (var left = 600; left > 0;)
            {
                var part = Math.Min(left, random.Next(1, 90));
                split = PowerGrid.Advance(split, part);
                left -= part;
            }
            Require(single.Devices.SequenceEqual(split.Devices) && single.Devices.SequenceEqual(PowerGrid.Advance(first, 600).Devices), "Call length cannot change the supply.");
        }
    }

    internal static void LightComesFromTheLampsInAFixedOrder()
    {
        for (byte orientation = 0; orientation < ConstructionOrientation.Count; orientation++)
        {
            var construction = Blocks(new(Generator, 100, 8, 0, 0, ConstructionBlockType.FuelGenerator, 0), new(Wall, 100, -5, 9, 2, ConstructionBlockType.WallLamp, orientation));
            var power = Build(new(Generator, PowerDeviceKind.FuelGenerator, Input: 1), new(Wall, PowerDeviceKind.WallLamp));
            Applied(PowerOperations.Connect(power, Generator, Wall, out power));
            Require(BaseOperations.Matches(construction, power), "The fixture is invalid.");
            var light = new BaseLamps().Update(construction, power)[0];
            Require(construction.TryGetBlock(Wall, out var block), "The lamp is gone.");
            var center = Anchor.Frame.ToLocal(block.Box(Anchor).Center);
            var source = Anchor.Frame.ToLocal(light.Position);
            var front = ConstructionOrientation.Transform(orientation, new(0, 0, 1));
            Require(Near(source, new(center.X + .1 * front.X, center.Y + .1 * front.Y, center.Z + .1 * front.Z)), $"The light of orientation {orientation} is at {source}.");
            Require(Near(Anchor.Frame.ToLocal(FlightVector.Add(Anchor.Position, light.Direction)), front), $"The lamp in orientation {orientation} looks somewhere else.");
        }

        // A floor lamp stands on its foot, also after the previous block was turned upside down.
        for (byte orientation = 0; orientation < ConstructionOrientation.Count; orientation++)
        {
            if (!ConstructionOrientation.IsLevel(orientation))
                continue;
            var construction = Blocks(new(Floor, 100, 0, 0, 0, ConstructionBlockType.FloorLamp, orientation), new(Battery, 100, 8, 0, 0, ConstructionBlockType.Battery, 0));
            var power = Build(new(Floor, PowerDeviceKind.FloorLamp), new(Battery, PowerDeviceKind.Battery, 5_000));
            Applied(PowerOperations.Connect(power, Floor, Battery, out power));
            var light = new BaseLamps().Update(construction, power)[0];
            Require(construction.TryGetBlock(Floor, out var block), "The lamp is gone.");
            var center = Anchor.Frame.ToLocal(block.Box(Anchor).Center);
            Require(Near(Anchor.Frame.ToLocal(light.Position), center with { Y = center.Y + .75 }), "The light is not in the head of the floor lamp.");
        }

        // Twenty lamps use all of the 2 kW.
        var (house, supply) = Base(20);
        var lamps = new BaseLamps();
        var all = lamps.Update(house, supply).ToArray();
        Require(all.Length == 20 && all.All(static light => light.Level == 1) && all.Zip(all.Skip(1)).All(static pair => pair.First.Id < pair.Second.Id), "All lamps are lit in the order of their IDs.");
        Applied(PowerOperations.Switch(supply, all[7].Id, out var dark));
        Require(lamps.Update(house, dark).ToArray().SequenceEqual(all.Where((_, index) => index != 7)), "A lamp that is off leaves the order of the others.");
        var less = BaseOperations.Remove(house, supply, InventoryState.Empty with { Equipped = ConstructionTests.EquippedTool().Equipped }, all[3].Id);
        Require(less.Status == ConstructionStatus.Applied && lamps.Update(less.Construction, less.Power).ToArray().SequenceEqual(all.Where((_, index) => index != 3)), "A lamp that was dismantled still gives light.");
        Require(lamps.Update(house, supply).SequenceEqual(all) && lamps.Update(ConstructionState.Empty, PowerState.Empty).IsEmpty, "The same world gives the same light.");
    }

    internal static void ALampLooksAwayFromItsWall()
    {
        for (byte orientation = 0; orientation < ConstructionOrientation.Count; orientation++)
        {
            var direction = ConstructionOrientation.Transform(orientation, new(0, 0, 1));
            var facing = ConstructionOrientation.Facing(direction);
            Require(ConstructionOrientation.Transform(facing, new(0, 0, 1)) == direction, "A lamp does not look away from its wall.");
            Require(direction.Y != 0 || ConstructionOrientation.Transform(facing, new(0, 1, 0)).Y == 1, "A lamp on a wall hangs askew.");
        }
        // Terrain is never square to the grid. Then the nearest axis counts.
        var random = new Random(4);
        for (var round = 0; round < 1_000; round++)
        {
            var normal = FlightVector.Unit(new(random.NextDouble() - .5, random.NextDouble() - .5, random.NextDouble() - .5));
            var front = ConstructionOrientation.Transform(ConstructionOrientation.Facing(normal), new(0, 0, 1));
            Require(FlightVector.Dot(front, normal) >= 1 / Math.Sqrt(3) - 1e-9, $"A lamp at {normal} looks into the ground.");
        }
    }

    /// <summary>The issue allows 50 µs in a frame with 200 lamps. A world holds 48 devices, so five bases with 40 lamps each stand for them.</summary>
    internal static void TwoHundredLampsKeepTheirBudget()
    {
        var bases = Enumerable.Range(0, 5).Select(_ => (World: Base(40), Lamps: new BaseLamps())).ToArray();
        var (still, moving) = (double.MaxValue, double.MaxValue);
        var lit = 0;
        for (var round = 0; round < 300; round++)
        {
            var clock = Stopwatch.GetTimestamp();
            foreach (var (world, lamps) in bases)
                lit = lamps.Update(world.Construction, world.Power with { Revision = (ulong)round + 2 }).Length;
            moving = Math.Min(moving, Stopwatch.GetElapsedTime(clock).TotalMicroseconds);
        }
        var supplies = bases.Select(static entry => entry.World.Power).ToArray();
        for (var index = 0; index < bases.Length; index++)
            bases[index].Lamps.Update(bases[index].World.Construction, supplies[index]);
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        for (var round = 0; round < 300; round++)
        {
            var clock = Stopwatch.GetTimestamp();
            for (var index = 0; index < bases.Length; index++)
                lit = bases[index].Lamps.Update(bases[index].World.Construction, supplies[index]).Length;
            still = Math.Min(still, Stopwatch.GetElapsedTime(clock).TotalMicroseconds);
        }
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Require(lit == 40 && allocated == 0, $"Frames without a change allocate {allocated} bytes.");
        Require(moving < 50, $"200 lamps take {moving:F1} µs when the supply moved on.");
        Console.WriteLine(FormattableString.Invariant($"Lamps: 200 take {still:F2} µs in a frame, and {moving:F1} µs in the one frame a second in which the supply moved on"));
    }

    /// <summary>A generator with a cable to every lamp.</summary>
    private static (ConstructionState Construction, PowerState Power) Base(int lamps)
    {
        var construction = Blocks([new(Generator, 100, 0, 0, 0, ConstructionBlockType.FuelGenerator, 0),
            .. Enumerable.Range(2, lamps).Select(static id => new ConstructionBlock((uint)id, 100, (short)(id * 8), 0, 0, ConstructionBlockType.WallLamp, 0))]);
        var power = Build([new(Generator, PowerDeviceKind.FuelGenerator, Input: 40), .. Enumerable.Range(2, lamps).Select(static id => new PowerDevice((uint)id, PowerDeviceKind.WallLamp))]);
        for (var id = 2u; id < lamps + 2; id++)
            Applied(PowerOperations.Connect(power, Generator, id, out power));
        Require(BaseOperations.Matches(construction, power), "The fixture is invalid.");
        return (construction, power);
    }

    private static ConstructionState Blocks(params ConstructionBlock[] blocks)
    {
        var state = new ConstructionState(1, 1_000, [Anchor], [.. blocks]);
        Require(state.IsValid(), "The test blocks are valid.");
        return state;
    }

    private static PowerState Build(params PowerDevice[] devices)
    {
        var power = PowerState.Empty with { Devices = [.. devices] };
        Require(power.IsValid(), "The test supply is valid.");
        return power;
    }

    private static float Level(PowerState power, uint id) =>
        power.TryGetDevice(id, out var device) ? BaseLamps.LevelOf(device, PowerGrid.Read(power).Devices.First(flow => flow.Id == id)) : throw new InvalidOperationException("A lamp is missing.");

    private static long Energy(PowerState power) =>
        power.Devices.Sum(static device => device.Energy + (device.Kind == PowerDeviceKind.FuelGenerator ? (long)device.Input * PowerRules.CoalEnergy : 0));

    private static bool Near(PlanetVector left, PlanetVector right) => FlightVector.Length(FlightVector.Subtract(left, right)) < 1e-6;

    private static void Applied(PowerChangeStatus status) => Require(status == PowerChangeStatus.Applied, $"The change was refused: {status}.");

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
