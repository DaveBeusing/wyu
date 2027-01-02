using System.Collections.Immutable;
using System.Numerics;
using Groundwork.Persistence;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static System.Buffers.Binary.BinaryPrimitives;
using static WorldsYetUnseen.Client.LocalEditReusePreviewProof;

namespace WorldsYetUnseen.Client;

/// <summary>Save section of the power supply, without a world.</summary>
internal static class PowerProof
{
    private const uint FirstDevice = 2;

    internal static void VerifySaves()
    {
        var planet = new ReferencePlanet(new Guid("00112233-4455-6677-8899-aabbccddeeff"), 42).Descriptor;
        var player = new PlanetWalkState(new(0, planet.RadiusMeters, 0), new(1, 0, 0), default);
        var landing = new ProceduralLanding(player.Position, 5, 100);
        var craft = ModularCraftFixture.Create(new(0, planet.RadiusMeters + 3, 0), PlanetFlightOrientation.Identity);
        var bodies = Enumerable.Range(0, LooseBodyCheckpoint.MaximumBodies).Select(slot => new LooseBodySnapshot(new(slot, 1),
            new(new(slot, planet.RadiusMeters + 2, 0), Quaternion.Identity, default, default), new(.18, .8, .1), 5, false, VolumeQueryStatus.Contact)).ToArray();
        var section = new byte[LooseBodyCheckpoint.Limit];
        Check(LooseBodyCheckpoint.Write(bodies, section) == section.Length, "The loose body fixture is invalid.");
        var waypoints = WaypointState.Empty;
        for (var index = 0; index < WaypointState.Maximum; index++)
            Check(waypoints.TryAdd(new(index, planet.RadiusMeters, -index), new string((char)('\u4e00' + index), WorldName.MaximumLength), out waypoints) ==
                WaypointChangeStatus.Applied, "The full waypoint list is invalid.");

        var cubes = Construction(PowerState.Empty);
        var one = new PowerState(4, [new(FirstDevice, PowerDeviceKind.FuelGenerator, 17, 3), new(FirstDevice + 1, PowerDeviceKind.Battery, PowerRules.BatteryCapacity),
            new(FirstDevice + 2, PowerDeviceKind.Smelter, 5, 6, 7), new(FirstDevice + 3, PowerDeviceKind.Junction)],
            [new(FirstDevice, FirstDevice + 3), new(FirstDevice + 1, FirstDevice + 3), new(FirstDevice + 2, FirstDevice + 3)]);
        var full = new PowerState(ulong.MaxValue, [.. cubes.Blocks.Select(block => new PowerDevice(block.Id, PowerDeviceKind.Smelter,
            PowerRules.MetalEnergy - 1, PowerRules.OreCapacity, PowerRules.MetalCapacity))],
            [.. (from first in cubes.Blocks from second in cubes.Blocks where first.Id < second.Id select new PowerCable(first.Id, second.Id))
                .Take(PowerState.MaximumCables)]);
        var bench = one with { Devices = one.Devices.SetItem(3, new(FirstDevice + 3, PowerDeviceKind.Workbench, 123_456, 2, 3, WorkbenchRecipe.Chest)) };
        var benches = full with { Devices = [.. full.Devices.Select(static device =>
            new PowerDevice(device.Id, PowerDeviceKind.Workbench, 599_999, PowerRules.WorkbenchPieces, 0, WorkbenchRecipe.Chest))] };
        // A heater with a workbench beside it, and one that is off.
        var heater = bench with { Devices = bench.Devices.SetItem(1, new(FirstDevice + 1, PowerDeviceKind.Heater, PowerRules.HeaterCapacity)) };
        var heaters = full with { Devices = [.. full.Devices.Select(static device => new PowerDevice(device.Id, PowerDeviceKind.Heater, 654_321, 1))] };
        // Both lamps beside a workbench, and one that is off.
        var lamp = bench with { Devices = bench.Devices.SetItem(1, new(FirstDevice + 1, PowerDeviceKind.WallLamp)).SetItem(2, new(FirstDevice + 2, PowerDeviceKind.FloorLamp, 0, 1)) };
        var lamps = full with { Devices = [.. full.Devices.Select(static device => new PowerDevice(device.Id, PowerDeviceKind.WallLamp, 0, 1))] };
        Check(Construction(lamp).IsValid() && Construction(lamps).IsValid() && lamp.IsValid() && lamps.IsValid(), "The lamp fixture is invalid.");
        Check(Construction(heater).IsValid() && Construction(heaters).IsValid() && heater.IsValid() && heaters.IsValid(), "The heater fixture is invalid.");
        Check(Construction(bench).IsValid() && Construction(benches).IsValid() && bench.IsValid() && benches.IsValid(), "The workbench fixture is invalid.");
        Check(cubes.IsValid() && Construction(one).IsValid() && Construction(full).IsValid() && one.IsValid() && full.IsValid() && full.Cables.Length == PowerState.MaximumCables, "The power fixture is invalid.");

        var (largest, otherBytes) = (0, 0);
        foreach (var savedLanding in new ProceduralLanding?[] { null, landing })
        foreach (var savedCraft in new ModularCraftState?[] { null, craft })
        foreach (var loose in new[] { [], section })
        foreach (var savedWaypoints in new[] { WaypointState.Empty, waypoints })
        {
            var plain = Encode(PowerState.Empty);
            var old = new byte[VolumeCheckpoint.MaximumGameBytes];
            var oldLength = InventoryCheckpoint.Write(InventoryState.Starter, cubes, savedLanding, player, 5, 123, savedCraft, loose, savedWaypoints, old);
            Check(plain.AsSpan().SequenceEqual(old.AsSpan(0, oldLength)) && plain[7] == (savedWaypoints.Items.IsEmpty
                ? loose.Length != 0 ? '3' : savedCraft is null ? '1' : '2' : '4'), "A world without power is saved in another format.");
            Check(Decode(plain, out var none) == SaveGameValidation.Valid && ReferenceEquals(none, PowerState.Empty), "An older save has a power supply.");
            var plainOther = plain.AsSpan(OtherStart(plain));
            foreach (var power in new[] { one, full, bench, benches, heater, heaters, lamp, lamps })
            {
                var bytes = Encode(power);
                largest = Math.Max(largest, bytes.Length - plain.Length);
                otherBytes = Math.Max(otherBytes, bytes.Length - OtherStart(bytes) + InventoryCheckpoint.HeaderBytes);
                Check(bytes[OtherStart(bytes) + 12] == (ReferenceEquals(power, one) || ReferenceEquals(power, full) ? 1 : ReferenceEquals(power, bench) || ReferenceEquals(power, benches) ? 2 : ReferenceEquals(power, lamp) || ReferenceEquals(power, lamps) ? 4 : 3),
                    "A supply is saved in the wrong version.");
                Check(bytes.AsSpan().StartsWith("WYUGAME5"u8) && InventoryCheckpoint.IsCurrent(bytes) && bytes.AsSpan().EndsWith(plainOther),
                    "The section does not hold the world without power unchanged.");
                var status = InventoryCheckpoint.Read(Save(bytes), out var items, out var blocks, out var readLanding, out var tick,
                    out var readCraft, out var readBodies, out var readWaypoints, out var read);
                Check(status == SaveGameValidation.Valid && Same(read, power), "The power supply did not survive a save.");
                Check(items is not null && items.OreCount == InventoryState.Starter.OreCount && blocks!.Blocks.SequenceEqual(Construction(power).Blocks) &&
                    readLanding == savedLanding && tick == 123 && readCraft == savedCraft && WaypointProof.Same(readWaypoints, savedWaypoints) &&
                    (readBodies?.Length ?? 0) == (loose.Length == 0 ? 0 : bodies.Length), "The power supply changed another part of the save.");
                var again = new byte[bytes.Length];
                Check(InventoryCheckpoint.Write(items!, blocks!, readLanding, player, 5, tick, readCraft, loose, readWaypoints, read, again) == bytes.Length &&
                    again.AsSpan().SequenceEqual(bytes), "A second save differs.");
            }

            byte[] Encode(PowerState power)
            {
                var bytes = new byte[VolumeCheckpoint.MaximumGameBytes];
                var length = InventoryCheckpoint.Write(InventoryState.Starter, Construction(power), savedLanding, player, 5, 123, savedCraft, loose, savedWaypoints, power, bytes);
                Check(length > 0, "The save exceeds its budget.");
                return bytes[..length];
            }
        }
        VerifyDamage();
        VerifyEnvelope();
        Console.WriteLine($"PASS: a full power supply adds {largest} bytes. With a craft, {LooseBodyCheckpoint.MaximumBodies} loose bodies and all " +
            $"waypoints {otherBytes} of {InventoryCheckpoint.OtherBytesLimit} bytes are used.");

        void VerifyDamage()
        {
            var construction = Construction(one);
            var buffer = new byte[PowerCheckpoint.BytesLimit];
            var valid = buffer[..PowerCheckpoint.Write(one, construction, buffer)];
            Check(PowerCheckpoint.Read(valid, construction, out var read) == SaveGameValidation.Valid && Same(read, one), "The section did not load.");
            for (var length = 0; length < valid.Length; length++)
                Check(PowerCheckpoint.Read(valid.AsSpan(0, length), construction, out _) == SaveGameValidation.Malformed, $"A section of {length} bytes loaded.");
            Check(PowerCheckpoint.Read([.. valid, 0], construction, out _) == SaveGameValidation.Malformed, "Extra bytes loaded.");
            const int device = 12, cable = 12 + 4 * 12;
            Damage(bytes => bytes[0] = 5, SaveGameValidation.Unsupported, "a future version");
            Damage(bytes => bytes[0] = 4, SaveGameValidation.Malformed, "the lamp version without a lamp");
            Damage(bytes => bytes[0] = 3, SaveGameValidation.Malformed, "the heater version without a heater");
            Damage(bytes => bytes[0] = 2, SaveGameValidation.Malformed, "the workbench version without a workbench");
            Damage(bytes => bytes[2] = 0, SaveGameValidation.Malformed, "no devices");
            Damage(bytes => bytes[2] = PowerState.MaximumDevices + 1, SaveGameValidation.Malformed, "too many devices");
            Damage(bytes => bytes[3] = PowerState.MaximumCables + 1, SaveGameValidation.Malformed, "too many cables");
            Damage(bytes => bytes.AsSpan(4, 8).Clear(), SaveGameValidation.Malformed, "no revision");
            Damage(bytes => WriteUInt32LittleEndian(bytes.AsSpan(device), 1), SaveGameValidation.Malformed, "a device without its block");
            Damage(bytes => (bytes[device + 8], bytes[device + 9]) = ((byte)PowerDeviceKind.Battery, 0), SaveGameValidation.Malformed, "a device in another block");
            Damage(bytes => WriteUInt32LittleEndian(bytes.AsSpan(device), FirstDevice + 1), SaveGameValidation.Malformed, "two devices in one block");
            Damage(bytes => WriteInt32LittleEndian(bytes.AsSpan(device + 4), PowerRules.CoalEnergy), SaveGameValidation.Malformed, "too much energy");
            Damage(bytes => WriteInt32LittleEndian(bytes.AsSpan(device + 4), -1), SaveGameValidation.Malformed, "negative energy");
            Damage(bytes => bytes[device + 8] = 200, SaveGameValidation.Unsupported, "an unknown device");
            Damage(bytes => bytes[device + 9] = PowerRules.CoalCapacity + 1, SaveGameValidation.Malformed, "too much coal");
            Damage(bytes => bytes[device + 10] = 1, SaveGameValidation.Malformed, "metal in a generator");
            Damage(bytes => bytes[device + 11] = 1, SaveGameValidation.Malformed, "a used reserved byte");
            Damage(bytes => bytes[cable] = 4, SaveGameValidation.Malformed, "a cable without a device");
            Damage(bytes => bytes[cable] = 3, SaveGameValidation.Malformed, "a cable to itself");
            Damage(bytes => bytes[cable + 2] = 0, SaveGameValidation.Malformed, "a cable laid twice");

            Check(PowerCheckpoint.Write(one, ConstructionState.Empty, buffer) == -1 && PowerCheckpoint.Write(one with { Revision = 0 }, construction, buffer) == -1 &&
                PowerCheckpoint.Write(PowerState.Empty, construction, buffer) == -1, "A supply without its blocks, its revision or its devices was saved.");

            // The fourth device is a workbench.
            construction = Construction(bench);
            valid = buffer[..PowerCheckpoint.Write(bench, construction, buffer)];
            Check(PowerCheckpoint.Read(valid, construction, out read) == SaveGameValidation.Valid && Same(read, bench), "A workbench did not load.");
            const int fourth = device + 3 * 12;
            Damage(bytes => bytes[0] = 1, SaveGameValidation.Unsupported, "a workbench in the first version");
            Damage(bytes => bytes[fourth + 11] = 200, SaveGameValidation.Unsupported, "an unknown recipe");
            Damage(bytes => bytes[fourth + 11] = 0, SaveGameValidation.Malformed, "pieces without a recipe");
            Damage(bytes => bytes[fourth + 9] = 6, SaveGameValidation.Malformed, "too many pieces");
            Damage(bytes => WriteInt32LittleEndian(bytes.AsSpan(fourth + 4), 600_000), SaveGameValidation.Malformed, "a finished piece in work");
            Damage(bytes => bytes[device + 11] = 1, SaveGameValidation.Malformed, "a recipe in a generator");

            // The second device is a heater, and the fourth still a workbench.
            construction = Construction(heater);
            valid = buffer[..PowerCheckpoint.Write(heater, construction, buffer)];
            Check(PowerCheckpoint.Read(valid, construction, out read) == SaveGameValidation.Valid && Same(read, heater), "A heater did not load.");
            const int second = device + 12;
            Damage(bytes => bytes[0] = 1, SaveGameValidation.Unsupported, "a heater in the first version");
            Damage(bytes => bytes[0] = 2, SaveGameValidation.Unsupported, "a heater in the workbench version");
            Damage(bytes => WriteInt32LittleEndian(bytes.AsSpan(second + 4), PowerRules.HeaterCapacity + 1), SaveGameValidation.Malformed, "too much heat");
            Damage(bytes => bytes[second + 9] = 2, SaveGameValidation.Malformed, "an unknown switch");
            Damage(bytes => bytes[second + 10] = 1, SaveGameValidation.Malformed, "an item in a heater");

            // The second device is a wall lamp, and the third a floor lamp that is off.
            construction = Construction(lamp);
            valid = buffer[..PowerCheckpoint.Write(lamp, construction, buffer)];
            Check(PowerCheckpoint.Read(valid, construction, out read) == SaveGameValidation.Valid && Same(read, lamp), "A lamp did not load.");
            for (byte version = 1; version < 4; version++)
                Damage(bytes => bytes[0] = version, SaveGameValidation.Unsupported, $"a lamp in version {version}");
            Damage(bytes => bytes[second + 4] = 1, SaveGameValidation.Malformed, "stored light");
            Damage(bytes => bytes[second + 9] = 2, SaveGameValidation.Malformed, "an unknown switch of a lamp");
            Damage(bytes => bytes[second + 8] = (byte)PowerDeviceKind.FloorLamp, SaveGameValidation.Malformed, "a floor lamp in the block of a wall lamp");

            void Damage(Action<byte[]> change, SaveGameValidation expected, string what)
            {
                var bytes = valid.ToArray();
                change(bytes);
                Check(PowerCheckpoint.Read(bytes, construction, out var damaged) == expected && ReferenceEquals(damaged, PowerState.Empty), $"A section with {what} loaded.");
            }
        }

        void VerifyEnvelope()
        {
            var save = new byte[VolumeCheckpoint.MaximumGameBytes];
            save = save[..InventoryCheckpoint.Write(InventoryState.Starter, Construction(one), landing, player, 5, 123, craft, [], waypoints, one, save)];
            var other = OtherStart(save);
            Damage(bytes => WriteUInt16LittleEndian(bytes.AsSpan(other + 8), ushort.MaxValue), SaveGameValidation.Malformed, "a section longer than the save");
            Damage(bytes => bytes[other + 10] = 1, SaveGameValidation.Malformed, "a used reserved field");
            Damage(bytes => bytes[other + 7] = (byte)'6', SaveGameValidation.Unsupported, "another section");
            Damage(bytes => bytes[7] = (byte)'4', SaveGameValidation.Unsupported, "power in the waypoint format");
            Damage(bytes => bytes[7] = (byte)'6', SaveGameValidation.Unsupported, "an unknown format");
            var inner = other + 12 + ReadUInt16LittleEndian(save.AsSpan(other + 8));
            Damage(bytes => bytes[inner + 7] = (byte)'7', SaveGameValidation.Unsupported, "a second power supply");
            // The same world without its power section: the generator block has no device any more.
            Damage(bytes =>
            {
                bytes[7] = (byte)'4';
                WriteUInt16LittleEndian(bytes.AsSpan(12), (ushort)(save.Length - inner));
                save.AsSpan(inner).CopyTo(bytes.AsSpan(other));
            }, SaveGameValidation.Malformed, "device blocks without a power supply", save.Length - (inner - other));
            for (var length = 0; length < save.Length; length++)
                Check(Decode(save[..length], out _) != SaveGameValidation.Valid, $"A save of {length} bytes loaded.");

            void Damage(Action<byte[]> change, SaveGameValidation expected, string what, int? length = null)
            {
                var bytes = save.ToArray();
                change(bytes);
                Check(Decode(bytes[..(length ?? bytes.Length)], out var damaged) == expected && ReferenceEquals(damaged, PowerState.Empty), $"A save with {what} loaded.");
            }
        }

        VolumeCheckpoint Save(byte[] game) => new(new(Guid.NewGuid(), 0, Guid.NewGuid()), Guid.NewGuid(), planet, 7, 5, new byte[8], game, player: player);

        SaveGameValidation Decode(byte[] game, out PowerState power) =>
            InventoryCheckpoint.Read(Save(game), out _, out _, out _, out _, out _, out _, out _, out power);
    }

