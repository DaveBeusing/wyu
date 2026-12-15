using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using Groundwork.Rendering;
using Groundwork.Rendering.Assets;
using Groundwork.Rendering.Materials;
using Groundwork.Rendering.Textures;

namespace WorldsYetUnseen.Client;

/// <summary>Opens bounded, content-addressed resources packaged with the client.</summary>
internal static class CookedStaticAsset
{
    private const int ManifestLimit = 32 * 1024;
    private const int MaterialLimit = 16 * 1024;
    private const int TextureLimit = 6 * 1024 * 1024;
    private const int BundleLimit = 24 * 1024 * 1024;
    private const string Prefix = "WorldsYetUnseen.Client.Assets.CookedStatic.";
    private static readonly TextureLimits TextureLimits = new(TextureLimit, TextureLimit, TextureLimit, 1024, 11);
    private static readonly TextureBinding[] Bindings =
    [
        new("baseColor", MaterialTextureSemantic.BaseColor, TextureSemantic.Color, TextureColorSpace.Srgb),
        new("emissive", MaterialTextureSemantic.Emissive, TextureSemantic.Color, TextureColorSpace.Srgb),
        new("roughness", MaterialTextureSemantic.Roughness, TextureSemantic.Data, TextureColorSpace.Linear),
        new("metallic", MaterialTextureSemantic.Metallic, TextureSemantic.Data, TextureColorSpace.Linear),
        new("ambientOcclusion", MaterialTextureSemantic.AmbientOcclusion, TextureSemantic.Data, TextureColorSpace.Linear),
        new("normal", MaterialTextureSemantic.Normal, TextureSemantic.Normal, TextureColorSpace.Linear),
    ];

    internal static bool UseLegacy => Environment.GetEnvironmentVariable("WYU_STATIC_PROP_ASSETS") == "legacy";

    internal static T WithLegacyFallback<T>(string fixture, Func<T> cooked, Lazy<T> legacy)
    {
        try
        {
            return cooked();
        }
        catch (InvalidDataException error)
        {
            Console.Error.WriteLine($"COOKED-PROP mode=fallback asset={fixture}: {error.Message}");
            return legacy.Value;
        }
    }

    internal static void Trace(string mode, string fixture, int triangles, string? digest = null)
    {
        if (Environment.GetEnvironmentVariable("WYU_STATIC_PROP_ASSETS_TRACE") == "1")
            Console.WriteLine($"COOKED-PROP mode={mode} asset={fixture} triangles={triangles} sha256={digest ?? "procedural"}");
    }

    internal static CookedStaticMesh LoadProp(string fixture, int triangleLimit, float radius)
    {
        if (fixture is not ("BoulderLod0" or "BoulderLod1" or "ConstructionBlock"))
            throw Invalid("Unknown cooked prop fixture.");
        var asset = Load(Open, triangleLimit, radius);
        if (asset.Material.Textures != MaterialTextureSet.Empty || asset.Material.Emissive != Vector3.Zero)
            throw Invalid("This prop stream does not bind PBR textures or emissive light.");
        Trace("cooked", fixture, asset.Mesh.Indices.Length / 3, asset.GeometrySha256);
        if (asset.Material.BaseColor == Vector3.One)
            return asset;
        var color = asset.Material.BaseColor;
        uint ColorByte(float channel) => (uint)MathF.Round(channel * byte.MaxValue);
        uint rgba = ColorByte(color.X) | ColorByte(color.Y) << 8 | ColorByte(color.Z) << 16 | 0xff000000;
        var colors = new uint[asset.Mesh.Positions.Length];
        Array.Fill(colors, rgba);
        var tinted = RenderMesh.Create(asset.Mesh.Positions, asset.Mesh.Indices, colors);
        WorldInspectionAssetCatalog.Copy(asset.Mesh, tinted);
        return asset with { Mesh = tinted };

        Stream Open(string filename) =>
            typeof(CookedStaticAsset).Assembly.GetManifestResourceStream(Prefix + fixture + "." + filename)
            ?? throw Invalid($"Missing cooked prop fixture resource '{fixture}/{filename}'.");
    }

