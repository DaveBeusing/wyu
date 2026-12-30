using System.Buffers.Binary;
using Groundwork.Voxels;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

/// <summary>Terrain windows, start position and walking steps of the cave worlds. No renderer or window is needed.</summary>
internal static class CaveTerrain
{
    internal static readonly VolumeQueryLimits Queries = new(16_000_000, 256);

    /// <summary>Surface probes along the cave mouth, in the order in which a new world tries them.</summary>
    internal static IEnumerable<PlanetVector> Probes()
    {
        foreach (var offset in new[] { 0, -2, 2, -4, 4, -6, 6 })
            yield return CavePlanet.SurfaceProbe with { Z = CavePlanet.SurfaceProbe.Z + offset };
    }

    internal static VolumeCapsule Body(PlanetVector foot)
    {
        var up = Unit(foot);
        const double radius = PlanetSurfaceWalker.BodyRadius;
        return new(Add(foot, Scale(up, radius)),
            Add(foot, Scale(up, PlanetSurfaceWalker.BodyHeight - radius)), radius);
    }

    internal static VolumeStreamingSelection Select(PlanetDescriptor planet, PlanetVector position, PlanetVector heading,
        VolumeEditDependencies? footprint = null, int supportCells = 12)
    {
        var up = Unit(position);
        var forward = Unit(Subtract(heading, Scale(up, Dot(heading, up))));
        return VolumeStreamingSelection.SelectCave(planet, position, forward, Body(position),
            Scale(forward, 18), footprint, supportCells: Math.Max(supportCells, 12));
    }

    internal static PlanetWalkState? TryConfirm(VolumeStreamingLease lease, PlanetVector probe)
    {
        var up = Unit(probe);
        Span<VolumeRayHit> hits = stackalloc VolumeRayHit[8];
        var floor = lease.Raycast(probe with { X = probe.X + 4 }, probe with { X = probe.X - 12 }, hits, Queries);
        if (floor.Status != VolumeQueryStatus.Contact || Dot(hits[0].Normal, up) <= 0)
            return null;
        var foot = hits[0].Position with { X = hits[0].Position.X + 0.055 };
        if (lease.Sweep(Body(foot), default, Queries).Status != VolumeQueryStatus.Clear)
            return null;
        if (lease.Sweep(Body(foot), Scale(up, -0.1), Queries).Status != VolumeQueryStatus.Contact)
            return null;
        return new PlanetWalkState(foot, CavePlanet.Heading, default);
    }

    /// <summary>Plans one walking step. Close to several surfaces the ordinary sweep can use up its budget without an
    /// answer. It can also end in contact at its final clearance check. That holds the player without gravity, so the
    /// same input would hold them again on every later tick. The exact time-of-impact step then decides the same input
    /// within the same limits. If it gives no answer either, the player stays held.</summary>
    internal static VolumeMovementDraft? TryPlanMovement(VolumeStreamingCoordinator terrain, PlanetWalkState state,
        double forward, double right, out VolumeQueryStatus status,
        Func<VolumeCapsule, VolumeCapsule, VolumeSweepResult>? obstacles = null)
    {
        var draft = Plan(VolumeWalkingPolicy.None, out status);
        if (status is not (VolumeQueryStatus.BudgetExceeded or VolumeQueryStatus.Contact))
            return draft;
        var exact = Plan(VolumeWalkingPolicy.ExactSlide, out var exactStatus);
        if (exact is null && draft is not null)
            return draft;
        status = exactStatus;
        return exact;

        VolumeMovementDraft? Plan(VolumeWalkingPolicy policy, out VolumeQueryStatus result) => obstacles is null
            ? terrain.TryPlanMovement(state, forward, right, policy, out result, Queries)
            : terrain.TryPlanMovementWithStaticObstacles(state, forward, right, obstacles, policy, out result, Queries);
    }
}

/// <summary>Landing footprint and gear sweeps, answered by published collision.</summary>
internal static class LandingFootprint
{
    internal const double OuterHeight = 72;
    internal const int SupportCells = 32;
    internal const double MinimumNormal = 0.87;
    private const double GearRadius = 0.4;
    private const double PadDistance = 5;
    private const double PadRayDepth = 7;
    private const int WindowBricks = 4;
    private const double GearHeight = 1.25;
    private static readonly VolumeQueryLimits Queries = new(8_000_000, 128);

