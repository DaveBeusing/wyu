using System.Collections.Immutable;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay;

/// <summary>Spreads the parts of a crash over the ground. Heavy parts stay at the crater, light ones fly farther ahead, and some were
/// lost on the trail. Every part lies in the ground with its lower side, large ones up to their middle.</summary>
public static class WreckPlanner
{
    /// <summary>A saved world names parts by their place in the plan. Any other crash, crater or plan for the
    /// same world needs a new version.</summary>
    public const byte Version = 1;
    /// <summary>More than any wreck has.</summary>
    public const int MaximumParts = 72;
    private const int Attempts = 24;
    // A part keeps this distance from the next.
    private const double Gap = .1;

    /// <summary>The plan of a crash. Parts that find no place are left out.</summary>
    /// <param name="ground">Height of the ground with its crater, in metres above the origin of the site. X and Z are along its frame.</param>
    /// <param name="heading">Direction of the flight in the same frame, of length 1.</param>
    /// <param name="trees">How many trees the impact knocked over.</param>
    public static OutpostPlan Create(in WreckCrash crash, Func<double, double, double> ground, (double X, double Z) heading, int trees)
    {
        ArgumentNullException.ThrowIfNull(ground);
        var field = new Field(crash, ground, heading);
        if (crash.IsCapsule)
        {
            field.Put(OutpostPartKind.Capsule, () => (field.Near(.12), field.Near(.12)), lean: .45, buried: (.25, .42));
            field.Scatter(OutpostPartKind.HullPanel, 5, 4, weight: .55);
            field.Scatter(OutpostPartKind.HullPlate, 2, 2, weight: .7);
            field.Scatter(OutpostPartKind.Rib, 1, 2, weight: .6);
            field.Scatter(OutpostPartKind.Crate, 1, 2, weight: .5);
        }
        else
        {
            field.Put(OutpostPartKind.Section, () => (field.Near(.25), field.Near(.25)), lean: .4, buried: (.38, .55));
            field.Scatter(OutpostPartKind.Section, 0, 2, weight: .25);
            field.Scatter(OutpostPartKind.Engine, 1, 2, weight: .35);
            field.Scatter(OutpostPartKind.Tank, 1, 3, weight: .6);
            field.Scatter(OutpostPartKind.HullPanel, 10, 9, weight: .9);
            field.Scatter(OutpostPartKind.HullPlate, 5, 6, weight: 1);
            field.Scatter(OutpostPartKind.Rib, 4, 5, weight: .8);
            field.Scatter(OutpostPartKind.Crate, 1, 4, weight: .6);
        }
        field.Fell(trees);
        return new(crash.Seed, 0, field.Parts, [], []);
    }

    private sealed class Field(WreckCrash crash, Func<double, double, double> ground, (double X, double Z) heading)
    {
        private OutpostRandom _random = new(crash.Seed);
        private readonly ImmutableArray<OutpostPart>.Builder _parts = ImmutableArray.CreateBuilder<OutpostPart>();
        private readonly List<ConstructionBox> _boxes = [];
        private static readonly ConstructionFrame Flat = new(default, new(1, 0, 0), new(0, 1, 0), new(0, 0, 1));

        internal ImmutableArray<OutpostPart> Parts => _parts.ToImmutable();

        private double Share() => (_random.Next() >> 11) * (1d / (1UL << 53));

        /// <summary>Metres around the impact, as a part of the radius of the crater.</summary>
        internal double Near(double share) => (2 * Share() - 1) * share * crash.Radius;

        /// <summary>Loose parts. Seven of eight flew ahead in a cone, the others fell on the trail.</summary>
        /// <param name="weight">How far a part flies. 1 is the lightest.</param>
        internal void Scatter(OutpostPartKind kind, int least, int more, double weight)
        {
            for (var count = least + _random.Next(more + 1); count > 0; count--)
                Put(kind, () =>
                {
                    if (_random.Next(8) == 0)
                        return (-crash.Trail * (.2 + .8 * Share()), 9 * (Share() - .5));
                    // Most come down early.
                    var far = Share();
                    var along = crash.Radius * .35 + (14 + 62 * crash.Speed) * weight * far * far;
                    return (along, along * .75 * (Share() + Share() - 1) + Near(.3));
                }, lean: kind == OutpostPartKind.Section ? .5 : .55, buried: kind == OutpostPartKind.Section ? (.35, .55) : (.12, .5));
        }

