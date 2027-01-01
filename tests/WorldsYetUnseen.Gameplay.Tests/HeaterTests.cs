using System.Diagnostics;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay.Tests;

internal static class HeaterTests
{
    private const uint Generator = 1, Heater = 2, Battery = 3;
    private const int Hour = PowerRules.StepsPerHour;

    internal static void AHeaterFollowsTheDocumentedTimes()
    {
        var power = Build(new(Generator, PowerDeviceKind.FuelGenerator, Input: 1), new(Heater, PowerDeviceKind.Heater));
        Applied(PowerOperations.Connect(power, Generator, Heater, out power));
        var warm = PowerGrid.Advance(power, Hour);
        Require(Level(PowerGrid.Advance(power, Hour / 2)) == .5 && Level(warm) == 1, "One hour of full power gives the full heat.");
        var burned = PowerGrid.Advance(warm, 3 * Hour);
        Require(Level(burned) == 1 && Device(burned, Generator) is { Input: 0, Energy: 0 }, "One coal lasts four hours, and the heat has a limit.");
        Require(Level(PowerGrid.Advance(burned, 2 * Hour)) == .5 && Level(PowerGrid.Advance(burned, 4 * Hour - 1)) > 0, "Heat goes evenly.");
        var cold = PowerGrid.Advance(burned, 4 * Hour);
        Require(Level(cold) == 0 && ReferenceEquals(PowerGrid.Advance(cold, 60), cold), "After four hours all heat is gone and nothing more changes.");

        var stored = Build(new(Heater, PowerDeviceKind.Heater), new(Battery, PowerDeviceKind.Battery, PowerRules.BatteryCapacity));
        Applied(PowerOperations.Connect(stored, Battery, Heater, out stored));
        Require(Device(PowerGrid.Advance(stored, 8 * Hour), Battery).Energy == 0 && Device(PowerGrid.Advance(stored, 8 * Hour - 1), Battery).Energy > 0,
            "A full battery lasts eight hours.");

        // Without any cable a warm heater still cools.
        var alone = Build(new PowerDevice(Heater, PowerDeviceKind.Heater, PowerRules.HeaterCapacity));
        Require(Level(PowerGrid.Advance(alone, Hour)) == .75, "A heater without a cable cools as well.");
        Applied(PowerOperations.Switch(power, Heater, out var off));
        Require(ReferenceEquals(PowerGrid.Advance(off, Hour), off) && PowerGrid.Read(off).Networks[0] is { Demand: 0 }, "A heater that is off takes nothing.");
        Applied(PowerOperations.Switch(off, Heater, out var on));
        Require(on.Devices.SequenceEqual(power.Devices) && on.Revision == power.Revision + 2, "Switching twice changes nothing else.");
        Require(PowerOperations.Switch(power, Generator, out var same) == PowerChangeStatus.Invalid && ReferenceEquals(same, power) &&
            PowerOperations.Switch(power, 99, out _) == PowerChangeStatus.NotFound, "Only a heater has a switch.");
        var removed = PowerOperations.Remove(off, InventoryState.Empty, Heater, []);
        Require(removed.Status == PowerChangeStatus.Applied && ReferenceEquals(removed.Inventory, InventoryState.Empty), "A heater that is off holds no items.");
        foreach (var damaged in new PowerDevice[] { new(1, PowerDeviceKind.Heater, PowerRules.HeaterCapacity + 1), new(1, PowerDeviceKind.Heater, -1),
            new(1, PowerDeviceKind.Heater, 0, 2), new(1, PowerDeviceKind.Heater, 0, 0, 1), new(1, PowerDeviceKind.Heater, Recipe: WorkbenchRecipe.Chest) })
            Require(!damaged.IsValid(), "A damaged heater is found.");
    }

