using System.Diagnostics;
using System.Numerics;
using Groundwork.Rendering;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

/// <summary>Compares the canopy of a forest with the trees that it stands for, both seen from the air. No renderer.</summary>
internal static class ForestCanopyProof
{
    // A model has exact values. A forest is a sample of its groups, so chance stays in it.
    internal const double ForestLimit = .07, CrownLimit = .01;

    internal static int Run()
    {
        foreach (var kind in new[] { ReferencePlant.Tree, ReferencePlant.Broadleaf, ReferencePlant.Acacia, ReferencePlant.Palm })
        {
            var crown = ReferenceCanopy.Describe(kind);
            var (area, color, _) = Draw(ReferenceCanopy.Sight);
            var (top, _, height) = Draw(0);
            var text = FormattableString.Invariant($"{kind}: {area:F2} m² in flight, color {color.X:F4} {color.Y:F4} {color.Z:F4}, {top:F2} m² from above, height {height:F2} m");
            Console.WriteLine(text);
            Check(Near(crown.Area, area, CrownLimit) && Near(crown.Color.X, color.X, CrownLimit) && Near(crown.Color.Y, color.Y, CrownLimit) &&
                Near(crown.Color.Z, color.Z, CrownLimit) && Near(crown.Top, top, CrownLimit) && Near(crown.Height, height, CrownLimit), $"The model changed, so its crown needs new values: {text}");

            (double Area, Vector3 Color, double Height) Draw(float sight)
            {
                const double edge = 32;
                const int turns = 12;
                var (area, color, height) = (0d, Vector3.Zero, 0d);
                for (var turn = 0; turn < turns; turn++)
                {
                    var map = new Map(edge, .05, sight);
                    map.Draw(Mesh(kind), Vector2.Zero, 1, turn * MathF.Tau / turns, Tint(kind));
                    var mean = map.Mean();
                    area += mean.Cover;
                    color += (float)mean.Cover * mean.Color;
                    height += mean.Cover * mean.Height;
                }
                return (area * edge * edge / turns, color / (float)area, height / area);
            }
        }
        var planet = new ReferencePlanet(Guid.NewGuid(), 42, ReferenceWorld.SummitSea);
        new ReferenceProps(planet, distant: true, plants: true).VerifyCanopy();
        VerifyDistantGround(planet);
        VerifyDistantGround(new(Guid.NewGuid(), 42, ReferenceWorld.AlpineSummitSea));
        Console.WriteLine("PASS: the canopy of a forest has the cover, height and color of its trees.");
        return 0;
    }

    // The ground around windows in forests, as the game builds it.
    private static void VerifyDistantGround(ReferencePlanet planet)
    {
        var biomes = new ReferenceBiomes(planet);
        var radius = planet.Descriptor.RadiusMeters;
        var random = new Random(3);
        PlanetHorizon? horizon = null;
        var (windows, higher, build, dress, near) = (0, 0, 0d, 0d, 0d);
        while (windows < 6)
        {
            var up = Unit(new(random.NextDouble() - .5, random.NextDouble() - .5, random.NextDouble() - .5));
            var foot = Scale(up, radius + planet.DistantHeight(Scale(up, radius)));
            if (Length(foot) < radius + 5 || ReferencePlants.TreeShare(planet.Climate!.Evaluate(foot).Weights) < .9)
                continue;
            var aside = Math.Abs(up.X) < .8 ? new PlanetVector(1, 0, 0) : new PlanetVector(0, 1, 0);
            var selection = VolumeStreamingSelection.Select(planet.Descriptor, foot, Unit(Subtract(aside, Scale(up, Dot(aside, up)))));
            var started = Stopwatch.GetTimestamp();
            var ground = VolumeExploration.BuildDistantTerrain(planet, planet.Field, ref horizon, selection, VolumeExploration.FlightDistantTerrainRange(planet), default);
            var built = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            started = Stopwatch.GetTimestamp();
            var drawn = VolumeExploration.WithForests(ground, biomes, null, default);
            var dressed = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            var bare = ground.Mesh.Triangles;
            var wooded = drawn.Mesh.Triangles;
            Check(bare.Length == wooded.Length, "A forest changes the triangles of the ground.");
            // The renderer colors each corner of each triangle if the ground has no colors.
            started = Stopwatch.GetTimestamp();
            var sum = 0u;
            foreach (ref readonly var triangle in bare)
                sum += Color(triangle.A) + Color(triangle.B) + Color(triangle.C);
            var colored = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            for (var index = 0; index < bare.Length; index++)
            {
                var rise = Length(Place(drawn, wooded[index].A)) - Length(Place(ground, bare[index].A));
                Check(rise is > -.01 and < 8, $"Forest ground rises by {rise} m.");
                higher += rise > .3 ? 1 : 0;
            }
            // The first window also prepares the tables.
            if (windows++ > 0)
                (build, dress, near) = (build + built / 5, dress + dressed / 5, near + colored / 5);
            GC.KeepAlive(sum);

            uint Color(in VolumeVertex vertex) => biomes.Color(Place(ground, vertex), vertex.Normal, vertex.Material);
        }
        Check(higher > 1000, "Forests do not rise behind the single trees.");
        Console.WriteLine($"Distant ground of {windows} forests of {planet.World}: {build:F0} ms, its forests {dress:F0} ms on {Environment.ProcessorCount} threads. " +
            $"They replace {near:F0} ms on the thread of the renderer.");

        static PlanetVector Place(PlanetDistantTerrain ground, in VolumeVertex vertex)
        {
            var origin = ground.Mesh.Origin;
            return new(origin.X + vertex.Position.X, origin.Y + vertex.Position.Y, origin.Z + vertex.Position.Z);
        }
    }

