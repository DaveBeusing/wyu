using System.Buffers;
using System.Buffers.Binary;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

internal static class InventoryOrePreview
{
    private const int RowBytes = 32;
    // Groundwork's canonical overlay retains these flags across fill/remove cycles.
    private const long PreviouslyDepletedOrPlaced = (1L << 16) | (1L << 17);

    internal static bool TryCount(VolumeStreamingLease lease, IPlanetBrickSource baseline, LatticeCoordinate center,
        out MinedDeposits deposits, int halfWidth = 1)
    {
        deposits = default;
        var size = lease.EditOverlayBytes;
        if (size < 8 || lease.EditLineage != baseline.Descriptor)
            return false;
        var buffer = ArrayPool<byte>.Shared.Rent(size);
        try
        {
            var bytes = buffer.AsSpan(0, size);
            if (!TryReadOverlay(lease, bytes, out var split))
                return false;
            var density = bytes[8..split];
            var material = bytes[split..];

            var (ore, coal) = (0, 0);
            for (var x = -halfWidth - 1; x <= halfWidth; x++)
            for (var y = -halfWidth - 1; y <= halfWidth; y++)
            for (var z = -halfWidth - 1; z <= halfWidth; z++)
            {
                var cell = new LatticeCoordinate(center.X + x, center.Y + y, center.Z + z);
                var rock = baseline.SampleMaterial(cell);
                if (rock is not (CavePlanet.Ore or CavePlanet.Coal) ||
                    TryRead(material, cell, out var previous) && (previous & PreviouslyDepletedOrPlaced) != 0)
                    continue;
                if (!DepletesOre(density, baseline, center, halfWidth, cell))
                    continue;
                if (rock == CavePlanet.Ore) ore++;
                else coal++;
            }
            deposits = new(ore, coal);
            return true;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>
    /// Scans the published terrain around the feet for ore and coal. Mined cells and filled terrain do not count. Returns false
    /// when a part of the range is not loaded, so that missing terrain never reads as "no ore".
    /// </summary>
    internal static bool TryScan(VolumeStreamingLease lease, IPlanetBrickSource baseline, PlanetVector foot, double reach,
        out OreScan ore, out OreScan coal)
    {
        ore = coal = default;
        var size = lease.EditOverlayBytes;
        if (size < 8 || lease.EditLineage != baseline.Descriptor || !Covers(lease, baseline.Descriptor, foot, reach + 1))
            return false;
        var buffer = ArrayPool<byte>.Shared.Rent(size);
        try
        {
            if (!TryReadOverlay(lease, buffer.AsSpan(0, size), out var split))
                return false;
            var material = buffer.AsMemory(split, size - split);
            Span<OreScan> scans = stackalloc OreScan[2];
            OreScanner.Scan(baseline.Descriptor, foot, reach, cell =>
            {
                var deposit = baseline.SampleMaterial(cell) switch { CavePlanet.Ore => 0, CavePlanet.Coal => 1, _ => -1 };
                return deposit >= 0 && !(TryRead(material.Span, cell, out var previous) && (previous & PreviouslyDepletedOrPlaced) != 0) &&
                    HasRock(lease, baseline.Descriptor, cell) ? deposit : -1;
            }, scans);
            (ore, coal) = (scans[0], scans[1]);
            return true;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>Finds the middle of the nearest ore and the nearest coal deposit that still holds something. It reads the generator
    /// and the changes of this world, so the ground there need not be loaded.</summary>
    internal static bool TryFindDeposits(VolumeStreamingLease lease, ReferencePlanet planet, PlanetVector foot,
        out PlanetVector? ore, out PlanetVector? coal)
    {
        ore = coal = null;
        var size = lease.EditOverlayBytes;
        if (size < 8 || lease.EditLineage != planet.Descriptor)
            return false;
        var buffer = ArrayPool<byte>.Shared.Rent(size);
        try
        {
            if (!TryReadOverlay(lease, buffer.AsSpan(0, size), out var split))
                return false;
            var material = buffer.AsSpan(split, size - split);
            Span<PlanetDeposit> found = stackalloc PlanetDeposit[32];
            foreach (ref readonly var deposit in found[..planet.FindDeposits(foot, ReferencePlanet.DepositReachMeters, found)])
            {
                ref var nearest = ref deposit.Material == CavePlanet.Ore ? ref ore : ref coal;
                if (nearest is null && !IsMinedOut(material, planet, deposit, out var middle))
                    nearest = middle;
            }
            return true;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static bool IsMinedOut(ReadOnlySpan<byte> material, ReferencePlanet planet, in PlanetDeposit deposit, out PlanetVector middle)
    {
        var radius = planet.Descriptor.RadiusMeters;
        var ground = planet.GroundHeight(new(deposit.X * radius, deposit.Y * radius, deposit.Z * radius));
        var height = radius + ground - deposit.DepthCells;
        middle = new(deposit.X * height, deposit.Y * height, deposit.Z * height);
        var center = planet.Descriptor.SampleAt(middle).Vertex;
        // The ragged edge reaches a quarter farther. A deposit follows the slope of the ground, so its height needs more room.
        var width = deposit.RadiusCells * 1.25 + 2;
        var reach = (int)Math.Ceiling(width) + 3;
        if (!HasRowWithin(material, center, reach))
            return false;
        for (var x = -reach; x <= reach; x++)
        for (var y = -reach; y <= reach; y++)
        for (var z = -reach; z <= reach; z++)
        {
            var cell = new LatticeCoordinate(center.X + x, center.Y + y, center.Z + z);
            // A neighbour of the same kind can reach into this box.
            var along = x * deposit.X + y * deposit.Y + z * deposit.Z;
            if (x * x + y * y + z * z - along * along <= width * width && planet.Field.SampleMaterial(cell) == deposit.Material &&
                !(TryRead(material, cell, out var previous) && (previous & PreviouslyDepletedOrPlaced) != 0))
                return false;
        }
        return true;
    }

    private static bool HasRowWithin(ReadOnlySpan<byte> rows, LatticeCoordinate center, int reach)
    {
        for (; rows.Length >= RowBytes; rows = rows[RowBytes..])
            if (Math.Abs(BinaryPrimitives.ReadInt64LittleEndian(rows) - center.X) <= reach &&
                Math.Abs(BinaryPrimitives.ReadInt64LittleEndian(rows[8..]) - center.Y) <= reach &&
                Math.Abs(BinaryPrimitives.ReadInt64LittleEndian(rows[16..]) - center.Z) <= reach)
                return true;
        return false;
    }

    private static bool TryReadOverlay(VolumeStreamingLease lease, Span<byte> bytes, out int split)
    {
        split = 0;
        if (!lease.TryWriteEditOverlay(bytes, out var written) || written != bytes.Length)
            return false;
        var densityCount = BinaryPrimitives.ReadInt32LittleEndian(bytes);
        var materialCount = BinaryPrimitives.ReadInt32LittleEndian(bytes[4..]);
        if (densityCount < 0 || materialCount < 0 || 8L + RowBytes * ((long)densityCount + materialCount) != bytes.Length)
            return false;
        split = 8 + RowBytes * densityCount;
        return true;
    }

    // The loaded window is a box, so it holds the range when it holds the corners around it.
    private static bool Covers(VolumeStreamingLease lease, PlanetDescriptor planet, PlanetVector foot, double reach)
    {
        for (var corner = 0; corner < 8; corner++)
            if (!lease.TryReadDensity(planet.SampleAt(new(foot.X + ((corner & 1) == 0 ? -reach : reach),
                foot.Y + ((corner & 2) == 0 ? -reach : reach), foot.Z + ((corner & 4) == 0 ? -reach : reach))), out _))
                return false;
        return true;
    }

    private static bool HasRock(VolumeStreamingLease lease, PlanetDescriptor planet, LatticeCoordinate cell)
    {
        for (var corner = 0; corner < 8; corner++)
            if (lease.TryReadDensity(new(planet.WorldId, planet.PlanetId, new(cell.X + (corner & 1),
                cell.Y + (corner >> 1 & 1), cell.Z + (corner >> 2))), out var density) && density < 0)
                return true;
        return false;
    }

    // Preview only. The authoritative edit recomputes depletion and accepts the warning
    // only for the exact brush, inventory revision and count staged by Groundwork.
    private static bool DepletesOre(ReadOnlySpan<byte> density, IPlanetBrickSource baseline, LatticeCoordinate center,
        int halfWidth, LatticeCoordinate cell)
    {
        var hadSolid = false;
        for (var x = 0; x <= 1; x++)
        for (var y = 0; y <= 1; y++)
        for (var z = 0; z <= 1; z++)
        {
            var corner = new LatticeCoordinate(cell.X + x, cell.Y + y, cell.Z + z);
            var value = TryRead(density, corner, out var edited) ? edited : baseline.SampleDensity(corner);
            if (value >= 0)
                continue;
            if (Math.Abs(corner.X - center.X) > halfWidth || Math.Abs(corner.Y - center.Y) > halfWidth || Math.Abs(corner.Z - center.Z) > halfWidth)
                return false;
            hadSolid = true;
        }
        return hadSolid;
    }

    private static bool TryRead(ReadOnlySpan<byte> rows, LatticeCoordinate key, out long value)
    {
        var low = 0;
        var high = rows.Length / RowBytes - 1;
        while (low <= high)
        {
            var index = low + (high - low) / 2;
            var row = rows.Slice(index * RowBytes, RowBytes);
            var compare = Read(row).CompareTo(key.X);
            if (compare == 0) compare = Read(row[8..]).CompareTo(key.Y);
            if (compare == 0) compare = Read(row[16..]).CompareTo(key.Z);
            if (compare == 0)
            {
                value = Read(row[24..]);
                return true;
            }
            if (compare < 0) low = index + 1;
            else high = index - 1;
        }
        value = 0;
        return false;

        static long Read(ReadOnlySpan<byte> bytes) => BinaryPrimitives.ReadInt64LittleEndian(bytes);
    }
}
