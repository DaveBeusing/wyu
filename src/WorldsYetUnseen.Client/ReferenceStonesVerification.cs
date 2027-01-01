using System.Numerics;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

/// <summary>CPU checks of the stone meshes, their shading and their placement. No renderer.</summary>
internal static class ReferenceStonesVerification
{
    internal static void Run()
    {
        for (var lod = 0; lod < 2; lod++)
        {
            var source = ReferenceStones.ScreeMesh(lod);
            var mapped = ReferenceStones.Scree(lod);
            var attributes = mapped.Attributes ?? throw new InvalidOperationException("Scree attributes are absent.");
            var limit = lod == 0 ? ReferenceStones.NearTriangles : ReferenceStones.FarTriangles;
            Require(source.Indices.Length == limit * 3 && mapped.Mesh.Indices.Length == source.Indices.Length &&
                mapped.Mesh.Colors.Length == mapped.Mesh.Positions.Length, "Scree changed its triangle count or lost its shades.");
            Require(mapped.GeometrySha256 == ReferenceStones.Scree(lod).GeometrySha256, "Scree is not deterministic.");
            var volume = 0f;
            for (var first = 0; first < source.Indices.Length; first += 3)
            {
                var a = source.Positions[(int)source.Indices[first]];
                var b = source.Positions[(int)source.Indices[first + 1]];
                var c = source.Positions[(int)source.Indices[first + 2]];
                volume += Vector3.Dot(a, Vector3.Cross(b, c)) / 6;
            }
            Require(volume > 0, "Scree triangles do not face outward.");
            Require(mapped.Mesh.Positions.ToArray().Min(point => point.Y) < 0, "Scree does not reach into the ground.");
            VerifyShading(mapped.Mesh, attributes.Normals);
        }
        for (var lod = 0; lod < 2; lod++)
            VerifyShading(PropUvMaterials.Boulder(lod).Mesh, PropUvMaterials.Boulder(lod).Attributes!.Normals);

        // A right-angled edge must stay hard, a shallow one must be shared by both faces.
        Require(EdgeNormal(MathF.PI / 2) == Vector3.UnitY, "Stone shading rounded a right-angled edge.");
        var shallow = EdgeNormal(MathF.PI / 9);
        Require(shallow != Vector3.UnitY && MathF.Abs(shallow.Length() - 1) < 1e-5f, "Stone shading kept a facet on a shallow edge.");

        foreach (var up in new[] { Vector3.UnitY, -Vector3.UnitY, Vector3.UnitX, Vector3.Normalize(new(1, 2, -3)) })
        {
            var spin = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 1.3f);
            var (rotation, offset) = ReferenceStones.Rest(up, spin, 1.2f);
            Require(Vector3.Distance(Vector3.Transform(Vector3.UnitY, rotation), up) < 1e-5f && Vector3.Dot(offset, up) < 0,
                "A stone does not lie on the ground plane.");
        }
        for (ulong hash = 0; hash < 1UL << 48; hash += 0x0011_1f35_7531UL)
        {
            var tint = ReferenceStones.Tint(hash);
            Require(tint >> 24 == 255 && (tint & 255) is >= 180 and <= 255 && (tint >> 8 & 255) is >= 200 and <= 242 &&
                (tint >> 16 & 255) is >= 180 and <= 255, "A stone tint leaves its narrow range.");
        }
        var planet = new ReferencePlanet(Guid.Parse("375652e9-4c73-4cda-9cab-e0174766ee62"), 42);
        var green = new ReferencePlanet(Guid.Parse("375652e9-4c73-4cda-9cab-e0174766ee62"), 42, ReferenceWorld.SummitSea);
        foreach (var (world, models) in new[] { (planet, 4), (green, (int)ReferencePlant.None) })
            foreach (var distant in new[] { false, true })
            {
                var ordinary = new ReferenceProps(world, texturedStones: true, distant: distant).RenderAssets;
                var casting = new ReferenceProps(world, texturedStones: true, distant: distant, shadows: true).RenderAssets;
                Require(ordinary.Length == models && casting.Length == models, "The shadow setting must keep the models of a world.");
                for (var model = 0; model < models; model++)
                    Require(!ordinary[model].CastsShadow && casting[model] == ordinary[model] with { CastsShadow = model != 0 },
                        "The shadow setting must mark all props but grass and change nothing else.");
                var soft = new ReferenceProps(world, texturedStones: true, distant: distant, shadows: true) { BlendsModels = true, Fade = ReferenceProps.GameFade };
                for (var model = 0; model < models; model++)
                    Require(soft.RenderAssets[model] == casting[model] with { BlendsMeshes = model != 0 }, "The soft detail setting must mark all props but grass and change nothing else.");
                // The game draws them on one stream with the building blocks. Without soft appearance there is nothing to blend.
                _ = new ConstructionVisuals().CreateStream(soft);
                var hard = new ReferenceProps(world, texturedStones: true, distant: distant, shadows: true) { BlendsModels = true };
                Require(hard.RenderAssets.SequenceEqual(casting), "Props that appear at once must not blend.");
                _ = new ConstructionVisuals().CreateStream(hard);
            }
        Console.WriteLine("PASS: textured stones: outward scree at both LODs, smooth and hard edges, ground alignment, tint range and shadow casters.");
    }

    /// <summary>The textured world may change how a stone looks and lies, never which prop stands where.</summary>
    internal static void VerifyPlacement(Dictionary<PropCellKey, byte[]> original, Dictionary<PropCellKey, byte[]> textured)
    {
        var before = ReferenceProps.Read(original.Values).ToDictionary(prop => prop.Id);
        var after = ReferenceProps.Read(textured.Values).ToArray();
        Require(before.Count > 0 && before.Count == after.Length, "Textured stones changed the number of props.");
        var stones = 0;
        foreach (var prop in after)
        {
            Require(before.TryGetValue(prop.Id, out var old) && old.Model == prop.Model && old.Placement.Scale == prop.Placement.Scale,
                "Textured stones changed a prop identity, model or scale.");
            if (prop.Model is not (1 or 3))
            {
                Require(old == prop, "Textured stones changed another prop.");
                continue;
            }
            stones++;
            Require(FlightVector.Length(FlightVector.Subtract(old.Position, prop.Position)) < 0.07, "A stone moved away from its place.");
            var up = FlightVector.Unit(prop.Position);
            var tilt = Vector3.Dot(Vector3.Transform(Vector3.UnitY, prop.Placement.Orientation),
                new((float)up.X, (float)up.Y, (float)up.Z));
            Require(tilt > 0.74f, "A stone is steeper than the ground the sampler accepts.");
        }
        Require(stones > 0, "The reference sampler placed no stones.");
        Console.WriteLine($"PASS: textured stones keep {after.Length} prop IDs, models and scales; {stones} stones " +
            $"({after.Count(prop => prop.Model == 1)} rocks, {after.Count(prop => prop.Model == 3)} scree) lie on the ground plane.");
    }

    private static void VerifyShading(RenderMesh mesh, ReadOnlySpan<Vector3> normals)
    {
        var smooth = 0;
        for (var corner = 0; corner < normals.Length; corner++)
        {
            var first = corner / 3 * 3;
            var face = Vector3.Normalize(Vector3.Cross(mesh.Positions[first + 1] - mesh.Positions[first],
                mesh.Positions[first + 2] - mesh.Positions[first]));
            var aligned = Vector3.Dot(face, normals[corner]);
            Require(aligned > 0.5f, "A stone normal points away from its triangle.");
            if (aligned < 0.9999f) smooth++;
        }
        Require(smooth > normals.Length / 2, "Stones still show a flat normal on most corners.");
    }

    private static Vector3 EdgeNormal(float angle)
    {
        var (sin, cos) = MathF.SinCos(angle);
        // Two triangles share the edge along Z. The first lies flat, the second falls away by the angle.
        var mesh = RenderMesh.Create([Vector3.Zero, new(-1, 0, 0), new(0, 0, 1), new(cos, -sin, 0)], [0, 1, 2, 0, 2, 3]);
        return PropUvMaterials.Generate(new(mesh, new(Vector3.One, 0, .8f, 1, Vector3.Zero, 1), new('0', 64)), 2).Attributes!.Normals[0];
    }

    private static void Require(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
}

internal sealed partial class ReferenceProps
{
    internal static ReferenceProps ForTexturedStonesProof(ReferencePlanet planet)
    {
        var props = new ReferenceProps(planet, texturedStones: true) { EnableQualificationReceipts = true };
        props.UseAttachedStream(new D3D12PropCells(new(CellCount, CellCount, CellCount * Candidates, CellCount * Candidates, 8),
            Candidates, planet.Descriptor.Seed, Recipe, props._assets));
        return props;
    }
}