    internal static CookedStaticMesh LoadLegacyBoulder(Func<string, Stream> open, string resource, string fixture, int limit)
    {
        var bytes = Read(open, resource, 16 + 3 * limit * (12 + sizeof(uint)));
        Require(bytes.Length >= 16, "Invalid legacy WORB geometry length.");
        int vertices = Int(bytes, 8);
        int indices = Int(bytes, 12);
        Require(indices is >= 3 && indices <= 3 * limit && indices % 3 == 0 && vertices is >= 3 && vertices <= indices,
            "Invalid legacy WORB geometry count.");
        var geometry = DecodeMesh(bytes, vertices, indices / 3, 1.35f);
        var digest = Convert.ToHexStringLower(SHA256.HashData(bytes));
        Trace("legacy", fixture, indices / 3, digest);
        return new(geometry, new(Vector3.One, 1, 1, 1, Vector3.Zero, 1), digest);
    }

    internal static CookedStaticMesh Load(Func<string, Stream> open, int triangleLimit, float radius)
    {
        try
        {
            var bytes = Read(open, "manifest.json", ManifestLimit);
            using var manifest = Parse(bytes);
            var root = manifest.RootElement;
            Require(root.GetProperty("version").GetInt32() == 1 &&
                root.GetProperty("importer").GetString() == "Groundwork.StaticGlbCooker" &&
                root.GetProperty("importerVersion").GetInt32() == 1, "Unsupported static asset manifest.");
            ValidateProvenance(root.GetProperty("source"));
            var settings = root.GetProperty("settings");
            Require(settings.GetProperty("coordinateSystem").GetString() == "glTF2-Y-up" &&
                settings.GetProperty("geometry").GetString() == "WORB-1" &&
                settings.GetProperty("vertexAttributes").GetString() == "GWVA-1" &&
                settings.GetProperty("pngLimit").GetInt32() == 1024, "Unsupported static asset settings.");

            var entries = root.GetProperty("assets");
            Require(entries.GetArrayLength() is >= 2 and <= 9, "Static asset catalogue exceeds the prop limit.");
            var catalog = new Dictionary<string, AssetEntry>(StringComparer.Ordinal);
            int total = 0;
            foreach (var item in entries.EnumerateArray())
            {
                var file = Describe(item);
                total += file.Length;
                Require(total <= BundleLimit && catalog.TryAdd(file.Name, file), "Duplicated or oversized asset catalogue.");
            }
            var consumed = new HashSet<string>(StringComparer.Ordinal);
            var primitives = root.GetProperty("primitives");
            Require(primitives.GetArrayLength() == 1, "A cooked prop requires exactly one primitive.");
            var primitive = primitives[0];
            Require(primitive.GetProperty("mesh").GetInt32() == 0 && primitive.GetProperty("primitive").GetInt32() == 0,
                "Unsupported prop mesh or primitive index.");
            int vertices = primitive.GetProperty("vertices").GetInt32();
            int triangles = primitive.GetProperty("triangles").GetInt32();
            Require(vertices is >= 3 and <= RenderMesh.MaximumVertexCount &&
                triangles > 0 && triangles <= triangleLimit && triangles <= RenderMesh.MaximumIndexCount / 3 &&
                vertices <= 3 * triangles,
                "Invalid prop vertex or triangle count.");
            var geometry = LoadEntry(primitive.GetProperty("geometry"), ".worb", 16 + 12 * vertices + 12 * triangles);
            var mesh = DecodeMesh(geometry.Bytes, vertices, triangles, radius);
            var attributes = primitive.GetProperty("vertexAttributes");
            CookedVertexAttributes? decodedAttributes = null;
            if (attributes.ValueKind != JsonValueKind.Null)
            {
                var sidecar = LoadEntry(attributes, ".gwva", 16 + 36 * vertices);
                var attributeError = CookedVertexAttributesReader.Read(sidecar.Bytes, sidecar.Entry.Hash, vertices,
                    new(16 + 36 * vertices, 36 * vertices, vertices), out decodedAttributes);
                Require(attributeError == CookedAssetReadError.None && decodedAttributes is not null,
                    $"Invalid GWVA vertex attributes ({attributeError}).");
                // Preserve this consumer's narrower coordinate/component bound.
                for (int offset = 16; offset < sidecar.Bytes.Length; offset += 4)
                    Require(MathF.Abs(Float(sidecar.Bytes, offset)) <= 1_000_000, "GWVA component exceeds the prop bound.");
            }

            var materials = root.GetProperty("materials");
            var materialRef = primitive.GetProperty("material");
            Require(materials.GetArrayLength() == 1 && Describe(materials[0]) == Describe(materialRef),
                "Invalid cooked prop material binding.");
            var materialData = LoadEntry(materialRef, ".gwmat", MaterialLimit);
            var materialError = CookedMaterialReader.Read(materialData.Bytes, materialData.Entry.Hash,
                new(MaterialLimit, TextureLimit), out var decodedMaterial);
            Require(materialError == CookedAssetReadError.None && decodedMaterial is not null,
                $"Invalid cooked prop material ({materialError}).");
            using var materialFile = Parse(materialData.Bytes);
            var material = materialFile.RootElement;
            Require(material.GetProperty("version").GetInt32() == 1, "Unsupported cooked prop material.");
            var maps = material.GetProperty("textures");
            Require(maps.EnumerateObject().Count() == Bindings.Length, "Invalid cooked prop texture slots.");
            var loadedMaps = new List<CookedTexture>(Bindings.Length);
            for (int index = 0; index < Bindings.Length; index++)
            {
                var binding = Bindings[index];
                var map = maps.GetProperty(binding.Name);
                if (map.ValueKind == JsonValueKind.Null)
                    continue;
                var textureFile = LoadEntry(map.GetProperty("asset"), ".gwtx", TextureLimit);
                string assetId = "sha256:" + textureFile.Entry.Hash;
                Require(map.GetProperty("assetId").GetString() == assetId &&
                    IsHash(map.GetProperty("embeddedSourceSha256").GetString()), "Invalid cooked prop texture identity.");
                var error = TextureCooker.ReadCooked(textureFile.Bytes, assetId, TextureLimits, out var cooked);
                Require(error == TextureCookError.None && cooked is not null &&
                    cooked.Semantic == binding.TextureSemantic && cooked.ColorSpace == binding.ColorSpace,
                    $"Invalid cooked prop texture envelope ({binding.Name}, {error}).");
                loadedMaps.Add(cooked!);
            }
            Require(consumed.Count == catalog.Count, "Cooked prop catalogue contains unreferenced assets.");
            // Keep the existing consumer bounds in addition to the shared strict schema.
            _ = Vector(material, "baseColor", 1);
            _ = Vector(material, "emissive", 1);
            _ = Bounded(material.GetProperty("normalStrength"), 16);
            WorldInspectionAssetCatalog.Record(mesh, new(Convert.ToHexStringLower(SHA256.HashData(bytes)),
                geometry.Entry.Hash, vertices, triangles, decodedAttributes is not null, loadedMaps.Count));
            return new CookedStaticMesh(mesh, decodedMaterial!.Descriptor, geometry.Entry.Hash)
                .WithInputs(decodedAttributes, loadedMaps.ToArray());

            (AssetEntry Entry, byte[] Bytes) LoadEntry(JsonElement reference, string suffix, int maxLength)
            {
                var file = Describe(reference);
                Require(file.Name.EndsWith(suffix, StringComparison.Ordinal) && file.Length <= maxLength &&
                    catalog.TryGetValue(file.Name, out var declared) && file == declared, "Invalid cooked prop asset reference.");
                var payload = Read(open, file.Name, file.Length);
                Require(payload.Length == file.Length &&
                    Convert.ToHexStringLower(SHA256.HashData(payload)) == file.Hash, "Cooked prop asset hash or size mismatch.");
                consumed.Add(file.Name);
                return (file, payload);
            }
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or KeyNotFoundException or
            ArgumentException or FormatException or EndOfStreamException)
        {
            throw new InvalidDataException("Invalid cooked prop bundle.", error);
        }
    }

