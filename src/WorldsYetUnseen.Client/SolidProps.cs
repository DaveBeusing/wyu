using System.Numerics;
using Groundwork.Rendering;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

/// <summary>The trunks and rocks next to the player as boxes. A textured rock leans with its ground.</summary>
internal sealed class SolidProps(ConstructionBox[] boxes)
{
    // The walking step of the engine stops at any contact. Its input therefore ends this far in front of a side.
    private const double Skin = 0.001;
    private const int Turns = 3;
    // Below this the top of a prop carries the player.
    internal const double Walkable = 0.7071067811865476;
    // Next to an upright box a vertical motion changes the distance only by the curvature of the planet.
    private const double Drift = 0.002;
    // A body this little inside a prop only touches it.
    private const double Touch = 0.02;

    internal ReadOnlySpan<ConstructionBox> Boxes => boxes;

    internal Func<VolumeCapsule, VolumeCapsule, VolumeSweepResult> With(
        Func<VolumeCapsule, VolumeCapsule, VolumeSweepResult>? other) => other is null ? Sweep : (start, end) =>
    {
        var first = other(start, end);
        if (first.Status is not (VolumeQueryStatus.Clear or VolumeQueryStatus.Contact))
            return first;
        var second = Sweep(start, end);
        return second.Status == VolumeQueryStatus.Clear || second.Status == VolumeQueryStatus.Contact &&
            first.Status == VolumeQueryStatus.Contact && first.Fraction <= second.Fraction ? first : second;
    };

    internal VolumeSweepResult Sweep(VolumeCapsule start, VolumeCapsule end)
    {
        var first = new VolumeSweepResult(VolumeQueryStatus.Clear, 1, default, default, 0);
        foreach (var box in boxes)
        {
            var result = ConstructionCollision.SweepBox(box, start, end);
            if (result.Status == VolumeQueryStatus.InitialOverlap)
                result = Leave(box, start, end, result);
            if (result.Status is not (VolumeQueryStatus.Clear or VolumeQueryStatus.Contact))
                return result;
            if (result.Status == VolumeQueryStatus.Contact &&
                (first.Status == VolumeQueryStatus.Clear || result.Fraction < first.Fraction))
                first = result;
        }
        return first;
    }

    /// <summary>Turns the input along the sides ahead, so that the player walks past them on the ground instead of stopping.</summary>
    /// <param name="ground">The slope under the player. The walking step bends the input along it, also towards a prop.</param>
    /// <remarks>Only a proposal. The step with its own sweep still decides whether the player may go there.</remarks>
    internal (double Forward, double Right) Follow(PlanetWalkState player, PlanetVector? ground, double forward, double right)
    {
        const double reach = PlanetSurfaceWalker.WalkSpeed * PlanetSurfaceWalker.StepSeconds;
        var up = Unit(player.Position);
        var ahead = Subtract(player.Heading, Scale(up, Dot(player.Heading, up)));
        if (Length(ahead) < 1e-9)
            return (forward, right);
        ahead = Unit(ahead);
        var side = new PlanetVector(ahead.Y * up.Z - ahead.Z * up.Y, ahead.Z * up.X - ahead.X * up.Z, ahead.X * up.Y - ahead.Y * up.X);
        var way = Scale(Add(Scale(ahead, forward), Scale(side, right)), reach / Math.Max(1, Math.Sqrt(forward * forward + right * right)));
        var turned = false;
        for (var turn = 0; turn < Turns; turn++)
        {
            var hit = Sweep(ConstructionCollision.Body(player), ConstructionCollision.Body(player with { Position = Add(player.Position, Motion(way)) }));
            if (hit.Status != VolumeQueryStatus.Contact || Dot(hit.Normal, up) >= Walkable)
                break;
            var outward = Unit(Subtract(hit.Normal, Scale(up, Dot(hit.Normal, up))));
            // The side of a leaning rock is not upright. The input still changes only along the ground.
            var into = -Dot(Motion(way), hit.Normal);
            var rest = Math.Max(0, into * hit.Fraction - Skin);
            if (into <= rest)
                break;
            way = Add(way, Scale(outward, (into - rest) / Dot(Motion(outward), hit.Normal)));
            turned = true;
        }
        if (!turned)
            return (forward, right);
        // On a slope the turned input can become longer than the full one.
        var length = Math.Max(1, Length(way) / reach);
        return (Dot(way, ahead) / reach / length, Dot(way, side) / reach / length);

        PlanetVector Motion(PlanetVector input) => ground is { } normal ? Subtract(input, Scale(normal, Dot(input, normal))) : input;
    }