    /// <summary>One block per possible device; blocks without a device in <paramref name="power"/> are cubes.</summary>
    private static ConstructionState Construction(PowerState power) =>
        new(1, FirstDevice + PowerState.MaximumDevices, [new(1, 8_000_000, 0, 0, 1)],
            [.. Enumerable.Range(0, PowerState.MaximumDevices).Select(index =>
            {
                var id = FirstDevice + (uint)index;
                var type = !power.TryGetDevice(id, out var device) ? ConstructionBlockType.Cube : device.Kind switch
                {
                    PowerDeviceKind.FuelGenerator => ConstructionBlockType.FuelGenerator,
                    PowerDeviceKind.Battery => ConstructionBlockType.Battery,
                    PowerDeviceKind.Smelter => ConstructionBlockType.Smelter,
                    PowerDeviceKind.Workbench => ConstructionBlockType.Workbench,
                    PowerDeviceKind.Heater => ConstructionBlockType.Heater,
                    PowerDeviceKind.WallLamp => ConstructionBlockType.WallLamp,
                    PowerDeviceKind.FloorLamp => ConstructionBlockType.FloorLamp,
                    _ => ConstructionBlockType.Junction
                };
                return new ConstructionBlock(id, 1, (short)(index * 5), 0, 0, type, 0);
            })]);

    private static int OtherStart(ReadOnlySpan<byte> save) =>
        InventoryCheckpoint.HeaderBytes + ReadUInt16LittleEndian(save[8..]) + ReadUInt16LittleEndian(save[10..]);

    private static bool Same(PowerState left, PowerState right) => left.Revision == right.Revision &&
        left.Devices.SequenceEqual(right.Devices) && left.Cables.SequenceEqual(right.Cables);
}
