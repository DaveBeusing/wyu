using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay.Tests;

/// <summary>WP13 portable checks for the shared canonical biome field. Near-field meshes evaluate biomes at the
/// density surface; the orbital globe evaluates them at the converged landform elevation. Both must agree,
/// independent of rebase, camera and evaluation order, which the field cannot observe.</summary>
internal static class ReferenceBiomeSurfaceTests
{
    private static readonly Guid World = new("aa0567e4-de48-416b-a55d-e21caf4fef6a");
    // One 1,024-entry table step of the 32-entry smoothstep transition: 255 * 1.5 / 32, rounded up.
    private const int OneTableStep = 12;

    internal static void NearFieldAndOrbitalSurfacesShareBiomes()
    {
        foreach (var seed in new ulong[] { 42, 20261111 })
        {
            var planet = new ReferencePlanet(World, seed);
            var biomes = new ReferenceBiomes(planet);
            var directions = ControlDirections(biomes);
            int exact = 0, boundary = 0, blended = 0;
            double maximumOffset = 0;
            foreach (var direction in directions)
            {
                var orbital = OrbitalSurface(planet, direction);
                var near = NearSurface(planet, direction, Length(orbital) - ReferencePlanet.RadiusMeters);
                maximumOffset = Math.Max(maximumOffset, Math.Abs(Length(orbital) - Length(near)));
                var a = biomes.Evaluate(orbital);
                var b = biomes.Evaluate(near);
                if (a is { Meadow: > 0 and < 255 } || a is { Steppe: > 0 and < 255 } || a is { Highland: > 0 and < 255 })
                    blended++;
                if (a == b)
                {
                    exact++;
                    continue;
                }
                // A difference is only admissible where the two surface points straddle one table entry boundary.
                boundary++;
                Require(Math.Abs(a.Meadow - b.Meadow) <= OneTableStep && Math.Abs(a.Steppe - b.Steppe) <= OneTableStep &&
                    Math.Abs(a.Highland - b.Highland) <= OneTableStep, $"Seed {seed}: surfaces differed by more than one table step ({a} vs {b}).");
                Require(a.Dominant == b.Dominant || Math.Abs(DominantMargin(a)) <= OneTableStep && Math.Abs(DominantMargin(b)) <= OneTableStep,
                    $"Seed {seed}: dominant biome changed away from a transition ({a} vs {b}).");
                Require(biomes.Color(orbital, 1) != 0 && biomes.Color(near, 1) != 0, "Biome colour was empty.");
            }
            // The orbital globe converges in at most three snapped passes; on steep V1 relief that leaves up to about a metre.
            Require(maximumOffset <= 2, $"Seed {seed}: near and orbital surfaces were {maximumOffset} m apart.");
            Require(blended >= 16, $"Seed {seed}: only {blended} control points inside transitions.");
            Require(boundary * 50 <= directions.Count, $"Seed {seed}: {boundary} of {directions.Count} surfaces disagreed.");
            Console.WriteLine(FormattableString.Invariant(
                $"WP13 seed {seed}: {exact}/{directions.Count} identical near/orbital biomes, {blended} in transitions, max surface offset {maximumOffset:F4} m."));
        }
    }

    internal static void RenderOriginCameraAndOrderCannotChangeBiomes()
    {
        foreach (var seed in new ulong[] { 42, 20261111 })
            RenderOriginCameraAndOrderCannotChangeBiomes(seed);
    }

    private static void RenderOriginCameraAndOrderCannotChangeBiomes(ulong seed)
    {
        var planet = new ReferencePlanet(World, seed);
        var biomes = new ReferenceBiomes(planet);
        var points = ControlDirections(biomes).Select(direction => OrbitalSurface(planet, direction)).ToArray();
        var expected = points.Select(biomes.Evaluate).ToArray();
        // Near meshes rebuild canonical doubles from integer lattice origins, and the biome field only sees those.
        // Round trips through these presentation origins reproduce the canonical point and its biome exactly.
        PlanetVector[] origins = [new(0, 0, 0), new(32, 4064, 16), new(-2048, 3500, 977), new(4096, 0, -4096)];
        foreach (var origin in origins)
            for (var i = 0; i < points.Length; i++)
            {
                var relative = new PlanetVector(points[i].X - origin.X, points[i].Y - origin.Y, points[i].Z - origin.Z);
                var restored = new PlanetVector(relative.X + origin.X, relative.Y + origin.Y, relative.Z + origin.Z);
                Require(biomes.Evaluate(restored) == expected[i], $"Render origin {origin} changed point {i}.");
            }
        // Independent readers, shuffled order and concurrent evaluation share one immutable table.
        var shuffled = Enumerable.Range(0, points.Length).OrderBy(i => (i * 7919) % points.Length).ToArray();
        var concurrent = new ReferenceBiomeBlend[points.Length];
        var other = new ReferenceBiomes(new ReferencePlanet(World, seed));
        Parallel.ForEach(shuffled, i => concurrent[i] = other.Evaluate(points[i]));
        Require(concurrent.SequenceEqual(expected), "Reader, order or concurrency changed biomes.");
    }

