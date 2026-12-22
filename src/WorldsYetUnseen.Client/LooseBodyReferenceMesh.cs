using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

/// <summary>The WP18 reference collision mesh: the game's own terrain in one 4 x 4 x 4-brick window with a fixed level-of-detail
/// map, full detail in the first two X columns and half detail in the others, plus one wall beside the seam.</summary>
internal static class LooseBodyReferenceMesh
{
    internal const string Id = "wyu-wp18-reference-mesh-x-columns-v1";
    private const int MinimumTriangles = 4096;
    /// <summary>World X of the seam between both levels of detail in the start window.</summary>
    internal const double SeamX = 0;
    // The wall is a normal terrain edit. Edits refine every brick within four cells, so it stays five cells inside the detailed half.
    private const int WallWest = -20, WallEast = -5, WallSouth = 26, WallNorth = 29, WallHeight = 3, WallFooting = 2;

    internal static VolumeStreamingSelection Select(VolumeStreamingSelection window)
    {
        if (window.Width != 4 || window.Requests.Length != 64) throw new InvalidOperationException("The reference mesh needs a window of four bricks per axis.");
        var strides = new int[64];
        for (int i = 0; i < strides.Length; i++) strides[i] = Stride(window.Requests[i].Brick, window.Minimum);
        return window.WithMeshStrides(strides);
    }
    private static int Stride(LatticeBrick brick, LatticeBrick minimum) => brick.X - minimum.X < 2 ? 1 : 2;

    /// <summary>Start places on the slope that falls towards the wall, with their velocity east and south in m/s.</summary>
    internal static IEnumerable<(double X, double Z, double Eastward, double Southward)> Paths()
    {
        const double SeamSpeed = 2.5, WallSpeed = 1.5;
        for (int i = 0; i < 96; i++)
        {
            double distance = 1 + i / 2 % 4, z = 31 + i / 8;
            yield return i % 2 == 0 ? (SeamX - distance, z, SeamSpeed, 0) : (SeamX + distance, z, -SeamSpeed, 0);
        }
        for (int i = 0; i < 32; i++) yield return (WallWest + 1 + i % 16 * 0.875, WallNorth + 1.5 + i / 16, 0, WallSpeed);
    }

    /// <summary>Puts the covered region first and the changed one second. Edits refine their bricks, so only the detailed half may be
    /// edited. A window that loses coverage may only move along Z, because the level of detail follows its X columns.</summary>
    internal static T[] OrderRegions<T>(T[] regions, Func<T, LatticeBrick> key, LatticeBrick? player)
    {
        foreach (var affected in regions)
        {
            var changed = key(affected);
            if (changed.X != 0) continue;
            foreach (var safe in regions)
            {
                var kept = key(safe);
                if (kept == changed || player is { } foot &&
                    (kept.X != changed.X || kept.Y != changed.Y || kept.Z != foot.Z)) continue;
                return [safe, affected];
            }
        }
        return [];
    }

    /// <summary>Places the wall on the published ground, so it depends only on the planet and its seed.</summary>
    internal static LooseBodyReferenceWall Wall(VolumeStreamingCoordinator terrain)
    {
        using var lease = terrain.TryRead() ?? throw new InvalidOperationException("Reference mesh terrain is not published.");
        double lowest = double.PositiveInfinity, highest = double.NegativeInfinity;
        ushort material = 0;
        Span<VolumeRayHit> hits = stackalloc VolumeRayHit[8];
        for (int z = WallSouth; z <= WallNorth; z++)
        for (int x = WallWest; x <= WallEast; x++)
        {
            var ray = lease.Raycast(new(x, ReferencePlanet.RadiusMeters + 48, z), new(x, ReferencePlanet.RadiusMeters - 48, z), hits);
            if (ray.Status != VolumeQueryStatus.Contact) throw new InvalidOperationException("The reference wall has no ground.");
            lowest = Math.Min(lowest, hits[0].Position.Y); highest = Math.Max(highest, hits[0].Position.Y);
            material = hits[0].Material;
        }
        return new(new(WallWest, (long)Math.Floor(lowest) - WallFooting, WallSouth), new(WallEast, (long)Math.Ceiling(highest) + WallHeight, WallNorth), material);
    }

