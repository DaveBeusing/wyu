using Groundwork.Rendering.Textures;

namespace WorldsYetUnseen.Client;

/// <summary>CPU-only consumer proof; no native pixels, depth or performance claim.</summary>
public static class TreeCutoutMaterialProof
{
    public static void Run()
    {
        Require(!TreeCutoutMaterials.Select(null, true, true) && !TreeCutoutMaterials.Select("on", true, true) &&
            !TreeCutoutMaterials.Select("1", false, true) && !TreeCutoutMaterials.Select("1", true, false) &&
            TreeCutoutMaterials.Select("1", true, true), "Cutout admission requires all three explicit selectors.");
        Require(TreeCutoutMaterials.Enabled, "The cutout proof requires the isolated cutout selectors before startup.");
        var asset = TreeUvMaterials.Asset();
        Require(asset.AlphaMaskRequired && asset.Model.Model == 3 && asset.Model.Material == 3 &&
            asset.NearAttributes is not null && asset.FarAttributes is not null, "Cutout requires complete GWVA in both existing LODs.");
        var entry = TreeCutoutMaterials.PaletteEntry();
        Require(entry.MaterialId == 3 && entry.AlphaMaskCutoff == .5f && entry.Descriptor.Textures.BaseColor is not null,
            "The cutout palette is missing its explicit exact alpha binding.");
        var appearance = OrbitTerrainMaterials.LoadWithPropMaterials(true, true);
        VolumeTreeMaterialProof.VerifyAppearance(appearance, asset);
        Require(!OrbitTerrainMaterials.IsFilteringRequested(null) && !OrbitTerrainMaterials.IsFilteringRequested("on") &&
            OrbitTerrainMaterials.IsFilteringRequested("1"), "Terrain filtering must stay an explicit startup selection.");
        appearance.VerifyFilteredTierBudgets();
        GravelGroundProof.Verify(appearance);
        ReferenceSceneColor.Verify();
        ReferenceSunlight.Verify();
        ReferenceGround.Verify();
        ReferenceSurfaces.Verify();
        CaveLight.Verify();
        VolumeExploration.VerifyPresentationTimeContract();
        var baseline = OrbitTerrainMaterials.LoadWithPropMaterials(true);
        var palette = appearance.PropPalette ?? throw new InvalidOperationException("Missing cutout prop palette.");
        Require(appearance.Targets.Length == 12 && palette.Entries.Length == 2,
            "Cutout must reuse the twelve-target atomic appearance.");
        Require(palette.Entries[1].MaterialId == 3 && palette.Entries[1].AlphaMaskCutoff == .5f &&
            !ReferenceEquals(palette.Resolve(65539), palette.Resolve(3)), "Cutout entry truncated or lost the full uint key.");
        for (int index = 0; index < 9; index++)
            Require(appearance.Targets[index] == baseline.Targets[index], "Cutout changed a pre-existing target.");
        var maps = TreeCutoutAtlas.Maps;
        var original = TreeAtlas.OpaqueMaps;
        Require(maps.Length == 3 && maps[0].AssetId != original[0].AssetId && ReferenceEquals(maps[1], original[1]) &&
            ReferenceEquals(maps[2], original[2]), "Cutout must change only tree albedo pixels.");
        for (int index = 0; index < 3; index++)
            Require(appearance.Targets[index + 9].Slot.IsProp && appearance.Targets[index + 9].Slot.PropMaterial == 3 &&
                appearance.Targets[index + 9].Sequence == 1 && appearance.Targets[index + 9].Reference.AssetId == maps[index].AssetId,
                "Cutout texture identities do not match the atomic material targets.");
        TreeAtlas.VerifySourceHashes();
        TreeBarkMaterialProof.VerifyOpaque();
        TreeCutoutAtlas.VerifySourceHash();
        var albedo = maps[0];
        Require(albedo.AlphaMaskCutoff == TreeCutoutMaterials.Cutoff, "Cooked coverage cutoff differs from the native mask cutoff.");
        VerifyMipCoverage(albedo);
        TreeBarkMaterialProof.VerifyCutout(albedo);
        ReferenceFoliageVerification.VerifyTexturedTree();
        for (int level = 0; level < 8; level++)
        {
            var mip = albedo.Mips[level]; int size = 128 >> level;
            Require(mip.Width == size && mip.Height == size && mip.RowBytes == size * 4 && mip.ByteLength == size * size * 4,
                "Cutout mip layout exceeds the bounded complete chain.");
            var pixels = albedo.Payload.Slice(mip.Offset, mip.ByteLength);
            // Every represented bark texel passes; the single final texel combines both atlas regions.
            for (int y = 0; y < size; y++)
            for (int x = 0; x < Math.Max(1, size / 2); x++)
                Require(pixels[(y * size + x) * 4 + 3] >= 128, "Cutout mip discarded the bark chart.");
        }
        var top = albedo.Mips[0]; var alpha = albedo.Payload.Slice(top.Offset, top.ByteLength);
        int holes = 0, needles = 0;
        for (int y = 0; y < 128; y++)
        for (int x = 0; x < 128; x++)
        {
            byte value = alpha[(y * 128 + x) * 4 + 3];
            if (x < 64) Require(value == 255, "Full-resolution bark must stay opaque.");
            else if (value == 0) holes++;
            else if (value == 255) needles++;
            else throw new InvalidOperationException("Cutout source alpha is not the binary authored recipe.");
        }
        Require(holes >= 2048 && needles >= 2048, "Needle chart lacks meaningful holes or retained foliage.");
        // Both actual LOD charts stay strictly within the admitted bark/needle halves.
        for (int lod = 0; lod < 2; lod++)
        {
            var tree = TreeUvMaterials.Tree(lod);
            var attributes = tree.Attributes ?? throw new InvalidOperationException("Missing cutout GWVA.");
            int sides = lod == 0 ? 7 : 4;
            var source = ReferenceProps.UnmappedTree(sides);
            TreeMaterialProof.VerifyCrownGeometry(source, sides);
            for (int vertex = 0; vertex < attributes.VertexCount; vertex++)
            {
                var uv = attributes.TexCoord0[vertex];
                Require(vertex < sides * 3 ? uv.X is >= .0625f and <= .4375f : uv.X is >= .5625f and <= .9375f,
                    "An LOD UV crosses from bark to cutout foliage.");
                Require(tree.Mesh.Positions[vertex] == source.Positions[(int)source.Indices[vertex]],
                    "Cutout changed the admitted source geometry.");
            }
        }
        Console.WriteLine("PASS: explicit cutout tree contract, exact alpha binding, both GWVA LODs, bark retention, authored holes and twelve atomic targets.");
    }
    private static void VerifyMipCoverage(CookedTexture albedo)
    {
        var top = albedo.Mips[0];
        var topPixels = albedo.Payload.Slice(top.Offset, top.ByteLength);
        long topCount = top.ByteLength / 4;
        long passingTop = CountPassing(topPixels);
        Span<int> histogram = stackalloc int[256];
        for (int level = 1; level < albedo.Mips.Length; level++)
        {
            var previous = albedo.Mips[level - 1];
            var mip = albedo.Mips[level];
            var source = albedo.Payload.Slice(previous.Offset, previous.ByteLength);
            var pixels = albedo.Payload.Slice(mip.Offset, mip.ByteLength);
            histogram.Clear();
            // Independent power-of-two box reduction of the ACTUAL preceding adjusted alpha.
            // Equal-valued texels cannot be split without invented spatial dithering.
            for (int y = 0; y < mip.Height; y++)
            for (int x = 0; x < mip.Width; x++)
            {
                int first = (2 * y * previous.Width + 2 * x) * 4 + 3;
                int row = previous.RowBytes;
                int alpha = (source[first] + source[first + 4] + source[first + row] + source[first + row + 4] + 2) / 4;
                histogram[alpha]++;
            }
            long count = mip.ByteLength / 4;
            long nonzero = count - histogram[0];
            long largestTie = 0;
            for (int alpha = 1; alpha < 256; alpha++) largestTie = Math.Max(largestTie, histogram[alpha]);
            long baselinePassing = 0;
            for (int alpha = 128; alpha < 256; alpha++) baselinePassing += histogram[alpha];
            long passing = CountPassing(pixels);
            long error = Math.Abs(passing * topCount - passingTop * count);
            Require(error <= Math.Abs(baselinePassing * topCount - passingTop * count),
                "Coverage adjustment made the existing box-filter coverage less accurate.");
            long unreachable = Math.Max(0, passingTop * count - nonzero * topCount);
            Require(2 * error <= largestTie * topCount + 2 * unreachable,
                "Mip coverage exceeds its finite equal-alpha/texel quantization bound.");
            Console.WriteLine($"Tree alpha mip{level}: passing={passing}/{count}; base={passingTop}/{topCount}; " +
                $"maximum tied texels={largestTie}; coverage error={(double)error / (count * topCount):F6}.");
        }
        static long CountPassing(ReadOnlySpan<byte> pixels)
        {
            long count = 0;
            for (int index = 3; index < pixels.Length; index += 4) if (pixels[index] >= 128) count++;
            return count;
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