    private static List<PlanetVector> ControlDirections(ReferenceBiomes biomes)
    {
        // Every cube face at 17 x 17 (shared seams and corners included), plus a dense ring through both transitions.
        var result = new List<PlanetVector>();
        foreach (var face in Enum.GetValues<PlanetFace>())
            for (var y = 0; y <= 16; y++)
            for (var x = 0; x <= 16; x++)
                result.Add(PlanetCoordinates.Direction(PlanetCoordinates.Sample(new(face, 0, 0, 0), x, y)));
        for (var i = 0; i < 4096; i++)
        {
            var angle = i * Math.Tau / 4096;
            var (sin, cos) = Math.SinCos(angle);
            result.Add(Normalize(new(cos, 0.31 * sin, sin)));
        }
        return result;
    }

    private static PlanetVector OrbitalSurface(ReferencePlanet planet, PlanetVector direction)
    {
        // The converged landform elevation used by the orbital globe samples.
        var descriptor = planet.Descriptor;
        var height = 0d;
        var position = Scale(direction, descriptor.RadiusMeters);
        var vertex = descriptor.SampleAt(position).Vertex;
        for (var pass = 0; pass < 3; pass++)
        {
            var next = planet.Field.SampleLandform(vertex).Elevation / (double)PlanetDensityField.UnitsPerCell * descriptor.CellSizeMeters;
            if (next == height)
                break;
            height = next;
            position = Scale(direction, descriptor.RadiusMeters + height);
            vertex = descriptor.SampleAt(position).Vertex;
        }
        return position;
    }

    private static PlanetVector NearSurface(ReferencePlanet planet, PlanetVector direction, double guess)
    {
        // Zero crossing of the trilinear density, which the near-field mesher interpolates.
        double low = guess - 4, high = guess + 4;
        Require(Density(low) < 0 && Density(high) > 0, "Near-field surface was not bracketed.");
        for (var iteration = 0; iteration < 30; iteration++)
        {
            var middle = (low + high) * 0.5;
            if (Density(middle) < 0) low = middle; else high = middle;
        }
        return Scale(direction, planet.Descriptor.RadiusMeters + (low + high) * 0.5);

        double Density(double height)
        {
            var cell = planet.Descriptor.CellSizeMeters;
            var p = Scale(direction, planet.Descriptor.RadiusMeters + height);
            double x = p.X / cell, y = p.Y / cell, z = p.Z / cell;
            long lx = (long)Math.Floor(x), ly = (long)Math.Floor(y), lz = (long)Math.Floor(z);
            double result = 0;
            for (var dz = 0; dz < 2; dz++)
            for (var dy = 0; dy < 2; dy++)
            for (var dx = 0; dx < 2; dx++)
                result += planet.Field.SampleDensity(new LatticeCoordinate(lx + dx, ly + dy, lz + dz)) *
                    (dx == 0 ? 1 - (x - lx) : x - lx) * (dy == 0 ? 1 - (y - ly) : y - ly) * (dz == 0 ? 1 - (z - lz) : z - lz);
            return result;
        }
    }

    private static int DominantMargin(ReferenceBiomeBlend blend)
    {
        Span<int> weights = [blend.Meadow, blend.Steppe, blend.Highland];
        weights.Sort();
        return weights[2] - weights[1];
    }

    private static double Length(PlanetVector v) => Math.Sqrt(v.X * v.X + v.Y * v.Y + v.Z * v.Z);
    private static PlanetVector Scale(PlanetVector v, double s) => new(v.X * s, v.Y * s, v.Z * s);
    private static PlanetVector Normalize(PlanetVector v) => Scale(v, 1 / Length(v));

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