    private static RenderMesh DecodeMesh(ReadOnlySpan<byte> bytes, int vertices, int triangles, float radius)
    {
        int indexCount = 3 * triangles;
        Require(bytes.Length == 16 + 12 * vertices + 4 * indexCount && bytes[..4].SequenceEqual("WORB"u8) &&
            Int(bytes, 4) == 1 && Int(bytes, 8) == vertices && Int(bytes, 12) == indexCount, "Invalid WORB geometry header.");
        var positions = new Vector3[vertices];
        var indices = new uint[indexCount];
        int offset = 16;
        for (int index = 0; index < positions.Length; index++, offset += 12)
        {
            var value = new Vector3(Float(bytes, offset), Float(bytes, offset + 4), Float(bytes, offset + 8));
            float size = value.LengthSquared();
            Require(float.IsFinite(size) && size <= radius * radius, "Cooked prop vertex exceeds the render radius.");
            positions[index] = value;
        }
        for (int index = 0; index < indices.Length; index++, offset += 4)
        {
            uint value = BinaryPrimitives.ReadUInt32LittleEndian(bytes[offset..]);
            Require(value < vertices, "Cooked prop contains an out-of-range triangle index.");
            indices[index] = value;
        }
        return RenderMesh.Create(positions, indices);
    }