    /// <summary>Centre of the terrain window for takeoff and landing. It must cover every pad beside the player up to the
    /// flight boundary. Windows start at brick edges, so on low ground the usual centre can end below that boundary.
    /// Only then the centre moves to the next brick edge along that axis. There all four brick layers have full detail.</summary>
    internal static PlanetVector CoverageCenter(PlanetDescriptor planet, PlanetVector position)
    {
        var up = Unit(position);
        var center = Add(position, Scale(up, 26));
        var lower = Length(position) - PadRayDepth;
        var upper = planet.RadiusMeters + OuterHeight + 1 + GearHeight;
        var reach = PadDistance * upper / Length(position) + GearRadius;
        return new(Axis(center.X, up.X), Axis(center.Y, up.Y), Axis(center.Z, up.Z));

        double Axis(double middle, double direction)
        {
            // One cell of slack for the query's own cell range.
            var side = reach * Math.Sqrt(Math.Max(0, 1 - direction * direction)) + planet.CellSizeMeters;
            var low = Math.Min(lower * direction, upper * direction) - side;
            var high = Math.Max(lower * direction, upper * direction) + side;
            var brick = PlanetDescriptor.BrickEdge * planet.CellSizeMeters;
            const int half = WindowBricks / 2;
            var edge = Math.Floor(Math.Round(middle / planet.CellSizeMeters) / PlanetDescriptor.BrickEdge);
            if (low >= (edge - half) * brick && high <= (edge + half) * brick)
                return middle;
            var moved = high > (edge + half) * brick ? Math.Ceiling(high / brick) - half : Math.Floor(low / brick) + half;
            return low >= (moved - half) * brick && high <= (moved + half) * brick ? moved * brick : middle;
        }
    }

    /// <summary>Pads five metres ahead, to the right, to the left and behind the player.</summary>
    internal static PlanetVector[] Anchors(PlanetWalkState player)
    {
        var up = Unit(player.Position);
        var forward = Scale(player.Heading, PadDistance);
        var right = Scale(new PlanetVector(player.Heading.Y * up.Z - player.Heading.Z * up.Y,
            player.Heading.Z * up.X - player.Heading.X * up.Z,
            player.Heading.X * up.Y - player.Heading.Y * up.X), PadDistance);
        return [Add(player.Position, forward), Add(player.Position, right),
            Subtract(player.Position, right), Subtract(player.Position, forward)];
    }

    internal static VolumeCapsule GearBody(PlanetVector foot, PlanetVector up) =>
        new(Add(foot, Scale(up, GearRadius)), Add(foot, Scale(up, GearHeight - GearRadius)), GearRadius);

    internal static VolumeSweepResult SweepGear(VolumeStreamingLease lease, PlanetVector start, PlanetVector end) =>
        lease.Sweep(GearBody(start, Unit(start)), Subtract(end, start), Queries);

    internal static bool TryFindPad(VolumeStreamingLease lease, PlanetVector anchor, PlanetVector outer,
        out PlanetVector pad, out string blocked)
    {
        pad = default;
        var up = Unit(anchor);
        Span<VolumeRayHit> hits = stackalloc VolumeRayHit[8];
        var ray = lease.Raycast(outer, Scale(up, Length(anchor) - PadRayDepth), hits, Queries);
        blocked = $"pad ray {ray.Status}";
        if (ray.Status != VolumeQueryStatus.Contact || ray.Count == 0 || Dot(hits[0].Normal, up) < MinimumNormal)
            return false;
        var start = Add(hits[0].Position, Scale(up, 2));
        var end = Add(hits[0].Position, Scale(up, -1.5));
        var support = SweepGear(lease, start, end);
        blocked = $"landing footprint {support.Status}";
        if (support.Status != VolumeQueryStatus.Contact || Dot(support.Normal, up) < MinimumNormal)
            return false;
        pad = Add(start, Scale(Subtract(end, start), support.Fraction));
        return true;
    }

    /// <summary>Requires unreduced terrain in the four metres that enclose the local sweep and the gear.</summary>
    internal static bool HasFineCoverage(PlanetDescriptor planet, VolumeStreamingSelection selection, PlanetVector pad)
    {
        var extent = new PlanetVector(4, 4, 4);
        var lower = planet.SampleAt(Subtract(pad, extent)).Vertex.Locate().Brick;
        var upper = planet.SampleAt(Add(pad, extent)).Vertex.Locate().Brick;
        for (var z = lower.Z; z <= upper.Z; z++)
        for (var y = lower.Y; y <= upper.Y; y++)
        for (var x = lower.X; x <= upper.X; x++)
            if (StrideAt(selection, new(x, y, z)) != 1)
                return false;
        return true;
    }

    internal static VolumeSweepResult SweepCorridor(VolumeStreamingLease lease, PlanetVector anchor, PlanetVector pad, PlanetVector outer) =>
        SweepGear(lease, Add(pad, Scale(Unit(anchor), 0.04)), outer);