    internal static bool Near(double expected, double actual, double limit) => Math.Abs(expected - actual) <= limit * Math.Abs(actual);

    internal static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    internal static RenderMesh Mesh(ReferencePlant kind) => kind switch
    {
        ReferencePlant.Tree => ReferenceFoliage.Tree(0), ReferencePlant.Broadleaf => ReferenceFoliage.Broadleaf(0),
        ReferencePlant.Acacia => ReferenceFoliage.Acacia(0), _ => ReferenceFoliage.Palm(0),
    };

    internal static Vector3 Unpack(uint color) => new Vector3(color & 255, color >> 8 & 255, color >> 16 & 255) / 255;

    private static Vector3 Tint(ReferencePlant kind)
    {
        var sum = Vector3.Zero;
        for (var i = 0; i < 65536; i++)
            sum += Unpack(ReferenceFoliage.Tint((int)kind, (ulong)i << 32));
        return sum / 65536;
    }

    /// <summary>What an eye far above sees: the highest surface at each point.</summary>
    internal sealed class Map(double edge, double step, float sight = 0)
    {
        private readonly int _size = (int)(edge / step);
        private readonly float[] _height = new float[(int)(edge / step) * (int)(edge / step)];
        private readonly Vector3[] _color = new Vector3[(int)(edge / step) * (int)(edge / step)];

        internal void Draw(RenderMesh mesh, Vector2 foot, float scale, float spin, Vector3 tint)
        {
            var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, spin);
            var points = new Vector3[mesh.Positions.Length];
            for (var i = 0; i < points.Length; i++)
            {
                var p = Vector3.Transform(mesh.Positions[i] * scale, turn);
                // Ground that a part hides from an eye far away on one side lies behind it.
                points[i] = new((float)((p.X + sight * p.Y + foot.X + edge / 2) / step), p.Y, (float)((p.Z + foot.Y + edge / 2) / step));
            }
            for (var i = 0; i < mesh.Indices.Length; i += 3)
            {
                var (ia, ib, ic) = ((int)mesh.Indices[i], (int)mesh.Indices[i + 1], (int)mesh.Indices[i + 2]);
                var (a, b, c) = (points[ia], points[ib], points[ic]);
                var area = (b.X - a.X) * (c.Z - a.Z) - (c.X - a.X) * (b.Z - a.Z);
                if (MathF.Abs(area) < 1e-6f) continue;
                var (ca, cb, cc) = (Unpack(mesh.Colors[ia]) * tint, Unpack(mesh.Colors[ib]) * tint, Unpack(mesh.Colors[ic]) * tint);
                for (var z = Math.Max(0, (int)MathF.Ceiling(MathF.Min(a.Z, MathF.Min(b.Z, c.Z)) - .5f)); z < Math.Min(_size, MathF.Max(a.Z, MathF.Max(b.Z, c.Z)) - .5f); z++)
                for (var x = Math.Max(0, (int)MathF.Ceiling(MathF.Min(a.X, MathF.Min(b.X, c.X)) - .5f)); x < Math.Min(_size, MathF.Max(a.X, MathF.Max(b.X, c.X)) - .5f); x++)
                {
                    var (px, pz) = (x + .5f, z + .5f);
                    var wb = ((px - a.X) * (c.Z - a.Z) - (c.X - a.X) * (pz - a.Z)) / area;
                    var wc = ((b.X - a.X) * (pz - a.Z) - (px - a.X) * (b.Z - a.Z)) / area;
                    var wa = 1 - wb - wc;
                    if (wa < 0 || wb < 0 || wc < 0) continue;
                    var height = wa * a.Y + wb * b.Y + wc * c.Y;
                    if (height <= _height[z * _size + x]) continue;
                    (_height[z * _size + x], _color[z * _size + x]) = (height, wa * ca + wb * cb + wc * cc);
                }
            }
        }

