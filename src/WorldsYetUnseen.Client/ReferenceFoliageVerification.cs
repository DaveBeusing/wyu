using System.Numerics;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

/// <summary>CPU checks of the plant and plain stone meshes and their colors. No renderer.</summary>
internal static class ReferenceFoliageVerification
{
    internal static void Run()
    {
        for (var lod = 0; lod < 2; lod++)
        {
            VerifyMesh(() => ReferenceFoliage.Grass(lod), lod == 0 ? ReferenceFoliage.GrassNearTriangles : ReferenceFoliage.GrassFarTriangles, 0.65f);
            VerifyMesh(() => ReferenceFoliage.Rock(lod), lod == 0 ? ReferenceFoliage.RockNearTriangles : ReferenceFoliage.RockFarTriangles, 1.35f);
            VerifyMesh(() => ReferenceFoliage.Tree(lod), lod == 0 ? ReferenceFoliage.TreeNearTriangles : ReferenceFoliage.TreeFarTriangles, 4.5f);
            VerifyMesh(() => ReferenceFoliage.Scree(lod), lod == 0 ? ReferenceStones.NearTriangles : ReferenceStones.FarTriangles, 0.9f);
            VerifyMesh(() => ReferenceFoliage.Fern(lod), lod == 0 ? ReferenceFoliage.FernNearTriangles : ReferenceFoliage.FernFarTriangles, 1.6f);
            VerifyMesh(() => ReferenceFoliage.Bush(lod), lod == 0 ? ReferenceFoliage.BushNearTriangles : ReferenceFoliage.BushFarTriangles, 0.95f);
            VerifyMesh(() => ReferenceFoliage.Log(lod), lod == 0 ? ReferenceFoliage.LogNearTriangles : ReferenceFoliage.LogFarTriangles, 1.35f);
            VerifyMesh(() => ReferenceFoliage.Broadleaf(lod), lod == 0 ? ReferenceFoliage.BroadleafNearTriangles : ReferenceFoliage.BroadleafFarTriangles, 4.5f);
            VerifyMesh(() => ReferenceFoliage.Acacia(lod), lod == 0 ? ReferenceFoliage.AcaciaNearTriangles : ReferenceFoliage.AcaciaFarTriangles, ReferenceFoliage.AcaciaReach);
            VerifyMesh(() => ReferenceFoliage.Palm(lod), lod == 0 ? ReferenceFoliage.PalmNearTriangles : ReferenceFoliage.PalmFarTriangles, ReferenceFoliage.PalmReach);
        }
        foreach (var (kind, near, far) in new (ReferenceCoverKind, int, int)[]
        {
            (ReferenceCoverKind.Turf, 1200, 150), (ReferenceCoverKind.TallGrass, 920, 146), (ReferenceCoverKind.Flowers, 932, 136),
            (ReferenceCoverKind.Heath, 896, 168), (ReferenceCoverKind.ForestFloor, 390, 108), (ReferenceCoverKind.Pebbles, 170, 39),
        })
        {
            var asset = ReferenceFoliage.Cover[(int)kind];
            VerifyMesh(() => ReferenceFoliage.CoverMesh(kind, 0), near, asset.Model.Radius);
            VerifyMesh(() => ReferenceFoliage.CoverMesh(kind, 1), far, asset.Model.Radius);
            var (detailed, coarse) = (ReferenceFoliage.Bounds(asset.Near.Positions), ReferenceFoliage.Bounds(asset.Far.Positions));
            // Single blades lean over the rim, so it may differ by a blade. The height may not.
            var jump = Vector3.Max(Vector3.Abs(detailed.Low - coarse.Low), Vector3.Abs(detailed.High - coarse.High));
            Require(MathF.Max(jump.X, jump.Z) < 0.3f && jump.Y < 0.1f, $"{kind} change their size with their detail: {detailed} and {coarse}.");
            // Brighter than the tint can hold would be cut off and lose its color.
            var climate = new ClimateSample(10, .5, 0, ClimateZone.Meadow, default);
            Require((ReferenceFoliage.CoverTint(kind, climate, new(.5f), ulong.MaxValue) & 0xffffff) != 0xffffff, "A cover tint is cut off.");
        }
        (Func<int, RenderMesh> Mesh, bool Wood, byte? Leaf)[] plants =
        [
            (ReferenceFoliage.Grass, false, 0), (ReferenceFoliage.Fern, false, 0),
            (ReferenceFoliage.Bush, false, 0), (ReferenceFoliage.Broadleaf, true, 0), (ReferenceFoliage.Tree, true, 128), (ReferenceFoliage.Log, true, null),
            (ReferenceFoliage.Rock, true, null), (ReferenceFoliage.Scree, true, null), (ReferenceFoliage.Acacia, true, 0), (ReferenceFoliage.Palm, true, 0),
            .. Enumerable.Range(0, ReferenceFoliage.Detail.Length).Select(static kind => (ReferenceDetailKind)kind).Select(static kind =>
                ((Func<int, RenderMesh>)(lod => ReferenceFoliage.DetailMesh(kind, lod)), false, (byte?)(kind switch
                {
                    ReferenceDetailKind.YoungBroadleaf or ReferenceDetailKind.TallHerbs or ReferenceDetailKind.LargeLeaves => 0,
                    ReferenceDetailKind.YoungSpruce or ReferenceDetailKind.Moss => 128,
                    _ => 255,
                }))),
            .. Enumerable.Range(0, ReferenceFoliage.Cover.Length).Select(static kind => (ReferenceCoverKind)kind).Select(static kind =>
                ((Func<int, RenderMesh>)(lod => ReferenceFoliage.CoverMesh(kind, lod)), kind == ReferenceCoverKind.Pebbles, kind == ReferenceCoverKind.Pebbles ? null : (byte?)0)),
        ];
        foreach (var (mesh, wood, leaf) in plants)
            for (var lod = 0; lod < 2; lod++)
            {
                var opacities = mesh(lod).Colors.ToArray().Select(static color => (byte)(color >> 24)).ToHashSet();
                HashSet<byte> expected = [.. wood ? new byte[] { 255 } : [], .. leaf is { } own ? new[] { own } : []];
                Require(opacities.SetEquals(expected), "Only leaves may let sunlight through.");
            }

        // A leaf that counts as wood gets bark and keeps the sunlight out.
        foreach (var (plant, near, far) in new (Func<int, RenderMesh>, int, int)[]
            { (ReferenceFoliage.Tree, 14, 6), (ReferenceFoliage.Broadleaf, 44, 6), (ReferenceFoliage.Bush, 0, 0), (ReferenceFoliage.Acacia, 110, 12), (ReferenceFoliage.Palm, 48, 12) })
            for (var lod = 0; lod < 2; lod++)
            {
                var mesh = plant(lod);
                var wood = mesh.Indices.ToArray().Count(index => mesh.Colors[(int)index] >> 24 == 255);
                Require(wood == 3 * (lod == 0 ? near : far), "A plant has leaves that count as wood, or wood that counts as leaves.");
            }

        foreach (var (kind, near, far) in new (ReferenceDetailKind, int, int)[]
        {
            (ReferenceDetailKind.Branches, 134, 16), (ReferenceDetailKind.Stones, 348, 48), (ReferenceDetailKind.YoungSpruce, 292, 44), (ReferenceDetailKind.YoungBroadleaf, 198, 42),
            (ReferenceDetailKind.Mushrooms, 338, 36), (ReferenceDetailKind.TallHerbs, 243, 81), (ReferenceDetailKind.DryShrub, 308, 50), (ReferenceDetailKind.Agave, 104, 52),
            (ReferenceDetailKind.Moss, 312, 52), (ReferenceDetailKind.LargeLeaves, 204, 60), (ReferenceDetailKind.Seaweed, 448, 61),
        })
        {
            var asset = ReferenceFoliage.Detail[(int)kind];
            VerifyMesh(() => ReferenceFoliage.DetailMesh(kind, 0), near, asset.Model.Radius);
            VerifyMesh(() => ReferenceFoliage.DetailMesh(kind, 1), far, asset.Model.Radius);
            // A building block clears what stands within this distance of it.
            Require(asset.Model.Radius < 1.6f, $"{kind} are too large to pass for a small thing.");
            var (detailed, coarse) = (ReferenceFoliage.Bounds(asset.Near.Positions), ReferenceFoliage.Bounds(asset.Far.Positions));
            var jump = Vector3.Max(Vector3.Abs(detailed.Low - coarse.Low), Vector3.Abs(detailed.High - coarse.High));
            Require(MathF.Max(jump.X, jump.Z) < 0.2f && jump.Y < 0.12f, $"{kind} change their size with their detail: {detailed} and {coarse}.");
            var climate = new ClimateSample(10, .5, 0, ClimateZone.Meadow, default);
            foreach (var beach in new[] { false, true })
                Require((ReferenceFoliage.DetailTint(kind, climate, Vector3.One, beach, ulong.MaxValue) & 0xffffff) is not (0xffffff or 0), "A detail tint is cut off.");
        }
        foreach (var tree in new Func<int, RenderMesh>[] { ReferenceFoliage.Tree, ReferenceFoliage.Broadleaf })
        {
            var (near, far) = (Outline(tree(0)), Outline(tree(1)));
            for (var band = 0; band < near.Length; band++)
                Require(MathF.Abs(near[band] - far[band]) < 0.35f, "The tree outline jumps when its detail changes.");
        }

        foreach (var tree in new Func<int, RenderMesh>[] { ReferenceFoliage.Acacia, ReferenceFoliage.Palm })
        {
            var (near, far) = (ReferenceFoliage.Bounds(tree(0).Positions), ReferenceFoliage.Bounds(tree(1).Positions));
            var jump = Vector3.Max(Vector3.Abs(near.Low - far.Low), Vector3.Abs(near.High - far.High));
            Require(MathF.Max(jump.X, MathF.Max(jump.Y, jump.Z)) < 0.5f, $"A warm tree changes its size with its detail: {near} and {far}.");
            // The trunk fills the box that stops a player, and no leaf hangs into the way.
            foreach (var position in tree(0).Positions)
                Require(position.Y is < 0 or > 1.7f || MathF.Sqrt(position.X * position.X + position.Z * position.Z) < 0.25f, "A warm tree has more than its trunk beside a player.");
        }

        foreach (var plant in new Func<int, RenderMesh>[] { ReferenceFoliage.Tree, ReferenceFoliage.Broadleaf, ReferenceFoliage.Acacia, ReferenceFoliage.Palm, ReferenceFoliage.Bush })
        {
            var (near, far) = (Seen(plant(0)), Seen(plant(1)));
            Require(far.Area / near.Area is > 0.88f and < 1.12f && far.Light / near.Light is > 0.88f and < 1.12f,
                $"A crown jumps in size or light with its detail: {near} and {far}.");
        }

        // Buildings keep this cylinder free of leaves: height of the middle, half height and radius.
        foreach (var (model, plant) in new (ReferencePlant, Func<int, RenderMesh>)[] { (ReferencePlant.Broadleaf, ReferenceFoliage.Broadleaf), (ReferencePlant.Acacia, ReferenceFoliage.Acacia) })
            for (var lod = 0; lod < 2; lod++)
                foreach (var position in plant(lod).Positions)
                {
                    var crown = ReferenceProps.Crown((int)model)!.Value;
                    Require(position.Y < crown.X - crown.Y || (position.Y < crown.X + crown.Y + 0.05f &&
                        MathF.Sqrt(position.X * position.X + position.Z * position.Z) < crown.Z + 0.05f), $"{model} has leaves outside of its crown at {position}.");
                }

        // One light per face: from the colors or from the sun of the engine, never both.
        var shades = new HashSet<uint>(ReferenceFoliage.Rock(0).Colors.ToArray()).Count;
        Require(ReferenceSunlight.Props ? shades == 1 : shades > 8, "A plain rock must hold light in its colors only without sunlight on props.");
        Require(MathF.Abs(ReferenceFoliage.StoneLight(Vector3.UnitY, sunlit: false) - ReferenceFoliage.StoneLight(-Vector3.UnitY, sunlit: true)) < 1e-6f,
            "A level stone must keep its color in full sunlight.");

        var (rock, small) = (ReferenceFoliage.Bounds(ReferenceFoliage.Rock(0).Positions), ReferenceFoliage.Bounds(ReferenceFoliage.Rock(1).Positions));
        Require(Vector3.Distance(rock.Low, small.Low) < 0.01f && Vector3.Distance(rock.High, small.High) < 0.01f,
            "A plain rock changes its size with its detail.");

        foreach (var mesh in new Func<int, RenderMesh>[] { ReferenceFoliage.Fern, ReferenceFoliage.Bush, ReferenceFoliage.Log })
        {
            var (detailed, coarse) = (ReferenceFoliage.Bounds(mesh(0).Positions), ReferenceFoliage.Bounds(mesh(1).Positions));
            Require(Vector3.Distance(detailed.Low, coarse.Low) < 0.25f && Vector3.Distance(detailed.High, coarse.High) < 0.25f,
                "Undergrowth changes its size with its detail.");
        }

        for (var kind = 0; kind < (int)ReferencePlant.None; kind++)
            for (ulong hash = 0; hash < 1UL << 48; hash += 0x0011_1f35_7531UL)
            {
                var tint = ReferenceFoliage.Tint(kind, hash);
                uint red = tint & 255, green = tint >> 8 & 255, blue = tint >> 16 & 255;
                Require(tint >> 24 == 255 && Math.Max(red, Math.Max(green, blue)) is >= 25 and <= 75 && blue < green, "A prop tint is not a natural linear color.");
                Require(kind is not (2 or 4 or 5 or 7 or 8 or 9) || green > red, "A plant tint is not green.");
            }
        Console.WriteLine("PASS: plants, fallen trunks and plain stones: triangle counts, model spheres, shared outline, area and light of crowns at both LODs and natural tints.");
    }