    internal static int StrideAt(VolumeStreamingSelection selection, LatticeBrick brick)
    {
        foreach (var request in selection.Requests)
            if (request.Brick == brick)
                return request.Stride;
        return 0;
    }
}

/// <summary>Why a takeoff request cannot start. Every value other than Ready has one player instruction.</summary>
internal enum TakeoffStatus
{
    Ready,
    TerrainPending,
    TerrainClosed,
    UnderRoof,
    OffGround,
    NoClearance,
    NoLevelGround,
    ConstructionInTheWay,
    CorridorObstructed,
    TerrainRaisedTooHigh,
}

/// <summary>The player's own position before a takeoff. The craft's pad is checked separately by <see cref="LandingFootprint"/>.</summary>
internal static class LaunchSurface
{
    private const double FootTolerance = 0.25;

    /// <summary>Requires that the first contact from exterior air is the ground at the player's feet, facing outward.
    /// Its slope is not limited: the craft starts from its own level pad and never stands here.</summary>
    internal static TakeoffStatus Check(VolumeStreamingLease lease, PlanetDescriptor planet, PlanetVector foot)
    {
        var up = Unit(foot);
        var exterior = Math.Max(planet.RadiusMeters + CavePlanet.MaximumConnectedRelief, Length(foot));
        // Terrain without an edit lineage has no edited samples.
        var overlay = new byte[lease.EditLineage is null ? 0 : lease.EditOverlayBytes];
        if (lease.EditLineage is not null && (!lease.TryWriteEditOverlay(overlay, out var written) || written != overlay.Length))
            return TakeoffStatus.TerrainPending;
        for (var offset = 8; offset < overlay.Length; offset += 32)
        {
            var row = overlay.AsSpan(offset, 24);
            var vertex = new PlanetVector(BinaryPrimitives.ReadInt64LittleEndian(row),
                BinaryPrimitives.ReadInt64LittleEndian(row[8..]), BinaryPrimitives.ReadInt64LittleEndian(row[16..]));
            exterior = Math.Max(exterior, Length(Scale(vertex, planet.CellSizeMeters)));
        }
        // Start beyond the edited sample envelope. Require published air and complete query coverage.
        var outer = Scale(up, exterior + 4 * planet.CellSizeMeters);
        if (!lease.TryReadDensity(planet.SampleAt(outer), out var density) || density <= 0)
            return TakeoffStatus.TerrainPending;
        Span<VolumeRayHit> hits = stackalloc VolumeRayHit[8];
        var ray = lease.Raycast(outer, Add(foot, Scale(up, -FootTolerance)), hits, CaveTerrain.Queries);
        if (ray.Status == VolumeQueryStatus.Clear)
            return TakeoffStatus.OffGround;
        if (ray.Status != VolumeQueryStatus.Contact || ray.Count == 0)
            return TakeoffStatus.TerrainPending;
        if (Length(Subtract(hits[0].Position, foot)) > FootTolerance)
            return TakeoffStatus.UnderRoof;
        return Dot(hits[0].Normal, up) > 0 &&
            lease.Sweep(CaveTerrain.Body(foot), default, CaveTerrain.Queries).Status == VolumeQueryStatus.Clear
            ? TakeoffStatus.Ready : TakeoffStatus.NoClearance;
    }

    internal static string Describe(TakeoffStatus status) => status switch
    {
        TakeoffStatus.TerrainPending => "Takeoff blocked. Wait for terrain to finish loading, then press F6 again.",
        TakeoffStatus.TerrainClosed => "Takeoff blocked. Terrain has stopped. Leave this world and reopen it.",
        TakeoffStatus.UnderRoof => "Takeoff blocked. There is ground above you. Walk into the open, then press F6 again.",
        TakeoffStatus.OffGround => "Takeoff blocked. Stand on solid ground, then press F6 again.",
        TakeoffStatus.NoClearance => "Takeoff blocked. Step away from the terrain beside you, then press F6 again.",
        TakeoffStatus.NoLevelGround => "Takeoff blocked. The craft needs level ground within 5 m. Walk to flatter ground, then press F6 again.",
        TakeoffStatus.ConstructionInTheWay => "Takeoff blocked. A built block is in the way. Move away from it, then press F6 again.",
        TakeoffStatus.CorridorObstructed => "Takeoff blocked. Terrain is in the way of the craft. Walk into the open, then press F6 again.",
        TakeoffStatus.TerrainRaisedTooHigh => "Takeoff blocked. Raised terrain nearby is too high for the flight. Remove the highest part first.",
        _ => throw new ArgumentOutOfRangeException(nameof(status)),
    };
}
