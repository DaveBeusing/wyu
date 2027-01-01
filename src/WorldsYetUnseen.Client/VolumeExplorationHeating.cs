using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

/// <summary>Reads the ground between its grid points, one metre apart, where the picture and the collision have it. Water
/// holds the air like the ground does.</summary>
/// <param name="waterDepth">Depth below the sea or a lake, zero or less out of the water.</param>
internal readonly struct RoomProbe(VolumeStreamingLease terrain, PlanetDescriptor planet, Func<PlanetVector, double> waterDepth) : IRoomProbe
{
    // Walls stand level and slopes do not. A gap of this height under a wall does not count.
    private const double GapMeters = .25;
    // From the middle of the smallest block to its corner.
    private static readonly double BlockReachMeters = Math.Sqrt(3) / 2 * ConstructionGridBounds.CellMeters;

    public RoomGround Probe(PlanetVector position)
    {
        if (waterDepth(position) > 0)
            return RoomGround.Solid;
        var cell = planet.CellSizeMeters;
        var (x, y, z) = (position.X / cell, position.Y / cell, position.Z / cell);
        var (lowX, lowY, lowZ) = (Math.Floor(x), Math.Floor(y), Math.Floor(z));
        var (partX, partY, partZ) = (x - lowX, y - lowY, z - lowZ);
        var (sum, slopeX, slopeY, slopeZ) = (0d, 0d, 0d, 0d);
        for (var corner = 0; corner < 8; corner++)
        {
            var (highX, highY, highZ) = (corner & 1, corner >> 1 & 1, corner >> 2);
            if (!terrain.TryReadDensity(new(planet.WorldId, planet.PlanetId, new((int)lowX + highX, (int)lowY + highY, (int)lowZ + highZ)), out var density))
                return RoomGround.Unknown;
            var (weightX, weightY, weightZ) = (highX == 0 ? 1 - partX : partX, highY == 0 ? 1 - partY : partY, highZ == 0 ? 1 - partZ : partZ);
            sum += density * weightX * weightY * weightZ;
            slopeX += density * (2 * highX - 1) * weightY * weightZ;
            slopeY += density * (2 * highY - 1) * weightX * weightZ;
            slopeZ += density * (2 * highZ - 1) * weightX * weightY;
        }
        var gap = GapMeters / cell;
        if (sum < gap * PlanetDensityField.UnitsPerCell)
            return RoomGround.Solid;
        // At dug rock the density rises faster than the distance, so a gap too small for any block would stay open. Its slope
        // finds such cells. It can take the rock for too close, so the collision decides whether a block has room.
        if (sum * sum >= gap * gap * (slopeX * slopeX + slopeY * slopeY + slopeZ * slopeZ))
            return RoomGround.Air;
        return terrain.Sweep(new VolumeCapsule(position, position, BlockReachMeters), default).Status switch
        {
            VolumeQueryStatus.Clear => RoomGround.Air,
            VolumeQueryStatus.CoverageUnavailable => RoomGround.Unknown,
            _ => RoomGround.Solid,
        };
    }
}

internal sealed partial class VolumeExploration
{
    // A full search for one heater ends after a quarter of a second.
    internal const int RoomCellsPerTick = 512;
    private RoomSearch? _room;
    private Func<PlanetVector, double>? _roomWater;

    /// <summary>Runs once for each step on foot. A world without a warm or running heater does no work.</summary>
    private void UpdateRoom(VolumeStreamingCoordinator terrain, CaveInventory current, PlanetVector foot)
    {
        if (!HasHeater(current.Power))
            return;
        using var lease = terrain.TryRead();
        if (lease is null)
            return;
        var probe = new RoomProbe(lease, Descriptor, _roomWater ??= WaterDepth);
        (_room ??= new()).Update(foot, current.Construction, lease.Info.TerrainRevision, RoomCellsPerTick, ref probe);
    }

    /// <summary>What the heaters around the player add to the air outside.</summary>
    private double WarmAir(CaveInventory current, PlanetVector foot, double outside)
    {
        if (outside >= RoomHeat.Comfort || !HasHeater(current.Power))
            return outside;
        var room = _room?.Current ?? Room.Unknown;
        var (levels, warmest) = (0d, outside);
        var body = Add(foot, Scale(Unit(foot), PlanetSurfaceWalker.BodyHeight / 2));
        foreach (var device in current.Power.Devices)
        {
            if (device is not { Kind: PowerDeviceKind.Heater, Energy: > 0 })
                continue;
            // The water takes the heat of a heater that stands in it.
            if (BaseOperations.TryGetCenter(current.Construction, device.Id, out var center) && WaterDepth(center) > 0)
                continue;
            var level = RoomHeat.Level(device);
            var inside = room.Heaters.Contains(device.Id);
            if (inside)
                levels += level;
            // A wall keeps the heat of the next room away.
            if ((inside || room.Status != RoomStatus.Closed) && current.Construction.TryGetBlock(device.Id, out var block) &&
                current.Construction.TryGetAnchor(block.AnchorId, out var anchor))
                warmest = Math.Max(warmest, RoomHeat.Beside(outside, level, RoomHeat.Distance(block.Box(anchor), body)));
        }
        return Math.Max(warmest, RoomHeat.InRoom(outside, levels, room.CubicMeters));
    }

    private static bool HasHeater(PowerState power)
    {
        foreach (var device in power.Devices)
            if (device.Kind == PowerDeviceKind.Heater)
                return true;
        return false;
    }

    /// <summary>The air around the player and why it does not get warm.</summary>
    private string DescribeRoom(uint heater)
    {
        if (ReadInventory() is { } current && BaseOperations.TryGetCenter(current.Construction, heater, out var center) && WaterDepth(center) > 0)
            return "The heater stands in water and warms nothing.";
        var room = _room?.Current ?? Room.Unknown;
        var air = _airTemperature is { } temperature ? $"Air here {Celsius(temperature)}" : null;
        var state = room.Status switch
        {
            RoomStatus.Closed when room.Heaters.Contains(heater) => FormattableString.Invariant($"Closed room, {room.CubicMeters:0} m³"),
            RoomStatus.Closed => "The heater stands in another room.",
            RoomStatus.Open => FormattableString.Invariant($"The room is open, larger than {RoomHeat.CubicMetersPerHeater} m³ for each heater\nor longer than {RoomSearch.LongestMeters} m. Only the air within {RoomHeat.NearMeters:0} m gets warmer."),
            _ => null,
        };
        return string.Join('\n', new[] { air, state }.Where(static line => line is not null));
    }
}
