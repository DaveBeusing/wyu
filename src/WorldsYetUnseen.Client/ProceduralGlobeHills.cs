using System.Numerics;
using System.Runtime.InteropServices;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

internal static partial class ProceduralGlobe
{
    // The sheet drops a cell when its centre lies out of range. Half the diagonal of its largest cell is 14.2 m.
    internal const double HillsEdgeMeters = 15;
    private const double WindowSpacingMeters = 8;
    // The sheet lies up to 1 m below the landform beside the window. The window surface stays below that.
    private const double WindowDepthMeters = 1.5;
    // Up to this height above and depth below the water the surface stays in place, or the coast moves with the view.
    private const double WindowShoreMeters = 3;

    /// <summary>Replaces the coarse globe around the landing pad by the hills that the ground shows there. Globe cells are
    /// about 100 m wide and miss ridges, which moved the horizon when the view changed. Returns null if the textures do not fit.</summary>
    private static RenderMeshPair? AddHills(GlobeSource globe, PlanetDistantTerrain hills, ReferencePlanet planet,
        ReferenceBiomes? biomes, bool textured, CancellationToken token)
    {
        var descriptor = planet.Descriptor;
        var half = hills.Width * PlanetDescriptor.BrickEdge / 2d;
        var low = hills.Minimum.Vertex(0, 0, 0);
        var up = Unit(new(low.X + half, low.Y + half, low.Z + half));
        // Central projection keeps straight edges straight, so a triangle with three covered corners is covered.
        var coveredCosine = Math.Cos(Math.Atan((hills.RangeMeters - HillsEdgeMeters) / descriptor.RadiusMeters));
        // Ground beyond the sheet was chosen for an eye at the pad. From higher up its gaps would show.
        var triangles = hills.Mesh.Triangles[..hills.SheetTriangles];
        // One mesh cannot hold half a globe and the whole sheet.
        var split = triangles.Length / 2;
        if (Rebuild(globe.Meshes.First, globe.First, triangles[..split], window: true) is not { } first)
            return null;
        token.ThrowIfCancellationRequested();
        return Rebuild(globe.Meshes.Second, globe.Second, triangles[split..], window: false) is { } second ? new(first, second) : null;

        RenderMeshInstance? Rebuild(RenderMeshInstance source, ushort[] globeMaterials, ReadOnlySpan<VolumeTriangle> sheet, bool window)
        {
            var mesh = source.Mesh;
            var positions = new List<Vector3>(mesh.Positions.Length + sheet.Length);
            var colors = new List<uint>(positions.Capacity);
            var indices = new List<uint>(mesh.Indices.Length + 3 * sheet.Length);
            var materials = new List<ushort>(globeMaterials);
            positions.AddRange(mesh.Positions);
            colors.AddRange(mesh.Colors);

            var known = new Dictionary<Vector3, uint>(sheet.Length);
            var origin = hills.Mesh.Origin;
            foreach (ref readonly var triangle in sheet)
            {
                indices.Add(Hill(triangle.A));
                indices.Add(Hill(triangle.B));
                indices.Add(Hill(triangle.C));
            }
            var samples = known.Count;
            if (window)
                samples += AddWindow();
            if (biomes is not null)
                BiomeQueryCounters.Current?.AddGlobe(samples);

            // The marker keeps the last indices of the globe.
            var original = mesh.Indices;
            for (var i = 0; i < original.Length; i += 3)
            {
                if (Covered(mesh.Positions[(int)original[i]]) && Covered(mesh.Positions[(int)original[i + 1]]) &&
                    Covered(mesh.Positions[(int)original[i + 2]]) && !IsMarker(i))
                    continue;
                indices.AddRange(original.Slice(i, 3));
            }
            var result = RenderMesh.Create(CollectionsMarshal.AsSpan(positions), CollectionsMarshal.AsSpan(indices),
                CollectionsMarshal.AsSpan(colors));
            if (textured)
            {
                // The textures repeat every few metres, so the rounded position of a vertex is exact enough for them.
                var canonical = new PlanetVector[positions.Count];
                for (var i = 0; i < canonical.Length; i++)
                    canonical[i] = new(positions[i].X, positions[i].Y, positions[i].Z);
                if (!D3D12Renderer.TryBuildOrbitalTerrainMesh(result, canonical, CollectionsMarshal.AsSpan(materials), out var mapped))
                    return null;
                result = mapped;
            }
            return new(result, source.Translation);

            bool IsMarker(int index) => !window && index >= mesh.Indices.Length - 6;

            uint Hill(in VolumeVertex vertex)
            {
                ref var index = ref CollectionsMarshal.GetValueRefOrAddDefault(known, vertex.Position, out var exists);
                if (!exists)
                    index = Add(new((origin.X + (double)vertex.Position.X) * descriptor.CellSizeMeters,
                        (origin.Y + (double)vertex.Position.Y) * descriptor.CellSizeMeters,
                        (origin.Z + (double)vertex.Position.Z) * descriptor.CellSizeMeters), vertex.Normal, vertex.Material);
                return index;
            }

            uint Add(PlanetVector position, Vector3 normal, ushort surface)
            {
                positions.Add(Float(position));
                // The same rock on the same slopes as on the ground.
                colors.Add(biomes?.Color(position, normal, surface) ?? SurfaceColor(position, surface, null));
                if (textured)
                    materials.Add(surface);
                return (uint)positions.Count - 1;
            }

            // The sheet leaves out the terrain window, which only the ground draws in detail.
            int AddWindow()
            {
                var axis = Math.Abs(up.Y) < 0.9 ? new PlanetVector(0, 1, 0) : new PlanetVector(1, 0, 0);
                var east = Unit(Cross(axis, up));
                var north = Cross(up, east);
                var lines = 2 * (int)Math.Ceiling(half * descriptor.CellSizeMeters * Math.Sqrt(3) / WindowSpacingMeters) + 1;
                var start = (uint)positions.Count;
                var samples = new GlobeSample[lines * lines];
                for (var index = 0; index < samples.Length; index++)
                {
                    var direction = Unit(Add3(Scale(up, descriptor.RadiusMeters),
                        Scale(east, (index % lines - lines / 2) * WindowSpacingMeters), Scale(north, (index / lines - lines / 2) * WindowSpacingMeters)));
                    samples[index] = Sample(descriptor, planet.Field.SampleLandform, planet.Field.SampleMaterial, direction, biomes,
                        planet.HasSea ? 0 : WindowSpacingMeters);
                }
                for (var index = 0; index < samples.Length; index++)
                {
                    var (position, material, color) = samples[index];
                    var depth = WindowDepthMeters;
                    if (planet.WaterLevel(position) is { } water)
                    {
                        depth = Math.Clamp(Math.Abs(Length(position) - descriptor.RadiusMeters - water) - WindowShoreMeters, 0, depth);
                        // The patches on a shore are wider than these cells, so they show as on the ground.
                        color = biomes?.Color(position, Normal(index), material) ?? color;
                    }
                    positions.Add(Float(Subtract(position, Scale(Unit(position), depth))));
                    colors.Add(color);
                    if (textured)
                        materials.Add(material);
                }
                for (var row = 0u; row + 1 < lines; row++)
                for (var column = 0u; column + 1 < lines; column++)
                {
                    var a = start + row * (uint)lines + column;
                    var c = a + (uint)lines;
                    indices.AddRange([a, a + 1, c + 1, a, c + 1, c]);
                }
                return lines * lines;

                Vector3 Normal(int index)
                {
                    var (column, row) = (index % lines, index / lines);
                    return Vector3.Normalize(Float(Cross(
                        Subtract(samples[row * lines + Math.Min(column + 1, lines - 1)].Position, samples[row * lines + Math.Max(column - 1, 0)].Position),
                        Subtract(samples[Math.Min(row + 1, lines - 1) * lines + column].Position, samples[Math.Max(row - 1, 0) * lines + column].Position))));
                }
            }
        }

        bool Covered(Vector3 position)
        {
            var point = new PlanetVector(position.X, position.Y, position.Z);
            return Dot(up, point) >= coveredCosine * Length(point);
        }

        static PlanetVector Add3(PlanetVector a, PlanetVector b, PlanetVector c) => FlightVector.Add(a, FlightVector.Add(b, c));
        static PlanetVector Cross(PlanetVector a, PlanetVector b) =>
            new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
    }

    private static uint SurfaceColor(PlanetVector position, ushort material, ReferenceBiomes? biomes) =>
        biomes?.GlobeColor(position, material) ?? (CavePlanet.SupportsMaterial(material) ? CavePlanet.GlobeColor(material) : material == (ushort)ReferenceTerrainMaterial.Basalt ? 0xff6f806au : 0xff76a3c4u);
}