    internal static void HeatersShareAShortageAndIgnoreTheCallLength()
    {
        var random = new Random(11);
        for (var world = 0; world < 40; world++)
        {
            var devices = Enumerable.Range(0, 12).Select(index => random.Next(4) switch
            {
                0 => new PowerDevice((uint)index + 1, PowerDeviceKind.FuelGenerator, random.Next(300_000), (byte)random.Next(2)),
                1 => new PowerDevice((uint)index + 1, PowerDeviceKind.Battery, random.Next(300_000)),
                2 => new PowerDevice((uint)index + 1, PowerDeviceKind.Smelter, 0, 4),
                _ => new PowerDevice((uint)index + 1, PowerDeviceKind.Heater, random.Next(3) * PowerRules.HeaterCapacity / 2, (byte)random.Next(2)),
            }).ToArray();
            var first = Build(devices);
            for (var cable = 0; cable < 9; cable++)
                if (PowerOperations.Connect(first, (uint)random.Next(1, 13), (uint)random.Next(1, 13), out var joined) == PowerChangeStatus.Applied)
                    first = joined;
            var (single, split) = (first, first);
            for (var step = 0; step < 600; step++)
            {
                Require(PowerGrid.Read(single).Devices.Sum(static flow => flow.Watts) == 0, "Supply and use are equal.");
                single = PowerGrid.Advance(single, 1);
                Require(single.IsValid(), "A step cannot leave its limits.");
            }
            for (var left = 600; left > 0;)
            {
                var part = Math.Min(left, random.Next(1, 90));
                split = PowerGrid.Advance(split, part);
                left -= part;
            }
            Require(single.Devices.SequenceEqual(split.Devices) && single.Devices.SequenceEqual(PowerGrid.Advance(first, 600).Devices),
                "Call length cannot change the heat.");
        }
        var shared = Build([new(1, PowerDeviceKind.FuelGenerator, Input: 9), .. Enumerable.Range(2, 4).Select(static id => new PowerDevice((uint)id, PowerDeviceKind.Heater))]);
        for (uint id = 2; id <= 5; id++)
            Applied(PowerOperations.Connect(shared, 1, id, out shared));
        var half = PowerGrid.Advance(shared, 1_000);
        Require(half.Devices.Skip(1).All(static device => device.Energy == 1_000 * (500 - PowerRules.HeaterLossWatts)), "Four heaters on one generator warm at half the power.");
    }

    internal static void HeatWarmsTheAirWithinItsLimits()
    {
        Require(RoomHeat.InRoom(-14, 1, 100) == 20 && RoomHeat.InRoom(-14, 1, 30) == 20 && RoomHeat.InRoom(-14, .5, 100) == 3, "Full heat brings 100 m³ to 20 °C.");
        Require(RoomHeat.InRoom(-10, 1, 200) == 5 && RoomHeat.InRoom(-10, 2, 200) == 20, "A larger room needs more heaters.");
        Require(RoomHeat.InRoom(28, 1, 50) == 28 && RoomHeat.InRoom(20, 1, 50) == 20 && RoomHeat.InRoom(5, 0, 50) == 5, "A heater neither cools nor heats above 20 °C.");
        Require(RoomHeat.Beside(-14, 1, 0) == -4 && RoomHeat.Beside(-14, 1, 1) == -9 && RoomHeat.Beside(-14, 1, 2) == -14 && RoomHeat.Beside(-14, 1, 9) == -14 &&
            RoomHeat.Beside(15, 1, 0) == 20 && RoomHeat.Beside(30, 1, 0) == 30, "In the open the heat ends after two metres.");

        // A night at the pole that would kill, spent beside a warm heater and in a warm room.
        var (outside, beside, room) = (SurvivalState.Healthy, SurvivalState.Healthy, SurvivalState.Healthy);
        for (var second = 0; second < 300; second++)
        {
            outside = SurvivalOperations.AfterSecond(outside, -14, coat: false);
            beside = SurvivalOperations.AfterSecond(beside, RoomHeat.Beside(-14, 1, .5), coat: true);
            room = SurvivalOperations.AfterSecond(room, RoomHeat.InRoom(-14, 1, 100), coat: false);
        }
        Require(outside.IsDead && !beside.IsDead && beside.Warmth > -SurvivalState.WarmthWarning && room == SurvivalState.Healthy,
            $"Outside {outside}, beside a heater with a coat {beside}, in the room {room}.");
    }