        /// <summary>Trees around the crater that lie away from it.</summary>
        internal void Fell(int trees)
        {
            for (; trees > 0; trees--)
            {
                var turn = (Share() - .5) * 1.5 * Math.PI;
                var away = crash.Radius * (1.25 + .8 * Share());
                var (sine, cosine) = Math.SinCos(turn);
                Put(OutpostPartKind.Trunk, () => (cosine * away, sine * away), lean: .05, buried: (.15, .45), turn + (Share() - .5) * .5);
            }
        }

        /// <param name="place">Metres along the flight and to its side. Every attempt asks for another.</param>
        /// <param name="lean">Largest angle against the ground.</param>
        /// <param name="turn">Direction of the part against the flight, or any.</param>
        internal void Put(OutpostPartKind kind, Func<(double Along, double Aside)> place, double lean, (double Least, double Most) buried, double? turn = null)
        {
            var (sizeX, sizeY, sizeZ) = OutpostPart.Size(kind);
            const double half = ConstructionGridBounds.CellMeters / 2;
            var extent = new PlanetVector(sizeX * half, sizeY * half, sizeZ * half);
            for (var attempt = 0; attempt < Attempts; attempt++)
            {
                var (along, aside) = place();
                var (x, z) = (heading.X * along - heading.Z * aside, heading.Z * along + heading.X * aside);
                var height = ground(x, z);
                var up = ConstructionMath.Normalize(new((ground(x - 1, z) - ground(x + 1, z)) / 2, 1, (ground(x, z - 1) - ground(x, z + 1)) / 2));
                // Lean to any side.
                var (angle, side) = (lean * Share(), Share() * Math.Tau);
                up = ConstructionMath.Normalize(new(up.X + Math.Sin(angle) * Math.Cos(side), up.Y, up.Z + Math.Sin(angle) * Math.Sin(side)));
                var direction = turn ?? Share() * Math.Tau;
                var (sine, cosine) = Math.SinCos(direction);
                var ahead = new PlanetVector(heading.X * cosine - heading.Z * sine, 0, heading.Z * cosine + heading.X * sine);
                ahead = ConstructionMath.Normalize(ConstructionMath.Subtract(ahead, ConstructionMath.Scale(up, ConstructionMath.Dot(ahead, up))));
                var across = ConstructionMath.Cross(ahead, up);
                var reach = Math.Abs(ahead.Y) * extent.X + Math.Abs(up.Y) * extent.Y + Math.Abs(across.Y) * extent.Z;
                var deep = buried.Least + (buried.Most - buried.Least) * Share();
                var pose = new PartPose(x, height + reach * (1 - 2 * deep), z, ahead, up);
                var box = pose.Box(Flat, extent);
                if (!Rests(box) || _boxes.Exists(other => other.Intersects(box with { HalfExtent = new(extent.X + Gap, extent.Y + Gap, extent.Z + Gap) })))
                    continue;
                _boxes.Add(box);
                _parts.Add(new(kind, 0, 0, 0, 0) { Pose = pose });
                return;
            }
        }

        // One corner is in the ground and another one shows.
        private bool Rests(ConstructionBox box)
        {
            var (low, high) = (double.MaxValue, double.MinValue);
            for (var corner = 0; corner < 8; corner++)
            {
                var point = Corner(box, corner);
                var above = point.Y - ground(point.X, point.Z);
                (low, high) = (Math.Min(low, above), Math.Max(high, above));
            }
            return low < -.05 && high > .08;
        }
    }

    private static PlanetVector Corner(ConstructionBox box, int corner)
    {
        var (x, y, z) = ((corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1);
        var place = box.Center;
        foreach (var (axis, way) in (ReadOnlySpan<(PlanetVector, double)>)[(box.XAxis, x * box.HalfExtent.X), (box.YAxis, y * box.HalfExtent.Y), (box.ZAxis, z * box.HalfExtent.Z)])
            place = new(place.X + axis.X * way, place.Y + axis.Y * way, place.Z + axis.Z * way);
        return place;
    }
}