        internal (double Cover, Vector3 Color, double Height) Mean()
        {
            var (count, color, height) = (0, Vector3.Zero, 0d);
            for (var i = 0; i < _height.Length; i++)
                if (_height[i] > 0)
                    (count, color, height) = (count + 1, color + _color[i], height + _height[i]);
            return count == 0 ? default : (count / (double)_height.Length, color / count, height / count);
        }
    }
}

internal sealed partial class ReferenceProps
{
    /// <summary>Draws all trees of some forests and compares them with the canopy of the same ground.</summary>
    internal void VerifyCanopy()
    {
        const int cells = 22, patches = 360;
        const double edge = 80, height = 20;
        var random = new Random(3);
        var radius = planet.Descriptor.RadiusMeters;
        var climate = planet.Climate!;
        var meshes = new Dictionary<ReferencePlant, Groundwork.Rendering.RenderMesh>();
        var sums = new Dictionary<ClimateZone, (int Count, double[] Trees, double[] Places)>();
        // Size of the trees that the hills leave out at a distance, and what the canopy holds instead.
        double[] rings = [113, 150, 180, 220, 300, 380, 420];
        var (all, gone, held) = (0d, new double[rings.Length], new double[rings.Length]);
        for (var patch = 0; patch < patches; patch++)
        {
            var middle = Scale(Unit(new(random.NextDouble() - .5, random.NextDouble() - .5, random.NextDouble() - .5)), radius);
            var sample = climate.Evaluate(Scale(Unit(middle), radius + height));
            var trees = ReferencePlants.TreeShare(sample.Weights);
            if (trees < .02)
                continue;
            var face = Face(middle);
            var (_, u, v) = (face / 2) switch { 0 => (middle.X, middle.Y, middle.Z), 1 => (middle.Y, middle.X, middle.Z), _ => (middle.Z, middle.X, middle.Y) };
            var (x0, y0) = ((long)Math.Floor(u / CellSize) - cells / 2, (long)Math.Floor(v / CellSize) - cells / 2);
            var up0 = Unit(middle);
            var east = Unit(Cross(Math.Abs(up0.X) < .7 ? new(1, 0, 0) : new(0, 1, 0), up0));
            var north = Cross(up0, east);
            var maps = new ForestCanopyProof.Map[] { new(edge, .2, ReferenceCanopy.Sight), new(edge, .2) };
            for (var cell = 0; cell < cells * cells; cell++)
            {
                var key = new Groundwork.Rendering.PropCellKey(x0 + cell % cells, y0 + cell / cells, face);
                for (uint ordinal = 0; ordinal < Candidates; ordinal++)
                {
                    if (!TryCandidate(key, ordinal, out var hash, out var surface))
                        continue;
                    var up = Unit(surface);
                    var kind = ReferencePlants.Choose(climate.Evaluate(Scale(up, radius + height)), _groves, up, height, ordinal, hash, out var size);
                    if (!ReferencePlants.IsTree(kind))
                        continue;
                    var (weight, local) = (size * size, climate.Evaluate(Scale(up, radius + height)).Weights);
                    var (allowed, density) = (ReferencePlants.TreeShare(local), _groves.Density(up, ReferencePlants.TreeShare(local)));
                    all += weight;
                    for (var ring = 0; ring < rings.Length; ring++)
                    {
                        var distance = rings[ring];
                        gone[ring] += distance > (ordinal < 5 ? DistantFilledRangeMeters : DistantTreeRangeMeters) ||
                            Rank(hash) * distance * distance > DistantFullDensityMeters * DistantFullDensityMeters ? weight : 0;
                        held[ring] += weight * ReferenceCanopy.Missing(allowed, density, distance);
                    }
                    if (!meshes.TryGetValue(kind, out var mesh))
                        meshes.Add(kind, mesh = ForestCanopyProof.Mesh(kind));
                    foreach (var map in maps)
                        map.Draw(mesh, new((float)Dot(surface, east), (float)Dot(surface, north)), size, (float)((hash >> 16 & 255) * (Math.Tau / 256)),
                        ForestCanopyProof.Unpack(ReferenceFoliage.Tint((int)kind, hash)));
                }
            }
            if (!sums.TryGetValue(sample.Dominant, out var sum))
                sum = (0, new double[5], new double[5]);
            var (seen, above) = (maps[0].Mean(), maps[1].Mean());
            Sum(sum.Trees, new(seen.Cover, seen.Color, above.Cover * above.Height), 1);
            const int steps = 20;
            for (var place = 0; place < steps * steps; place++)
            {
                var up = Unit(Add(middle, Add(Scale(east, ((place % steps + .5) / steps - .5) * edge), Scale(north, ((place / steps + .5) / steps - .5) * edge))));
                var own = climate.Evaluate(Scale(up, radius + height));
                var share = ReferencePlants.TreeShare(own.Weights);
                Sum(sum.Places, ReferenceCanopy.At(own.Weights, share, _groves, up, height, 1), 1d / (steps * steps));
            }
            sums[sample.Dominant] = sum with { Count = sum.Count + 1 };
        }
        for (var ring = 0; ring < rings.Length; ring++)
        {
            Console.WriteLine(FormattableString.Invariant($"{rings[ring]} m: {gone[ring] / all:F3} of the trees are missing, the canopy holds {held[ring] / all:F3}"));
            ForestCanopyProof.Check(Math.Abs(gone[ring] - held[ring]) < .02 * all, $"The canopy does not stand for the trees that are missing at {rings[ring]} m.");
        }
        var checkedZones = 0;
        foreach (var (zone, sum) in sums.OrderBy(pair => pair.Key))
        {
            var (drawn, expected) = (sum.Trees, sum.Places);
            Console.WriteLine(Describe("trees ", drawn));
            Console.WriteLine(Describe("canopy", expected));
            // A few single trees have no mean.
            if (sum.Count < 15 || drawn[0] < .05 * sum.Count)
                continue;
            checkedZones++;
            for (var part = 0; part < drawn.Length; part++)
                ForestCanopyProof.Check(ForestCanopyProof.Near(expected[part] / (part > 1 ? expected[0] : 1), drawn[part] / (part > 1 ? drawn[0] : 1), ForestCanopyProof.ForestLimit),
                    $"The canopy of {zone} differs from its trees.");

            string Describe(string name, double[] v) => FormattableString.Invariant(
                $"{zone,-15} {sum.Count,3} {name} cover {v[0] / sum.Count:F3} rise {v[1] / sum.Count:F3} color {v[2] / v[0]:F4} {v[3] / v[0]:F4} {v[4] / v[0]:F4}");
        }
        ForestCanopyProof.Check(checkedZones >= 4, "Too few forests were found.");

        static PlanetVector Cross(PlanetVector a, PlanetVector b) => new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

        static void Sum(double[] sum, in ForestCanopy part, double weight)
        {
            sum[1] += weight * part.Rise;
            weight *= part.Cover;
            sum[0] += weight;
            sum[2] += weight * part.Color.X;
            sum[3] += weight * part.Color.Y;
            sum[4] += weight * part.Color.Z;
        }
    }
}
