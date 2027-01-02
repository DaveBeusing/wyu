using System.Collections.Immutable;
using Groundwork.Persistence;
using WorldsYetUnseen.Gameplay;
using static System.Buffers.Binary.BinaryPrimitives;

namespace WorldsYetUnseen.Client;

/// <summary>
/// Save section of the power supply: revision, devices in ID order, then cables as pairs of device indices. Version 2
/// adds workbenches with their recipe, version 3 heaters and version 4 lamps. Every supply keeps the lowest version that holds its devices.
/// </summary>
internal static class PowerCheckpoint
{
    private const ushort Version = 1;
    private const ushort WorkbenchVersion = 2;
    private const ushort HeaterVersion = 3;
    private const ushort LampVersion = 4;
    private const int HeaderBytes = 12;
    private const int DeviceBytes = 12;
    private const int CableBytes = 2;
    internal const int BytesLimit = HeaderBytes + PowerState.MaximumDevices * DeviceBytes + PowerState.MaximumCables * CableBytes;

    /// <summary>Writes the section and returns its size. A world without devices has no section. An invalid supply, or one
    /// that does not match the device blocks, returns -1.</summary>
    internal static int Write(PowerState power, ConstructionState construction, Span<byte> destination)
    {
        if (!power.IsValid() || !BaseOperations.Matches(construction, power))
            return -1;
        if (power.Devices.IsEmpty)
            return 0;
        WriteUInt16LittleEndian(destination, VersionOf(power));
        destination[2] = (byte)power.Devices.Length;
        destination[3] = (byte)power.Cables.Length;
        WriteUInt64LittleEndian(destination[4..], power.Revision);
        var length = HeaderBytes;
        Span<uint> ids = stackalloc uint[power.Devices.Length];
        for (var index = 0; index < ids.Length; index++)
        {
            var device = power.Devices[index];
            ids[index] = device.Id;
            var row = destination.Slice(length, DeviceBytes);
            WriteUInt32LittleEndian(row, device.Id);
            WriteInt32LittleEndian(row[4..], device.Energy);
            row[8] = (byte)device.Kind;
            row[9] = device.Input;
            row[10] = device.Output;
            row[11] = (byte)device.Recipe;
            length += DeviceBytes;
        }
        foreach (var cable in power.Cables)
        {
            destination[length] = (byte)ids.BinarySearch(cable.First);
            destination[length + 1] = (byte)ids.BinarySearch(cable.Second);
            length += CableBytes;
        }
        return length;
    }

    internal static SaveGameValidation Read(ReadOnlySpan<byte> bytes, ConstructionState construction, out PowerState power)
    {
        power = PowerState.Empty;
        if (bytes.Length < HeaderBytes)
            return SaveGameValidation.Malformed;
        var version = ReadUInt16LittleEndian(bytes);
        if (version is not (Version or WorkbenchVersion or HeaterVersion or LampVersion))
            return SaveGameValidation.Unsupported;
        var (deviceCount, cableCount) = (bytes[2], bytes[3]);
        if (deviceCount is 0 or > PowerState.MaximumDevices || cableCount > PowerState.MaximumCables ||
            bytes.Length != HeaderBytes + deviceCount * DeviceBytes + cableCount * CableBytes)
            return SaveGameValidation.Malformed;

        var devices = ImmutableArray.CreateBuilder<PowerDevice>(deviceCount);
        for (var index = 0; index < deviceCount; index++)
        {
            var row = bytes.Slice(HeaderBytes + index * DeviceBytes, DeviceBytes);
            var device = new PowerDevice(ReadUInt32LittleEndian(row), (PowerDeviceKind)row[8], ReadInt32LittleEndian(row[4..]), row[9], row[10],
                (WorkbenchRecipe)row[11]);
            if (!Enum.IsDefined(device.Kind) || version < VersionOf(device.Kind))
                return SaveGameValidation.Unsupported;
            if (device.Kind == PowerDeviceKind.Workbench && !Enum.IsDefined(device.Recipe))
                return SaveGameValidation.Unsupported;
            devices.Add(device);
        }
        var cables = ImmutableArray.CreateBuilder<PowerCable>(cableCount);
        for (var row = bytes[(HeaderBytes + deviceCount * DeviceBytes)..]; !row.IsEmpty; row = row[CableBytes..])
        {
            if (row[0] >= deviceCount || row[1] >= deviceCount)
                return SaveGameValidation.Malformed;
            cables.Add(new(devices[row[0]].Id, devices[row[1]].Id));
        }
        var loaded = new PowerState(ReadUInt64LittleEndian(bytes[4..]), devices.MoveToImmutable(), cables.MoveToImmutable());
        if (version != VersionOf(loaded) || !loaded.IsValid() || !BaseOperations.Matches(construction, loaded))
            return SaveGameValidation.Malformed;
        power = loaded;
        return SaveGameValidation.Valid;
    }

    private static ushort VersionOf(PowerState power) =>
        power.Devices.IsEmpty ? Version : power.Devices.Max(static device => VersionOf(device.Kind));

    private static ushort VersionOf(PowerDeviceKind kind) => kind switch
    {
        PowerDeviceKind.WallLamp or PowerDeviceKind.FloorLamp => LampVersion,
        PowerDeviceKind.Heater => HeaterVersion,
        PowerDeviceKind.Workbench => WorkbenchVersion,
        _ => Version
    };
}