    internal static void ClosedRoomsAreFound()
    {
        // 5 x 3 x 5 m inside, with a heater in it.
        var house = House(20, 12, 20);
        var search = new RoomSearch();
        var air = new Ground();
        var room = Search(search, house, At(0, 0, 0), ref air);
        Require(room.Status == RoomStatus.Closed && room.CubicMeters == 5 * 5 * 3 - 12 / 64d && room.Heaters is [Heater], $"The house is {room}.");
        var calls = air.Calls;
        Require(search.Update(At(1.5, 0, -2), house.State, 1, 1_000, ref air) == 0 && air.Calls == calls && search.Current == room, "Walking about in the room searches again.");
        Require(Search(search, house, At(6, 0, 0), ref air).Status == RoomStatus.Open, "Outside the house counts as a room.");
        Require(Search(search, house, At(0, 0, 0), ref air).Status == RoomStatus.Closed, "Back inside the room is not found.");

        // Every single missing block of a wall opens it, and closing it again helps.
        foreach (var hole in house.State.Blocks.Where(static block => block.Type != ConstructionBlockType.Heater && Face(block)).Where(static block => block.Id % 97 == 0))
        {
            var open = house.State with { Revision = 2, Blocks = house.State.Blocks.Remove(hole) };
            Require(Search(search, (open, house.Anchor), At(0, 0, 0), ref air).Status == RoomStatus.Open, $"A hole at {hole.X}, {hole.Y}, {hole.Z} is not found.");
        }

        // The ground closes a house without a floor, and a dug hole under the wall opens it.
        var floorless = (House(20, 12, 20, floor: false).State, house.Anchor);
        Require(Search(search, floorless, At(0, 0, 0), ref air).Status == RoomStatus.Open, "A house in the air needs a floor.");
        var ground = new Ground { Height = .1 };
        Require(Search(search, floorless, At(0, 0, 0), ref ground, 2).Status == RoomStatus.Closed, "The ground does not close a house.");
        var dug = new Ground { Height = .1, Tunnel = true };
        Require(Search(search, floorless, At(0, 0, 0), ref dug, 3).Status == RoomStatus.Open, "A tunnel under the wall is not found.");
        var missing = new Ground { Height = .1, Loaded = false };
        Require(search.Update(At(0, 0, 0), floorless.State, 4, 9_000, ref missing) > 0 && search.Current.Status == RoomStatus.Unknown && !search.IsFinished,
            "Ground that is not loaded gives an answer.");
        Require(Search(search, floorless, At(0, 0, 0), ref ground, 4).Status == RoomStatus.Closed, "The search does not try again.");

        // A hall of 197 m³ is too large for one heater, but not for two.
        var hall = House(30, 14, 30);
        Require(Search(search, hall, At(0, 0, 0), ref air).Status == RoomStatus.Open, "One heater allows more than 100 m³.");
        var both = hall.State with { Revision = 2, NextId = hall.State.NextId + 1, Blocks = hall.State.Blocks.Add(new(hall.State.NextId, 1, 4, 0, 4, ConstructionBlockType.Heater, 0)) };
        var large = Search(search, (both, hall.Anchor), At(0, 0, 0), ref air);
        Require(large is { Status: RoomStatus.Closed, Heaters.Length: 2 } && large.CubicMeters is > 190 and < 200, $"Two heaters allow {large}.");
        // The second heater only counts in the hall itself.
        var away = hall.State with { Revision = 3, NextId = both.NextId, Blocks = hall.State.Blocks.Add(new(hall.State.NextId, 1, 60, 0, 4, ConstructionBlockType.Heater, 0)) };
        Require(Search(search, (away, hall.Anchor), At(0, 0, 0), ref air).Status == RoomStatus.Open, "A heater elsewhere warms the hall.");

        Require(Search(search, (House(20, 12, 20, heater: false).State, house.Anchor), At(0, 0, 0), ref air).Status == RoomStatus.Unknown, "A house without a heater was searched.");
    }

