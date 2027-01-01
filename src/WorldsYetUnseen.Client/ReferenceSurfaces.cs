using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Groundwork.Rendering;
using Groundwork.Rendering.Assets;
using Groundwork.Rendering.D3D12;
using Groundwork.Rendering.Materials;
using Groundwork.Rendering.Textures;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

/// <summary>Stone and bark on the plain models of stones, trees and fallen trunks. Places, shapes, colors, model spheres and the
/// number of draws stay. Only normals and texture coordinates are added.</summary>
internal static class ReferenceSurfaces
{
    internal const int Stone = (int)GroundKind.Rock;
    /// <summary>The first texture after the kinds of ground.</summary>
    internal const int Bark = GroundTextureSet.Count;
    /// <summary>Outlines of leaves and needles.</summary>
    internal const int Leaves = Bark + 1;
    // Half the size that the texture has on the ground, because a stone is small.
    private const float StoneMeters = 2;
    /// <summary>Most stones of a cave are smaller still.</summary>
    internal const float CaveMeters = 1;
    // Flatter edges look round, sharper ones stay. A far mesh has fewer and therefore sharper edges on the same stone.
    internal const float NearEdge = 0.60f, FarEdge = 0.30f;

    private static readonly Lazy<Dictionary<uint, (D3D12PropAsset Plain, D3D12PropAsset Textured)>> Models = new(() =>
    {
        var models = new Dictionary<uint, (D3D12PropAsset, D3D12PropAsset)>();
        foreach (var asset in ReferenceProps.PlainStones)
            models.Add(asset.Model.Model, (asset, Textured(asset, Stone, StoneCorners(asset.Near, NearEdge), StoneCorners(asset.Far, FarEdge))));
        foreach (var (asset, corners, outlines) in ReferenceFoliage.Wood(ReferenceProps.PlainTree))
            models.Add(asset.Model.Model, (asset, Textured(asset, Bark, corners(0), corners(1), outlines)));
        return models;
    });

    /// <summary>The same models with their texture. Models with a material of their own stay as they are.</summary>
    /// <param name="leaves">Near spruces and broadleaf trees show the outlines of their leaves, and crowns get soft light.</param>
    internal static D3D12PropAsset[] Apply(ReadOnlySpan<D3D12PropAsset> assets, bool leaves = false)
    {
        var result = assets.ToArray();
        foreach (ref var asset in result.AsSpan())
            if (Models.Value.TryGetValue(asset.Model.Model, out var model) && ReferenceEquals(model.Plain.Near, asset.Near))
                asset = asset with
                {
                    Near = model.Textured.Near, Far = model.Textured.Far, Surface = model.Textured.Surface,
                    NearAttributes = model.Textured.NearAttributes, FarAttributes = model.Textured.FarAttributes,
                    LeafSurface = leaves ? model.Textured.LeafSurface : null,
                };
        return result;
    }

    internal static D3D12PropAsset Textured(D3D12PropAsset plain, int surface, List<ReferenceFoliage.Corner> near, List<ReferenceFoliage.Corner> far,
        bool outlines = false)
    {
        var (nearMesh, nearAttributes) = Build(near, outlines);
        // The few large leaves of a far crown stand for many small ones, so they stay whole.
        if (outlines)
            far = far.ConvertAll(static corner => corner.Leaf > 0 ? corner with { Uv = GroundTextures.Whole } : corner);
        var (farMesh, farAttributes) = Build(far, outlines);
        return plain with
        {
            Near = nearMesh, Far = farMesh, NearAttributes = nearAttributes, FarAttributes = farAttributes, Surface = surface,
            LeafSurface = outlines ? Leaves : null,
        };
    }