    // Loading, landing, teleporting or digging can put the player into a prop. From the middle every motion is free, so
    // nobody is enclosed. Closer to the surface only motions that do not lead deeper are, so nobody can push in.
    private static VolumeSweepResult Leave(ConstructionBox box, VolumeCapsule start, VolumeCapsule end, VolumeSweepResult overlap)
    {
        // The normal is zero while the axis of the body is inside the box. Then nothing counts as deeper.
        var outward = overlap.Normal;
        // The side of a leaning rock also faces up or down. Following the ground on the way out must not count as deeper.
        // Someone who only touches the side would slowly sink into it that way.
        var up = Unit(Subtract(start.B, start.A));
        if (Dot(outward, up) < Walkable && ConstructionCollision.Intersects(box, start with { Radius = start.Radius - Touch }))
            outward = Subtract(outward, Scale(up, Dot(outward, up)));
        var motion = Subtract(end.A, start.A);
        var away = Math.Min(Dot(motion, outward), Dot(Subtract(end.B, start.B), outward));
        return away >= -Drift * Length(motion)
            ? new(VolumeQueryStatus.Clear, 1, default, default, 0)
            : new(VolumeQueryStatus.Contact, 0, overlap.Normal, default, 0);
    }
}

internal sealed partial class ReferenceProps
{
    // Grass and scree stay passable. Only these candidates can become a rock or a tree.
    private const uint FirstSolidOrdinal = 5;
    // Covers the longest rock at its steepest lean, the body and one step.
    private const double SolidReach = 1.9;
    // Boxes continue below the ground, so that no gap opens under them on a slope.
    private const double SolidDepth = 0.5;
    // Half width, height above the ground and half depth, before the size of the instance. The rock follows Boulder 01.
    internal static readonly PlanetVector RockShape = new(0.55, 0.8, 0.8);
    internal static readonly PlanetVector TrunkShape = new(0.16, 2, 0.16);
    internal static readonly bool SolidRequested = Environment.GetEnvironmentVariable("WYU_SOLID_PROPS") == "1";
    private readonly Dictionary<(PropCellKey Cell, uint Ordinal), ConstructionBox?> _solid = [];
    private VolumePublicationInfo _solidGround;

    /// <summary>Whether trees and rocks stop the player. Off by default until it is accepted in the running game.</summary>
    internal bool Solid { get; init; } = SolidRequested;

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
        return TryStand(lease, ordinal, hash, up, ExpectedElevation(surface), hits, out var kind, out var foot, out var ground) && kind is 1 or 2
            ? SolidBox(kind, hash, up, foot, ground) : null;
    }

    // The box takes the rotation and the offset of the drawn instance, see Place.
    private ConstructionBox SolidBox(int kind, ulong hash, PlanetVector up, PlanetVector foot, PlanetVector ground)
    {
        var (shape, scale, spin) = (kind == 1 ? RockShape : TrunkShape, Size(hash), Spin(hash));
        var axis = up;
        var turn = ReferenceStones.Tilt(Narrow(up)) * spin;
        if (texturedStones && kind == 1)
        {
            (turn, var offset) = ReferenceStones.Rest(Narrow(ground), spin, scale);
            (axis, foot) = (Unit(ground), Add(foot, new(offset.X, offset.Y, offset.Z)));
        }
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
