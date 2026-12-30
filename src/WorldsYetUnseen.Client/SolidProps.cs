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