    // Each face takes the axis that it faces most. The jump of the texture at a change of the axis is lost in its cracks.
    internal static List<ReferenceFoliage.Corner> StoneCorners(RenderMesh mesh, float edge, float meters = StoneMeters)
    {
        var positions = mesh.Positions;
        var indices = mesh.Indices;
        var colors = mesh.Colors;
        var faces = new Vector3[indices.Length / 3];
        var around = new Dictionary<Vector3, List<int>>();
        for (var face = 0; face < faces.Length; face++)
        {
            Vector3 a = positions[(int)indices[3 * face]], b = positions[(int)indices[3 * face + 1]], c = positions[(int)indices[3 * face + 2]];
            faces[face] = Vector3.Cross(b - a, c - a);
            foreach (var place in (ReadOnlySpan<Vector3>)[a, b, c])
                (CollectionsMarshal.GetValueRefOrAddDefault(around, place, out _) ??= []).Add(face);
        }
        var corners = new List<ReferenceFoliage.Corner>(indices.Length);
        for (var index = 0; index < indices.Length; index++)
        {
            var place = positions[(int)indices[index]];
            var own = Vector3.Normalize(faces[index / 3]);
            // The cross products weigh each face by its area.
            var normal = Vector3.Zero;
            foreach (var face in around[place])
                if (Vector3.Dot(own, Vector3.Normalize(faces[face])) > edge)
                    normal += faces[face];
            corners.Add(new(place, Vector3.Normalize(normal), ReferenceFoliage.Read(colors[(int)indices[index]]), Project(place, own) / meters));
        }
        return corners;
    }

    private static Vector2 Project(Vector3 place, Vector3 normal)
    {
        var size = Vector3.Abs(normal);
        return size.Y >= size.X && size.Y >= size.Z ? new(place.X, place.Z) : size.X >= size.Z ? new(place.Z, place.Y) : new(place.X, place.Y);
    }