    internal static void ALongRoomIsTheSameFromEveryPlace()
    {
        var air = new Ground();
        foreach (var (cells, expected) in new[] { (80, RoomStatus.Closed), (120, RoomStatus.Closed), (121, RoomStatus.Open), (128, RoomStatus.Open) })
        {
            var tunnel = House(cells, 9, 4);
            var end = cells / 8d - .6;
            foreach (var x in new[] { -end, -end / 2, 0, end / 2, end })
            {
                var search = new RoomSearch();
                var room = Search(search, tunnel, At(x, 0, 0), ref air);
                Require(search.IsFinished && room.Status == expected && (expected == RoomStatus.Open || room is { Heaters: [Heater] } &&
                    room.CubicMeters == (cells * 9 * 4 - 12) / 64d), $"A tunnel of {cells / 4d} m is {room} from {x:F1} m.");
            }
        }
        var tower = House(6, 61, 6);
        foreach (var y in new[] { 0, 7, 14 })
            Require(Search(new(), tower, At(.6, y, .6), ref air).Status == RoomStatus.Open, "A tower of more than 15 m is a room.");
    }

    internal static void AWallOnAnotherGridStaysClosed()
    {
        var house = House(12, 10, 12);
        var search = new RoomSearch();
        var air = new Ground();
        for (var turn = 1; turn < 12; turn++)
        {
            // The second anchor stands elsewhere, so its grid leans and turns against the first.
            var frame = house.Anchor.Frame;
            Require(ConstructionAnchor.TryCreate(frame.ToWorld(new(turn * .37, turn * .11, turn * 90)), out var draft), "The second grid is invalid.");
            var other = draft with { Id = 3 };
            var shell = House(12, 10, 12, heater: false).State.Blocks.Select(static block => block with { Id = block.Id + 10, AnchorId = 3 });
            var state = new ConstructionState(1, 100_000, [house.Anchor, other], [new(Heater, 1, 0, 0, 0, ConstructionBlockType.Heater, 0), .. shell]);
            // The heater of the first grid is brought to the house on the second one.
            var moved = state with { Anchors = [draft with { Id = 1, XMillimeters = other.XMillimeters + 130, YMillimeters = other.YMillimeters + 90, ZMillimeters = other.ZMillimeters + 70 }, other] };
            var room = Search(search, (moved, other), other.Frame.ToWorld(new(-.6, .05, -.6)), ref air);
            Require(room is { Status: RoomStatus.Closed, Heaters: [Heater] } && room.CubicMeters is > 18 and < 26, $"The turned house {turn} is {room}.");
            var hole = moved with { Revision = 2, Blocks = [.. moved.Blocks.Where(static block => block is not { X: 6 or 7, Y: >= 2 and < 5, Z: >= 0 and < 3 })] };
            Require(Search(search, (hole, other), other.Frame.ToWorld(new(-.6, .05, -.6)), ref air).Status == RoomStatus.Open, "A hole in a turned wall is not found.");
        }
    }

    internal static void TheSearchKeepsItsBudget()
    {
        var hall = House(30, 14, 30);
        var search = new RoomSearch();
        var air = new Ground();
        var (calls, most) = (0, 0L);
        while (!search.IsFinished)
        {
            var clock = Stopwatch.GetTimestamp();
            Require(search.Update(At(0, 0, 0), hall.State, 1, 512, ref air) <= 517, "A call looks at too many cells.");
            most = Math.Max(most, Stopwatch.GetTimestamp() - clock);
            calls++;
        }
        Require(calls is > 10 and < 20, $"The search takes {calls} calls.");
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        for (var call = 0; call < 1_000; call++)
            search.Update(At(0, 0, 0), hall.State, 1, 512, ref air);
        Require(GC.GetAllocatedBytesForCurrentThread() == allocated, "A finished search allocates.");
        Console.WriteLine(FormattableString.Invariant($"Room search: {calls} calls of 512 cells, slowest {most * 1000d / Stopwatch.Frequency:F2} ms with {hall.State.Blocks.Length} blocks"));

        // A diver asks with every step and has no air around the body, so the answer must come without the work of a search.
        var (start, dive) = (long.MaxValue, long.MaxValue);
        var water = new Ground { Height = double.PositiveInfinity };
        for (var call = 0; call < 200; call++)
        {
            start = Math.Min(start, Measure(new(), 1, ref air));
            dive = Math.Min(dive, Measure(search, 2, ref water));
        }
        Require(search.Current == Room.Unknown && !search.IsFinished && water.Calls == 200 * 4, $"A diver is in a room, or looked at {water.Calls} cells.");
        Require(dive < start / 4, $"A step of a diver takes {dive} ticks and the start of a search {start}.");
        Console.WriteLine(FormattableString.Invariant($"Room search: {dive * 1e6 / Stopwatch.Frequency:F1} µs for a step under water, {start * 1e6 / Stopwatch.Frequency:F1} µs to start a search"));

        long Measure(RoomSearch measured, ulong version, ref Ground ground)
        {
            var clock = Stopwatch.GetTimestamp();
            measured.Update(At(0, 0, 0), hall.State, version, 1, ref ground);
            return Stopwatch.GetTimestamp() - clock;
        }
    }