    private static byte[] Read(Func<string, Stream> open, string name, int limit)
    {
        using var stream = open(name);
        Require(stream.Length is > 0 && stream.Length <= limit, "Cooked asset exceeds its admitted resource size.");
        byte[] bytes = new byte[(int)stream.Length];
        stream.ReadExactly(bytes);
        Require(stream.ReadByte() == -1, "Cooked resource length changed while reading.");
        return bytes;
    }

    private static JsonDocument Parse(byte[] bytes) =>
        JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 16, AllowDuplicateProperties = false });

    private static AssetEntry Describe(JsonElement item)
    {
        string hash = item.GetProperty("sha256").GetString() ?? "";
        string name = item.GetProperty("file").GetString() ?? "";
        int length = item.GetProperty("bytes").GetInt32();
        Require(IsHash(hash) && name.Length > 64 && name.AsSpan(0, 64).SequenceEqual(hash) &&
            name[64..] is ".worb" or ".gwva" or ".gwmat" or ".gwtx" && length is > 0 and <= TextureLimit,
            "Invalid content-addressed prop asset name or length.");
        return new(name, hash, length);
    }

    private static void ValidateProvenance(JsonElement source)
    {
        Require(IsHash(source.GetProperty("sha256").GetString()) &&
            IsProvenanceText(source.GetProperty("identity").GetString(), 512) &&
            IsProvenanceText(source.GetProperty("licenseExpression").GetString(), 128),
            "Missing cooked prop source identity or license.");
    }

    private static bool IsProvenanceText(string? value, int limit) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= limit && !value.Any(char.IsControl);

    private static bool IsHash(string? value) =>
        value is { Length: 64 } && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static Vector3 Vector(JsonElement item, string name, float max)
    {
        var value = item.GetProperty(name);
        Require(value.GetArrayLength() == 3, "Expected a bounded material RGB factor.");
        return new(Bounded(value[0], max), Bounded(value[1], max), Bounded(value[2], max));
    }

    private static float Unit(JsonElement item, string name) => Bounded(item.GetProperty(name), 1);

    private static float Bounded(JsonElement value, float maximum)
    {
        float number = value.GetSingle();
        Require(float.IsFinite(number) && number >= 0 && number <= maximum, "Invalid cooked prop material factor.");
        return number;
    }

    private static int Int(ReadOnlySpan<byte> bytes, int offset) => BinaryPrimitives.ReadInt32LittleEndian(bytes[offset..]);
    private static float Float(ReadOnlySpan<byte> bytes, int offset) => BinaryPrimitives.ReadSingleLittleEndian(bytes[offset..]);

    private static void Require(bool valid, string message)
    {
        if (!valid)
            throw Invalid(message);
    }

    private static InvalidDataException Invalid(string message) => new(message);
    private readonly record struct AssetEntry(string Name, string Hash, int Length);
    private readonly record struct TextureBinding(string Name, MaterialTextureSemantic MaterialSemantic,
        TextureSemantic TextureSemantic, TextureColorSpace ColorSpace);
}

internal sealed record CookedStaticMesh(RenderMesh Mesh, PbrMaterialDescriptor Material, string GeometrySha256)
{
    private CookedTexture[] _maps = [];
    internal CookedVertexAttributes? Attributes { get; init; }
    internal ReadOnlySpan<CookedTexture> Maps => _maps;
    internal CookedStaticMesh WithInputs(CookedVertexAttributes? attributes, ReadOnlySpan<CookedTexture> maps) =>
        this with { Attributes = attributes, _maps = maps.ToArray() };
}