    /// <summary>The mapped tree uses the maps and the alpha test that the textured world already has.</summary>
    internal static void VerifyTexturedTree()
    {
        var tree = ReferenceFoliage.TexturedTree;
        Require(tree.Model == TreeUvMaterials.Asset().Model && tree.AlphaMaskRequired == TreeCutoutMaterials.Enabled, "The mapped tree changed its model.");
        var albedo = TreeAtlas.Maps[0];
        var pixels = albedo.Payload.Slice(albedo.Mips[0].Offset, albedo.Mips[0].ByteLength);
        for (var y = 0; y < 128; y++)
            for (var x = 0; x < 128; x++)
            {
                var distance = Vector2.Abs(new Vector2(x + 0.5f, y + 0.5f) / 128 - ReferenceFoliage.SolidNeedles);
                Require(MathF.Max(distance.X, distance.Y) > ReferenceFoliage.SolidNeedlesExtent + 0.5f / 128 ||
                    pixels[(y * 128 + x) * 4 + 3] == 255, "The core of the mapped tree has holes.");
            }
        for (var lod = 0; lod < 2; lod++)
        {
            var mesh = lod == 0 ? tree.Near : tree.Far;
            var attributes = (lod == 0 ? tree.NearAttributes : tree.FarAttributes) ?? throw new InvalidOperationException("Tree attributes are missing.");
            Require(mesh.Indices.Length == ReferenceFoliage.Tree(lod).Indices.Length && attributes.VertexCount == mesh.Positions.Length &&
                attributes.TexCoord0.Length == mesh.Positions.Length && attributes.Tangents.Length == mesh.Positions.Length,
                "The mapped tree has other triangles than the plain tree.");
            for (var first = 0; first < mesh.Indices.Length; first += 3)
            {
                var bark = attributes.TexCoord0[first].X < 0.5f;
                for (var vertex = first; vertex < first + 3; vertex++)
                {
                    var uv = attributes.TexCoord0[vertex];
                    Require(uv.Y is >= 0.0624f and <= 0.9376f && (bark ? uv.X is >= 0.0624f and <= 0.4376f : uv.X is >= 0.5624f and <= 0.9376f),
                        "A mapped tree triangle crosses from bark to needles.");
                }
            }
        }
    }