    private struct Ground() : IRoomProbe
    {
        internal double Height = double.NegativeInfinity;
        internal bool Tunnel, Loaded = true;
        internal int Calls;

        public RoomGround Probe(PlanetVector position)
        {
            Calls++;
            var local = Anchor.Frame.ToLocal(position);
            if (!Loaded && local.Y < .3)
                return RoomGround.Unknown;
            var tunnel = Tunnel && Math.Abs(local.Z) < .5 && local.X is > 1 and < 6 && local.Y > -1;
            return local.Y < Height && !tunnel ? RoomGround.Solid : RoomGround.Air;
        }
    }

    private static readonly ConstructionAnchor Anchor = new(1, 4_096_000, 0, 0, ConstructionAnchor.CurrentFrameVersion);

    private static PlanetVector At(double x, double y, double z) => Anchor.Frame.ToWorld(new(x, y + .01, z));

    private static Room Search(RoomSearch search, (ConstructionState State, ConstructionAnchor) house, PlanetVector foot, ref Ground ground, ulong version = 1)
    {
        for (var call = 0; call < 200; call++)
        {
            search.Update(foot, house.State, version, 512, ref ground);
            if (search.IsFinished)
                break;
        }
        return search.Current;
    }

    private static bool Face(ConstructionBlock block) => block.Y is > 0 and < 11 || Math.Abs((int)block.X) < 9 && Math.Abs((int)block.Z) < 9;

    /// <summary>A hollow box with the given inner size in cells. Its floor lies at height zero, around the anchor.</summary>
    private static (ConstructionState State, ConstructionAnchor Anchor) House(int width, int height, int depth, bool floor = true, bool heater = true)
    {
        var (x0, z0) = (-width / 2, -depth / 2);
        var cubes = new List<ConstructionBlock>();
        if (heater)
            cubes.Add(new(Heater, 1, (short)(x0 + 1), 0, (short)(z0 + 1), ConstructionBlockType.Heater, 0));
        for (var x = x0 - 1; x <= x0 + width; x++)
            for (var z = z0 - 1; z <= z0 + depth; z++)
                for (var y = -1; y <= height; y++)
                    if (x == x0 - 1 || x == x0 + width || z == z0 - 1 || z == z0 + depth || y == height || floor && y == -1)
                        cubes.Add(new((uint)cubes.Count + 3, 1, (short)x, (short)y, (short)z, ConstructionBlockType.StoneCube, 0));
        return (new(1, (uint)cubes.Count + 10, [Anchor], [.. cubes]), Anchor);
    }

    private static PowerState Build(params PowerDevice[] devices)
    {
        var power = PowerState.Empty with { Devices = [.. devices] };
        Require(power.IsValid(), "The test supply is valid.");
        return power;
    }

    private static PowerDevice Device(PowerState power, uint id) => power.TryGetDevice(id, out var device) ? device : throw new InvalidOperationException("A device is missing.");

    private static double Level(PowerState power) => RoomHeat.Level(Device(power, Heater));

    private static void Applied(PowerChangeStatus status) => Require(status == PowerChangeStatus.Applied, $"The change was refused: {status}.");

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
