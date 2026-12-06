using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Groundwork.Rendering.Materials;
using Groundwork.Rendering.Textures;

namespace WorldsYetUnseen.Client;

internal static class CookedStaticAssetVerification
{
    internal static int Run()
    {
        VerifyBoulder(0, 2_500, 2_496, "c44605fce6fad2f71c8096763ad6222fe40f82e31aeb23edf88210d185b8f948");
        VerifyBoulder(1, 500, 496, "ab9c68d6097c319b8ba103c6f20bdea9766d06d6ad169ce6450f1528a4033192");
        var cooked = ConstructionVisuals.LoadCookedBlockTemplate();
        var legacy = ConstructionVisuals.CreateLegacyBlockTemplate();
        Require(cooked.Positions.SequenceEqual(legacy.Positions) && cooked.Indices.SequenceEqual(legacy.Indices),
            "Cooked base block ordering changed.");
        foreach (var extent in new[] { new Vector3(0.125f), new(0.25f, 0.125f, 0.125f),
            new(0.125f, 0.25f, 0.125f), new(0.125f, 0.125f, 0.25f) })
        {
            var expected = ConstructionVisuals.ColorBlockTemplate(legacy, extent);
            var cookedColored = ConstructionVisuals.ColorBlockTemplate(cooked, extent);
            var active = ConstructionVisuals.BuildMesh(extent);
            Require(cookedColored.Positions.SequenceEqual(expected.Positions) &&
                cookedColored.Indices.SequenceEqual(expected.Indices) && cookedColored.Colors.SequenceEqual(expected.Colors) &&
                active.Positions.SequenceEqual(expected.Positions) && active.Indices.SequenceEqual(expected.Indices) &&
                active.Colors.SequenceEqual(expected.Colors), "Cooked block dimensions, ordering or face palette changed.");
        }
        VerifyTypedResources();
        PropUvMaterialVerification.Run();
        PropMaterialPublicationVerification.Run();
        Console.WriteLine("PASS: embedded Boulder 01 LODs, 25 cm construction geometry, GWVA attributes, GWMAT bindings and GWTX validation.");
        return 0;
    }

    private static void VerifyBoulder(int lod, int limit, int triangles, string digest)
    {
        var fixture = CookedStaticAsset.LoadProp($"BoulderLod{lod}", limit, 1.35f);
        var active = PropUvMaterials.Enabled ? OrbitDemoPreset.LoadUnmappedBoulder(lod).Mesh : OrbitDemoPreset.LoadBoulder(lod);
        Require(fixture.Mesh.Indices.Length == triangles * 3 && fixture.GeometrySha256 == digest &&
            OrbitDemoPreset.LoadUnmappedBoulder(lod).GeometrySha256 == digest && active.Indices.SequenceEqual(fixture.Mesh.Indices) &&
            active.Positions.SequenceEqual(fixture.Mesh.Positions) && active.Colors.SequenceEqual(fixture.Mesh.Colors),
            "Cooked resources changed the verified Boulder 01 geometry.");
        var evidenceDigest = R09TwilightPressure.BoulderEvidenceDigest(lod);
        var evidenceExpected = OrbitDemoPreset.BoulderDigest(lod);
        Require(!evidenceDigest.Any(char.IsAsciiLetterLower) &&
            evidenceDigest.Equals(evidenceExpected, StringComparison.OrdinalIgnoreCase),
            "R09 Boulder evidence must preserve the uppercase SHA-256 of the active asset.");
    }

