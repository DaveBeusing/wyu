using System.Numerics;
using Groundwork.Rendering;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

internal sealed partial class ReferenceProps
{
    // Grass and scree stay passable. Only these candidates can become a rock, a tree or a fallen trunk. With a climate every one can.
    private uint FirstSolidOrdinal => planet.Climate is null ? 5u : 0;
    // Covers the longest rock at its steepest lean, the body and one step.
    private const double SolidReach = 1.9;
    // Boxes continue below the ground, so that no gap opens under them on a slope.
    private const double SolidDepth = 0.5;
    // Half width, height above the ground and half depth, before the size of the instance. The rock follows Boulder 01.
    internal static readonly PlanetVector RockShape = new(0.55, 0.8, 0.8);
    internal static readonly PlanetVector TrunkShape = new(0.16, 2, 0.16);
    internal static readonly PlanetVector LogShape = new(ReferenceFoliage.LogReach, 1.45 * ReferenceFoliage.LogRadius, ReferenceFoliage.LogRadius);
    internal static readonly bool SolidUnlessOff = Environment.GetEnvironmentVariable("WYU_SOLID_PROPS") != "off";
    private readonly Dictionary<(PropCellKey Cell, uint Ordinal), ConstructionBox?> _solid = [];
    private VolumePublicationInfo _solidGround;

    /// <summary>Whether trees and rocks stop the player. The game turns it on, scripted routes keep their paths.</summary>
    internal bool Solid { get; init; }

    /// <summary>The solid props around a place, or null if there is none. They follow from the published ground alone, so
    /// they do not depend on which props are already shown.</summary>
    internal SolidProps? FindSolid(VolumeStreamingCoordinator terrain, VolumePublicationInfo publication, PlanetVector foot)
    {
        if (!Solid)
            return null;
        if (_solidGround != publication)
        {
            _solid.Clear();
            _solidGround = publication;
        }
        VolumeStreamingLease? lease = null;
        List<ConstructionBox>? near = null;
        var here = Scale(Unit(foot), planet.Descriptor.RadiusMeters);
        // Like the drawn props, only those of the planet face under the player exist.
        var face = Face(here);
        var (u, v) = (face / 2) switch
        {
            0 => (here.Y, here.Z),
            1 => (here.X, here.Z),
            _ => (here.X, here.Y),
        };
        try
        {
            for (var x = Cell(u - SolidReach); x <= Cell(u + SolidReach); x++)
            for (var y = Cell(v - SolidReach); y <= Cell(v + SolidReach); y++)
            for (var ordinal = FirstSolidOrdinal; ordinal < Candidates; ordinal++)
            {
                var key = new PropCellKey(x, y, face);
                if (!TryCandidate(key, ordinal, out var hash, out var surface) || Length(Subtract(surface, here)) > SolidReach)
                    continue;
                if (!_solid.TryGetValue((key, ordinal), out var box))
                {
                    lease ??= terrain.TryRead();
                    // Without this ground the player cannot move either.
                    if (lease is null || lease.Info != publication)
                        return null;
                    _solid.Add((key, ordinal), box = SampleSolid(lease, ordinal, hash, surface));
                }
                if (box is { } solid)
                    (near ??= []).Add(solid);
            }
        }
        finally { lease?.Dispose(); }
        return near is null ? null : new([.. near]);

        static long Cell(double value) => (long)Math.Floor(value / CellSize);
    }

    /// <summary>The slope of walkable ground under the player, found by the same probe as in the walking step.</summary>
    internal static PlanetVector? FindSlope(VolumeStreamingCoordinator terrain, PlanetWalkState player)
    {
        using var lease = terrain.TryRead();
        var up = Unit(player.Position);
        return lease?.Sweep(ConstructionCollision.Body(player), Scale(up, -0.02)) is { Status: VolumeQueryStatus.Contact } hit &&
            Dot(hit.Normal, up) >= SolidProps.Walkable ? hit.Normal : null;
    }

    private ConstructionBox? SampleSolid(VolumeStreamingLease lease, uint ordinal, ulong hash, PlanetVector surface)
    {
        Span<VolumeRayHit> hits = stackalloc VolumeRayHit[8];
        var up = Unit(surface);
        return TryStand(lease, ordinal, hash, up, ExpectedElevation(surface), hits, out var kind, out var size, out var foot, out var ground) && (kind == 1 || IsTree(kind) || kind == (int)ReferencePlant.DeadWood)
            ? SolidBox(kind, size, hash, up, foot, ground) : null;
    }

    // The box takes the rotation and the offset of the drawn instance, see Place.
    private ConstructionBox SolidBox(int kind, float scale, ulong hash, PlanetVector up, PlanetVector foot, PlanetVector ground)
    {
        var (shape, spin) = (kind switch { 1 => RockShape, (int)ReferencePlant.DeadWood => LogShape, _ => TrunkShape }, Spin(hash));
        var axis = up;
        var turn = ReferenceStones.Tilt(Narrow(up)) * spin;
        if (texturedStones && kind == 1)
        {
            (turn, var offset) = ReferenceStones.Rest(Narrow(ground), spin, scale);
            (axis, foot) = (Unit(ground), Add(foot, new(offset.X, offset.Y, offset.Z)));
        }
        else if (kind == (int)ReferencePlant.DeadWood)
            (turn, axis) = (ReferenceStones.Tilt(Narrow(ground)) * spin, Unit(ground));
        var side = Vector3.Transform(Vector3.UnitX, turn);
        var x = new PlanetVector(side.X, side.Y, side.Z);
        x = Unit(Subtract(x, Scale(axis, Dot(x, axis))));
        var z = new PlanetVector(x.Y * axis.Z - x.Z * axis.Y, x.Z * axis.X - x.X * axis.Z, x.X * axis.Y - x.Y * axis.X);
        var height = shape.Y * scale;
        return new(Add(foot, Scale(axis, (height - SolidDepth) / 2)), x, axis, z,
            new(shape.X * scale, (height + SolidDepth) / 2, shape.Z * scale));

        static Vector3 Narrow(PlanetVector value) => Vector3.Normalize(new((float)value.X, (float)value.Y, (float)value.Z));
    }
}