    private static void VerifyMesh(Func<RenderMesh> create, int triangles, float radius)
    {
        var mesh = create();
        var repeated = create();
        Require(mesh.Indices.Length == triangles * 3 && mesh.Colors.Length == mesh.Positions.Length, "A prop mesh changed its size or lost its colors.");
        Require(mesh.Positions.SequenceEqual(repeated.Positions) && mesh.Indices.SequenceEqual(repeated.Indices) &&
            mesh.Colors.SequenceEqual(repeated.Colors), "A prop mesh is not deterministic.");
        foreach (var position in mesh.Positions)
            Require(position.Length() <= radius, "A prop mesh leaves its model sphere.");
        for (var first = 0; first < mesh.Indices.Length; first += 3)
        {
            var a = mesh.Positions[(int)mesh.Indices[first]];
            var cross = Vector3.Cross(mesh.Positions[(int)mesh.Indices[first + 1]] - a, mesh.Positions[(int)mesh.Indices[first + 2]] - a);
            Require(cross.LengthSquared() > 1e-14f, "A prop mesh has an empty triangle.");
        }
    }

    // The largest reach of the branch tips in four height bands and the top.
    private static float[] Outline(RenderMesh mesh)
    {
        var reach = new float[5];
        foreach (var position in mesh.Positions)
        {
            reach[4] = MathF.Max(reach[4], position.Y);
            if (position.Y >= 0.8f)
            {
                var band = Math.Min(3, (int)((position.Y - 0.8f) / 0.87f));
                reach[band] = MathF.Max(reach[band], MathF.Sqrt(position.X * position.X + position.Z * position.Z));
            }
        }
        return reach;
    }