    /// <summary>Checks the published mesh against the contract and describes it completely enough to compare two runs.</summary>
    internal static string Verify(VolumeStreamingCoordinator terrain)
    {
        using var lease = terrain.TryRead() ?? throw new InvalidOperationException("Reference mesh terrain is not published.");
        var minimum = lease.Info.Minimum;
        var groups = new List<string>();
        int bricks = 0, triangles = 0, transitions = 0;
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<long> origin = stackalloc long[4];
        Span<float> corners = stackalloc float[10];
        foreach (var mesh in lease.Meshes)
        {
            var low = mesh.Origin.Locate().Brick;
            for (int slot = 0; slot < 8; slot++, bricks++)
            {
                var brick = new LatticeBrick(low.X + (slot & 1), low.Y + (slot >> 1 & 1), low.Z + (slot >> 2));
                if ((mesh.LodMask >> slot & 1) + 1 != Stride(brick, minimum)) throw new InvalidOperationException($"Reference mesh brick {brick} has another level of detail.");
            }
            (origin[0], origin[1], origin[2], origin[3]) = (mesh.Origin.X, mesh.Origin.Y, mesh.Origin.Z, mesh.LodMask);
            hash.AppendData(MemoryMarshal.AsBytes(origin));
            int seam = 0;
            foreach (ref readonly var triangle in mesh.Triangles)
            {
                if (triangle.IsTransition) seam++;
                var (a, b, c) = (triangle.A.Position, triangle.B.Position, triangle.C.Position);
                a.CopyTo(corners); b.CopyTo(corners[3..]); c.CopyTo(corners[6..]);
                corners[9] = triangle.IsTransition ? 1 : 0;
                hash.AppendData(MemoryMarshal.AsBytes(corners));
            }
            groups.Add($"{mesh.Triangles.Length - seam}+{seam}");
            triangles += mesh.Triangles.Length; transitions += seam;
        }
        if (bricks != 64 || groups.Count != 8 || triangles < MinimumTriangles || transitions == 0)
            throw new InvalidOperationException($"Reference mesh is incomplete: {bricks} bricks, {triangles} triangles, {transitions} at the seam.");
        return FormattableString.Invariant(
            $"id={Id} minimum={minimum.X},{minimum.Y},{minimum.Z} fine=32 coarse=32 triangles={triangles} transition={transitions} groups={string.Join(',', groups)} sha256={Convert.ToHexString(hash.GetHashAndReset())}");
    }
}

/// <summary>One solid box of terrain. Its long faces are steep enough to stop a rock.</summary>
internal readonly record struct LooseBodyReferenceWall(LatticeCoordinate Minimum, LatticeCoordinate Maximum, ushort Material)
{
    /// <summary>True when a rock of this radius touches one of the vertical faces.</summary>
    internal bool Touches(PlanetVector center, double radius)
    {
        const double Slack = 0.05;
        double reach = radius + 0.5 + Slack;
        return center.Y > Minimum.Y && center.Y < Maximum.Y &&
            center.X > Minimum.X - reach && center.X < Maximum.X + reach && center.Z > Minimum.Z - reach && center.Z < Maximum.Z + reach;
    }
}

/// <summary>Counts what the active rocks really did on the reference mesh. Reads committed snapshots after each timed interval.</summary>
internal sealed class LooseBodyReferencePaths(LooseBodyReferenceWall wall)
{
    private readonly (ulong Generation, bool Fine)[] _sides = new (ulong, bool)[LooseBodyFleet.Capacity];
    private readonly long[] _held = new long[Enum.GetValues<VolumeQueryStatus>().Length];
    internal long ToCoarse { get; private set; }
    internal long ToFine { get; private set; }
    internal long FineTicks { get; private set; }
    internal long CoarseTicks { get; private set; }
    internal long SeamTicks { get; private set; }
    internal long WallTicks { get; private set; }
    internal long HeldTicks => _held.Sum();

    internal void Observe(ReadOnlySpan<LooseBodySnapshot> bodies)
    {
        foreach (ref readonly var body in bodies)
        {
            if (body.State.Sleeping) continue;
            double x = body.State.Position.X, radius = body.Settings.Radius;
            bool fine = x < LooseBodyReferenceMesh.SeamX;
            ref var side = ref _sides[body.Id.Slot];
            if (side.Generation == body.Id.Generation && side.Fine != fine)
            {
                if (fine) ToFine++; else ToCoarse++;
            }
            side = (body.Id.Generation, fine);
            if (fine) FineTicks++; else CoarseTicks++;
            if (Math.Abs(x - LooseBodyReferenceMesh.SeamX) <= radius) SeamTicks++;
            if (wall.Touches(body.State.Position, radius)) WallTicks++;
            if (body.LastStatus is not (VolumeQueryStatus.Clear or VolumeQueryStatus.Contact)) _held[(int)body.LastStatus]++;
        }
    }
    public override string ToString() => FormattableString.Invariant(
        $"toCoarse={ToCoarse} toFine={ToFine} fineTicks={FineTicks} coarseTicks={CoarseTicks} seamTicks={SeamTicks} wallTicks={WallTicks} heldBudget={_held[(int)VolumeQueryStatus.BudgetExceeded]} heldOverlap={_held[(int)VolumeQueryStatus.InitialOverlap]} heldCoverage={_held[(int)VolumeQueryStatus.CoverageUnavailable]} held={HeldTicks}");
}