    private static (RenderMesh Mesh, CookedVertexAttributes Attributes) Build(List<ReferenceFoliage.Corner> corners, bool outlines)
    {
        var known = new Dictionary<(Vector3 Place, uint Color, Vector3 Normal, Vector2 Uv, Vector4 Tangent), uint>();
        var indices = new uint[corners.Count];
        for (var first = 0; first < corners.Count; first += 3)
        {
            var face = CollectionsMarshal.AsSpan(corners).Slice(first, 3);
            Vector3 e1 = face[1].Position - face[0].Position, e2 = face[2].Position - face[0].Position;
            var flat = Vector3.Cross(e1, e2);
            flat = flat.LengthSquared() > 1e-14f ? Vector3.Normalize(flat) : Vector3.UnitY;
            var leaf = face[0].Leaf > 0;
            var outlined = leaf && outlines;
            // Broken ends and stumps have no normal of their own. Leaves bring one that follows their crown. The engine reads it where
            // the model shows outlines, and takes the plane of their triangle otherwise.
            if (!leaf && (face[0].Normal == default || face[1].Normal == default || face[2].Normal == default))
            {
                // Either winding occurs there. The side away from the middle of the model is the outer one.
                var outward = (face[0].Position + face[1].Position + face[2].Position) / 3 - Vector3.UnitY * face[0].Position.Y;
                flat = Vector3.Dot(flat, outward) < 0 ? -flat : flat;
                foreach (ref var corner in face)
                    corner = corner with { Normal = flat, Uv = Project(corner.Position, flat) };
            }
            Vector2 d1 = face[1].Uv - face[0].Uv, d2 = face[2].Uv - face[0].Uv;
            // One number serves the whole triangle, also where the normals of its corners differ much.
            var middle = face[0].Normal + face[1].Normal + face[2].Normal;
            var area = d1.X * d2.Y - d1.Y * d2.X;
            var (tangent, bitangent) = leaf && !outlined || MathF.Abs(area) < 1e-9f ? (Vector3.UnitX, Vector3.UnitZ)
                : ((e1 * d2.Y - e2 * d1.Y) / area, (e2 * d1.X - e1 * d2.X) / area);
            for (var index = 0; index < 3; index++)
            {
                var corner = face[index];
                var normal = leaf && corner.Normal == default ? Vector3.UnitY : corner.Normal;
                var sign = Vector3.Dot(Vector3.Cross(outlined ? middle : normal, tangent), bitangent) < 0 ? -1 : 1;
                if (!MaterialTangentBasis.TryCreate(normal, tangent, sign, out var basis) &&
                    !MaterialTangentBasis.TryCreate(normal, MathF.Abs(normal.X) < 0.8f ? Vector3.UnitX : Vector3.UnitZ, sign, out basis))
                    throw new InvalidDataException("A textured corner has no valid tangent basis.");
                var key = (corner.Position, ReferenceFoliage.Pack(corner.Color, corner.Leaf), basis.Normal,
                    !leaf ? corner.Uv : !outlined ? default : corner.Uv == default ? GroundTextures.Whole : corner.Uv, new Vector4(basis.Tangent, sign));
                if (!known.TryGetValue(key, out var vertex))
                    known.Add(key, vertex = (uint)known.Count);
                indices[first + index] = vertex;
            }
        }

        var count = known.Count;
        var (positions, colors) = (new Vector3[count], new uint[count]);
        var bytes = new byte[16 + count * 36];
        "GWVA"u8.CopyTo(bytes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), 1);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(8), count);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(12), 7);
        foreach (var (key, vertex) in known)
        {
            var at = (int)vertex;
            (positions[at], colors[at]) = (key.Place, key.Color);
            MemoryMarshal.Write(bytes.AsSpan(16 + at * 12), key.Normal);
            MemoryMarshal.Write(bytes.AsSpan(16 + count * 12 + at * 8), key.Uv);
            MemoryMarshal.Write(bytes.AsSpan(16 + count * 20 + at * 16), key.Tangent);
        }
        var error = CookedVertexAttributesReader.Read(bytes, Convert.ToHexStringLower(SHA256.HashData(bytes)), count,
            new(bytes.Length, bytes.Length, count), out var attributes);
        if (error != CookedAssetReadError.None || attributes is null)
            throw new InvalidDataException($"Attributes of a textured prop failed validation ({error}).");
        return (RenderMesh.Create(positions, indices, colors), attributes);
    }

    internal static void Verify()
    {
        D3D12PropAsset[] plain = [.. ReferenceProps.PlainStones, ReferenceProps.PlainTree, .. ReferenceFoliage.Undergrowth, .. ReferenceFoliage.WarmTrees, .. ReferenceFoliage.Cover];
        var textured = Apply(plain);
        var changed = 0;
        for (var index = 0; index < plain.Length; index++)
        {
            var (before, after) = (plain[index], textured[index]);
            Require(before.Model == after.Model, "A texture changed a model.");
            if (after.Surface is null)
            {
                Require(before == after, "A model without a texture changed.");
                continue;
            }
            changed++;
            CheckShape(before, after);
        }
        Require(changed == 7, $"{changed} instead of 7 models have a texture.");
        var outlined = Apply(plain, leaves: true);
        Require(outlined.Count(static asset => asset.LeafSurface == Leaves) == 2, "Spruces and broadleaf trees must show their leaves.");
        for (var index = 0; index < plain.Length; index++)
        {
            Require(outlined[index] with { LeafSurface = null } == textured[index], "The outline of leaves changed more than the leaves.");
            if (outlined[index].LeafSurface is not null)
                CheckOutlines(outlined[index]);
        }
        Require(Apply(textured).AsSpan().SequenceEqual(textured), "A second pass changed the models.");
        for (var kind = 0; kind < CaveStones.Assets.Length; kind++)
        {
            Require(CaveStones.Textured[kind].Surface == Stone && CaveStones.Textured[kind].Model == CaveStones.Assets[kind].Model, $"Cave stone {kind} has no texture.");
            CheckShape(CaveStones.Assets[kind], CaveStones.Textured[kind]);
        }
        Console.WriteLine("PASS: stone and bark on seven models and all cave stones with the same shape, colors, triangles and model spheres.");
    }

    // Leaves show a whole outline or none, and their normals lead out of the crown.
    private static void CheckOutlines(D3D12PropAsset asset)
    {
        for (var lod = 0; lod < 2; lod++)
        {
            var (mesh, attributes) = lod == 0 ? (asset.Near, asset.NearAttributes!) : (asset.Far, asset.FarAttributes!);
            var uv = attributes.TexCoord0;
            var tangents = attributes.Tangents;
            var (cut, whole, outward) = (0, 0, 0f);
            for (var corner = 0; corner < mesh.Indices.Length; corner += 3)
            {
                int a = (int)mesh.Indices[corner], b = (int)mesh.Indices[corner + 1], c = (int)mesh.Indices[corner + 2];
                if (mesh.Colors[a] >> 24 == 255)
                    continue;
                if (uv[a] == GroundTextures.Whole && uv[b] == uv[a] && uv[c] == uv[a])
                    whole++;
                else
                {
                    Require((uv[a], uv[b], uv[c]) == GroundTextures.Outline(needles: mesh.Colors[a] >> 24 != 0), "A leaf shows a part of an outline.");
                    cut++;
                }
                // The engine multiplies the sign with the number of the texture, so it must not change inside a triangle.
                Require(tangents[a].W == tangents[b].W && tangents[a].W == tangents[c].W, "A leaf has no clear texture.");
                outward += Vector3.Dot(attributes.Normals[a], mesh.Positions[a] with { Y = 0 });
            }
            Require(whole > 0 && (lod == 0 ? cut > whole : cut == 0), $"Model {asset.Model.Model} has {cut} leaves with and {whole} without an outline.");
            Require(outward > 0, "The light of a crown comes from inside.");
        }
    }

    /// <summary>The texture adds normals that point outward and places on the texture, and nothing else.</summary>
    private static void CheckShape(D3D12PropAsset before, D3D12PropAsset after)
    {
        for (var lod = 0; lod < 2; lod++)
        {
            var (old, mesh) = lod == 0 ? (before.Near, after.Near) : (before.Far, after.Far);
            var attributes = (lod == 0 ? after.NearAttributes : after.FarAttributes)!;
            Require(old.Indices.Length == mesh.Indices.Length, $"A texture changed the triangles of model {after.Model.Model} from {old.Indices.Length} to {mesh.Indices.Length}.");
            for (var corner = 0; corner < old.Indices.Length; corner++)
            {
                int from = (int)old.Indices[corner], to = (int)mesh.Indices[corner];
                Require(old.Positions[from] == mesh.Positions[to] && old.Colors[from] == mesh.Colors[to], "A texture changed shape or color.");
            }
            var (low, high) = (new Vector2(float.MaxValue), new Vector2(float.MinValue));
            for (var vertex = 0; vertex < mesh.Positions.Length; vertex++)
                if (mesh.Colors[vertex] >> 24 == 255)
                    (low, high) = (Vector2.Min(low, attributes.TexCoord0[vertex]), Vector2.Max(high, attributes.TexCoord0[vertex]));
            Require(high.X - low.X > 0.3f && high.Y - low.Y > 0.3f, "A texture is stretched over the whole model.");
            // A smooth normal stays near its face. Those of stones point outward, or their lit side would be dark.
            var volume = 0f;
            for (var corner = 0; corner < mesh.Indices.Length; corner += 3)
            {
                int a = (int)mesh.Indices[corner], b = (int)mesh.Indices[corner + 1], c = (int)mesh.Indices[corner + 2];
                if (mesh.Colors[a] >> 24 != 255)
                    continue;
                var flat = Vector3.Cross(mesh.Positions[b] - mesh.Positions[a], mesh.Positions[c] - mesh.Positions[a]);
                Require(flat.LengthSquared() < 1e-12f || MathF.Abs(Vector3.Dot(Vector3.Normalize(flat), attributes.Normals[a])) > 0.2f,
                    $"A normal of model {after.Model.Model} leaves its face.");
                volume += Vector3.Dot(attributes.Normals[a], mesh.Positions[a]) * flat.Length();
            }
            Require(volume > 0, $"The normals of model {after.Model.Model} point inward.");
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