    private static void VerifyTypedResources()
    {
        var fixture = BuildFixture();
        var verified = CookedStaticAsset.Load(Open, 12, 0.217f);
        Require(verified.Material.Textures.BaseColor is { Semantic: MaterialTextureSemantic.BaseColor } &&
            verified.Maps.Length == 1 && verified.Maps[0].AssetId == verified.Material.Textures.BaseColor.AssetId &&
            verified.Attributes is { TexCoord0.Length: 24 } && verified.Material.OcclusionTextureStrength == .25f,
            "Cooked material did not preserve its checked GWTX/GWVA inputs and AO texture strength.");
        var manifest = JsonNode.Parse(fixture["manifest.json"])!.AsObject();
        var primitive = manifest["primitives"]![0]!.AsObject();
        var geometry = primitive["geometry"]!.AsObject();
        var name = geometry["file"]!.GetValue<string>();
        fixture[name][16] ^= 1;
        ExpectRejected();
        fixture[name][16] ^= 1;

        geometry["file"] = "../" + name;
        fixture["manifest.json"] = Encoding.UTF8.GetBytes(manifest.ToJsonString());
        ExpectRejected();
        geometry["file"] = name;
        fixture["manifest.json"] = Encoding.UTF8.GetBytes(manifest.ToJsonString());

        // Change both bytes and their manifest hash. Format semantics must still be checked.
        var attributes = primitive["vertexAttributes"]!.AsObject();
        var entry = manifest["assets"]!.AsArray().Single(node => node!["file"]!.GetValue<string>() ==
            attributes["file"]!.GetValue<string>())!;
        byte[] invalid = fixture[attributes["file"]!.GetValue<string>()].ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(invalid.AsSpan(8), 23);
        string invalidHash = Convert.ToHexStringLower(SHA256.HashData(invalid));
        string invalidName = invalidHash + ".gwva";
        fixture.Add(invalidName, invalid);
        foreach (var description in new[] { attributes, entry.AsObject() })
        {
            description["file"] = invalidName;
            description["sha256"] = invalidHash;
        }
        fixture["manifest.json"] = Encoding.UTF8.GetBytes(manifest.ToJsonString());
        ExpectRejected();

        Stream Open(string file) =>
            fixture.TryGetValue(file, out var bytes) ? new MemoryStream(bytes, writable: false)
                : throw new InvalidDataException("Unexpected resource name.");

        void ExpectRejected()
        {
            try
            {
                _ = CookedStaticAsset.Load(Open, 12, 0.217f);
            }
            catch (InvalidDataException)
            {
                return;
            }
            throw new InvalidOperationException("Malformed cooked prop resource was accepted.");
        }
    }

    private static Dictionary<string, byte[]> BuildFixture()
    {
        const string prefix = "WorldsYetUnseen.Client.Assets.CookedStatic.ConstructionBlock.";
        byte[] ReadResource(string name)
        {
            using var stream = typeof(CookedStaticAssetVerification).Assembly.GetManifestResourceStream(prefix + name)
                ?? throw new InvalidDataException("Missing construction proof resource.");
            using var output = new MemoryStream();
            stream.CopyTo(output);
            return output.ToArray();
        }

        var manifest = JsonNode.Parse(ReadResource("manifest.json"))!.AsObject();
        var primitives = manifest["primitives"]![0]!.AsObject();
        var geometry = primitives["geometry"]!.AsObject();
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        string geometryName = geometry["file"]!.GetValue<string>();
        files.Add(geometryName, ReadResource(geometryName));
        var entries = new JsonArray(geometry.DeepClone());

        var gwva = new byte[16 + 24 * 2 * sizeof(float)];
        "GWVA"u8.CopyTo(gwva);
        BinaryPrimitives.WriteInt32LittleEndian(gwva.AsSpan(4), 1);
        BinaryPrimitives.WriteInt32LittleEndian(gwva.AsSpan(8), 24);
        BinaryPrimitives.WriteInt32LittleEndian(gwva.AsSpan(12), 2);
        primitives["vertexAttributes"] = Add(".gwva", gwva);

        byte[] tga = [0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 1, 0, 32, 40, 63, 127, 255, 255];
        var error = TextureCooker.CookTga32(tga, new(TextureColorSpace.Srgb, TextureSemantic.Color, 1),
            new(256, 256, 256, 1, 1), out var cooked);
        if (error != TextureCookError.None || cooked is null)
            throw new InvalidOperationException("Cannot build the in-memory prop texture fixture.");
        var material = JsonNode.Parse(ReadResource(primitives["material"]!["file"]!.GetValue<string>()))!.AsObject();
        material["occlusionTextureStrength"] = .25f;
        material["textures"]!["baseColor"] = new JsonObject
        {
            ["assetId"] = cooked.AssetId,
            ["asset"] = Add(".gwtx", cooked.CanonicalBytes.ToArray()),
            ["embeddedSourceSha256"] = Convert.ToHexStringLower(SHA256.HashData(tga)),
        };
        var descriptor = Add(".gwmat", Encoding.UTF8.GetBytes(material.ToJsonString()));
        primitives["material"] = descriptor;
        manifest["materials"] = new JsonArray(descriptor.DeepClone());
        manifest["assets"] = entries;
        files.Add("manifest.json", Encoding.UTF8.GetBytes(manifest.ToJsonString()));
        return files;

        JsonObject Add(string extension, byte[] payload)
        {
            string digest = Convert.ToHexStringLower(SHA256.HashData(payload));
            string file = digest + extension;
            files.Add(file, payload);
            var entry = new JsonObject { ["file"] = file, ["sha256"] = digest, ["bytes"] = payload.Length };
            entries.Add(entry.DeepClone());
            return entry;
        }
    }

    private static void Require(bool accepted, string message)
    {
        if (!accepted)
            throw new InvalidOperationException(message);
    }
}