    // Mean area and mean color of what a mesh shows to four sides.
    private static (float Area, float Light) Seen(RenderMesh mesh)
    {
        const int size = 192;
        var (area, light) = (0, 0f);
        var reach = 0f;
        foreach (var position in mesh.Positions)
            reach = MathF.Max(reach, position.Length());
        var scale = size / 2 / reach;
        for (var view = 0; view < 4; view++)
        {
            var (sin, cos) = MathF.SinCos(0.4f + view * MathF.PI / 4);
            var depth = new float[size * size];
            var shade = new float[size * size];
            Array.Fill(depth, float.MaxValue);
            for (var first = 0; first < mesh.Indices.Length; first += 3)
                Cover(At(mesh.Indices[first]), At(mesh.Indices[first + 1]), At(mesh.Indices[first + 2]));
            for (var pixel = 0; pixel < depth.Length; pixel++)
                if (depth[pixel] < float.MaxValue)
                    (area, light) = (area + 1, light + shade[pixel]);

            // Place on the picture, distance and color.
            Vector4 At(uint index)
            {
                var position = mesh.Positions[(int)index];
                return new(size / 2 + scale * (position.X * cos + position.Z * sin), size / 2 + scale * position.Y, position.Z * cos - position.X * sin,
                    mesh.Colors[(int)index] >> 8 & 255);
            }

            void Cover(Vector4 a, Vector4 b, Vector4 c)
            {
                var whole = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
                if (MathF.Abs(whole) < 1e-6f)
                    return;
                for (var y = (int)MathF.Max(0, MathF.Min(a.Y, MathF.Min(b.Y, c.Y))); y < MathF.Min(size, MathF.Max(a.Y, MathF.Max(b.Y, c.Y))); y++)
                    for (var x = (int)MathF.Max(0, MathF.Min(a.X, MathF.Min(b.X, c.X))); x < MathF.Min(size, MathF.Max(a.X, MathF.Max(b.X, c.X))); x++)
                    {
                        var (right, up) = (x + 0.5f - a.X, y + 0.5f - a.Y);
                        var (u, v) = ((right * (c.Y - a.Y) - up * (c.X - a.X)) / whole, ((b.X - a.X) * up - (b.Y - a.Y) * right) / whole);
                        var point = a + u * (b - a) + v * (c - a);
                        if (u < 0 || v < 0 || u + v > 1 || point.Z >= depth[y * size + x])
                            continue;
                        (depth[y * size + x], shade[y * size + x]) = (point.Z, point.W);
                    }
            }
        }
        return (area / (4 * scale * scale), light / area);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
