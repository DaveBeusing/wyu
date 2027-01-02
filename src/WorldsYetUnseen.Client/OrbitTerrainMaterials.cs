using System.Numerics;
using System.Text.Json;
using Groundwork.Rendering.D3D12;
using Groundwork.Rendering.Materials;
using Groundwork.Rendering.Textures;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

internal sealed class OrbitTerrainMaterials
{
    static OrbitTerrainMaterials() { }
    internal const ushort OrbitalMarkerMaterial = 3;
    // Complete terrain mip tails, trilinear filtering and at most two projection planes. On by default: with a single level,
    // ochre stone turns into single light and dark pixels from about 60 m on. WYU_TERRAIN_FILTERING=off restores that level.
    internal static readonly bool FilteringRequested = IsFilteringRequested(Environment.GetEnvironmentVariable("WYU_TERRAIN_FILTERING"));

    internal static bool IsFilteringRequested(string? value) => value is not ("off" or "0");

    // Startup preview for the textured Far Horizon world: gravel instead of Rocks Ground 05 on ochre stone.
    internal static readonly bool GravelRequested = IsGravelRequested(Environment.GetEnvironmentVariable("WYU_GRAVEL_GROUND"));

    internal static bool IsGravelRequested(string? value) => value == "1";

    private const string OrbitAssets = "WorldsYetUnseen.Client.Assets.OrbitDemo.";
    private const string GravelAssets = "WorldsYetUnseen.Client.Assets.GravelGround.";
    /// <summary>Mean color of the rock maps, which cover most of the ground.</summary>
    internal static readonly Vector3 RockColor = new(0.33f, 0.25f, 0.17f);

    private const string ManifestName = "manifest.json";
    private const int MapsPerMaterial = 3;
    internal static readonly int MapCount = 2 * MapsPerMaterial + (PropUvMaterials.Enabled ? MapsPerMaterial : 0) + (TreeUvMaterials.Enabled ? MapsPerMaterial : 0);
    internal const int RetryFrameInterval = 16;
    internal static readonly int MaximumPreparationFrames = (MapCount * 2 + 1) * RetryFrameInterval;
    private const int MaximumCookedBytes = 2 * 1024 * 1024;
    private const int MaximumManifestBytes = 16 * 1024;
    private const int NativeBytesPerMap = 1536 * 1024;
    private const int CoarseBytesPerMap = 256 * 1024;
    private static readonly D3D12TextureMipPolicy MipPolicy = new(0, 2, 16, 24);
    private const int MaterialConstantsHeadroom = 1024 * 1024;
    private static readonly TextureLimits CookLimits = new(MaximumCookedBytes, MaximumCookedBytes,
        MaximumCookedBytes, 512, 10);

    private readonly MaterialPalette _palette;
    private readonly D3D12TextureTarget[] _targets;
    private readonly CookedTexture[] _maps;
    private readonly PropMaterialPalette? _propPalette;
    private PropMaterialPalette? _publishedPropPalette;
    private bool _publishedPropTextures;
    private MaterialPalette? _pressurePalette;
    private D3D12TextureTarget[]? _pressureTargets;

    private OrbitTerrainMaterials(MaterialPalette palette, D3D12TextureTarget[] targets, CookedTexture[] maps, PropMaterialPalette? props = null)
    {
        _palette = palette;
        _targets = targets;
        _maps = maps;
        _propPalette = props;
    }

    internal static OrbitTerrainMaterials Load() => LoadWithPropMaterials(PropUvMaterials.Enabled, TreeUvMaterials.Enabled);

    internal static OrbitTerrainMaterials LoadWithPropMaterials(bool propMaterials, bool treeMaterials = false, bool gravel = false)
    {
        if (treeMaterials && !propMaterials)
            throw new InvalidOperationException("Tree atlas materials require the existing prop UV route.");
        using var manifest = ReadManifest(OrbitAssets);
        using var gravelManifest = gravel ? ReadManifest(GravelAssets) : null;
        var entries = ReadEntries(manifest);
        var assets = OrbitAssets;
        var targets = new D3D12TextureTarget[2 * MapsPerMaterial + (propMaterials ? MapsPerMaterial : 0) + (treeMaterials ? MapsPerMaterial : 0)];
        var maps = new CookedTexture[targets.Length];
        var scratch = new byte[MaximumCookedBytes];
        var rock = LoadMaterial(ReferenceTerrainMaterial.Basalt, "rock_01", RockColor, 0);
        if (gravelManifest is not null)
            (assets, entries) = (GravelAssets, ReadEntries(gravelManifest));
        var scree = gravel
            ? LoadMaterial(ReferenceTerrainMaterial.OchreStone, "gravel", new(0.21f, 0.18f, 0.15f), MapsPerMaterial)
            : LoadMaterial(ReferenceTerrainMaterial.OchreStone, "rocks_ground_05", new(0.43f, 0.32f, 0.20f), MapsPerMaterial);
        var marker = new MaterialPaletteEntry(OrbitalMarkerMaterial,
            new(Vector3.Zero, 0, 1, 1, new(1f, 0.9f, 0.1f), 0));
        PropMaterialPalette? props = null;
        if (propMaterials)
        {
            // The geometry-only GLB wrapper has glTF's default metallic=1, not a rock surface.
            // Bind the declared nonmetallic Rock 01 material; its albedo map carries the color.
            var descriptor = new PbrMaterialDescriptor(Vector3.One, 0, .8f, 1, Vector3.Zero, 1,
                rock.Descriptor.Textures);
            props = treeMaterials
                ? new(1, [new(PropUvMaterials.MaterialKey, descriptor), TreeCutoutMaterials.PaletteEntry()])
                : new(1, [new(PropUvMaterials.MaterialKey, descriptor)]);
            // Immutable cooked pixels are shared on the CPU; each domain reserves its own native binding.
            for (var index = 0; index < MapsPerMaterial; index++)
            {
                maps[2 * MapsPerMaterial + index] = maps[index];
                var original = targets[index];
                targets[2 * MapsPerMaterial + index] = original with
                {
                    Slot = D3D12TextureSlot.ForProp(PropUvMaterials.MaterialKey, original.Slot.Semantic),
                };
            }
        }
        if (treeMaterials)
        {
            var treeMaps = TreeAtlas.Maps;
            MaterialTextureSemantic[] semantics = [MaterialTextureSemantic.BaseColor, MaterialTextureSemantic.Normal, MaterialTextureSemantic.Roughness];
            for (int index = 0; index < MapsPerMaterial; index++)
            {
                int output = 3 * MapsPerMaterial + index;
                maps[output] = treeMaps[index];
                targets[output] = new(D3D12TextureSlot.ForProp(TreeUvMaterials.MaterialKey, semantics[index]), 1,
                    new(semantics[index], treeMaps[index].AssetId));
            }
        }
        return new(new MaterialPalette(1, [rock, scree, marker]), targets, maps, props);

        MaterialPaletteEntry LoadMaterial(ReferenceTerrainMaterial id, string name, Vector3 fallback, int start)
        {
            var baseColor = LoadMap(id, name + "_diff.gwtx", MaterialTextureSemantic.BaseColor,
                TextureSemantic.Color, TextureColorSpace.Srgb, start);
            var normal = LoadMap(id, name + "_normal.gwtx", MaterialTextureSemantic.Normal,
                TextureSemantic.Normal, TextureColorSpace.Linear, start + 1);
            var roughness = LoadMap(id, name + "_rough.gwtx", MaterialTextureSemantic.Roughness,
                TextureSemantic.Data, TextureColorSpace.Linear, start + 2);
            return new((ushort)id, new(fallback, 0, 0.8f, 1, Vector3.Zero, 0.8f,
                new MaterialTextureSet(baseColor: baseColor, roughness: roughness, normal: normal)));
        }

        MaterialTextureReference LoadMap(ReferenceTerrainMaterial id, string name,
            MaterialTextureSemantic materialSemantic, TextureSemantic textureSemantic, TextureColorSpace colorSpace, int index)
        {
            var digest = FindDigest(entries, name);
            using var source = Open(assets, name);
            if (source.Length is <= 0 or > MaximumCookedBytes)
                throw new InvalidDataException($"Invalid Orbit texture size: {name}.");
            var bytes = scratch.AsSpan(0, (int)source.Length);
            source.ReadExactly(bytes);
            var error = TextureCooker.ReadCooked(bytes, "sha256:" + digest, CookLimits, out var texture);
            if (error != TextureCookError.None)
                throw new InvalidDataException($"Orbit texture failed validation: {name} ({error}).");
            if (texture is not { Format: TextureFormat.Rgba8, Width: 512, Height: 512 } ||
                texture.Semantic != textureSemantic || texture.ColorSpace != colorSpace || texture.Mips.Length != 10)
                throw new InvalidDataException($"Orbit texture has unexpected metadata: {name}.");

            var reference = new MaterialTextureReference(materialSemantic, texture.AssetId);
            maps[index] = texture;
            targets[index] = new(new((ushort)id, materialSemantic), 1, reference);
            return reference;
        }
    }

    internal D3D12TextureHandoff CreateStream(bool pressure = false)
    {
        // The render owner admits one copy at a time. Keep one extra slot for
        // a superseded cut's copy while its fence retires.
        var slots = _targets.Length + 1;
        _pressurePalette = null;
        _pressureTargets = null;
        if (!pressure)
            return new(new(_targets.Length, slots, slots * MaximumCookedBytes, 0, slots * MaximumCookedBytes,
                slots * NativeBytesPerMap, slots * NativeBytesPerMap + MaterialConstantsHeadroom, slots));

        var extra = R09IndependentTexturePressure.Credit;
        return new(new(_targets.Length + 1, slots + 1, slots * MaximumCookedBytes + extra.SourceBytes,
            extra.ScratchBytes, slots * MaximumCookedBytes + extra.PayloadBytes,
            slots * NativeBytesPerMap + extra.StagingBytes,
            slots * NativeBytesPerMap + MaterialConstantsHeadroom + extra.NativeBytes, slots + 1));
    }

    internal bool PublishPressureTarget(D3D12TextureHandoff stream, D3D12TextureView view, D3D12TextureTarget? target)
    {
        // Preserve every production entry and its existing texture target sequence.
        // The pressure ID does not occur in the Orbit terrain geometry.
        var revision = checked((_pressurePalette?.VisualRevision ?? _palette.VisualRevision) + 1);
        var entries = _palette.Entries.ToArray();
        var targets = _targets;
        if (target is { } extra)
        {
            if (extra.Slot.Material != ushort.MaxValue || entries.Any(entry => entry.MaterialId == extra.Slot.Material))
                throw new InvalidOperationException("The Orbit pressure copy must use its reserved material ID.");
            var descriptor = new PbrMaterialDescriptor(Vector3.Zero, 0, 1, 1, Vector3.Zero, 0,
                new MaterialTextureSet(baseColor: extra.Reference));
            entries = [..entries, new(extra.Slot.Material, descriptor)];
            targets = [.._targets, extra];
        }
        var palette = new MaterialPalette(revision, entries);
        if (!PublishCombined(stream, view, palette, targets, texturesEnabled: true))
            return false;
        _pressurePalette = palette;
        _pressureTargets = targets;
        return true;
    }

    // The decoded maps and target sequences remain fixed for this session.
    // Groundwork carries exact residents on a same-epoch cut and coalesces their requests.
    internal enum Scheduling { Scheduled, Retry, Stopped }

    internal bool IsResident(D3D12TextureHandoff stream, D3D12TextureView view, bool orbital)
    {
        var targetMip = orbital ? MipPolicy.CoarseMip : MipPolicy.FineMip;
        foreach (var target in _targets)
        {
            if (!stream.TryReadResidency(view, target, out var residency) || residency.ResidentMip != targetMip)
                return false;
        }
        return true;
    }

    internal MaterialPalette CreatePalette(ulong revision, bool texturesEnabled)
    {
        if (texturesEnabled)
            return new(revision, _palette.Entries);

        var entries = _palette.Entries.ToArray();
        for (var i = 0; i < entries.Length; i++)
        {
            var material = entries[i].Descriptor;
            entries[i] = entries[i] with
            {
                Descriptor = new(material.BaseColor, material.Metallic, material.Roughness, material.AmbientOcclusion,
                    material.Emissive, material.NormalStrength),
            };
        }
        return new(revision, entries);
    }

    internal bool PublishPalette(D3D12TextureHandoff stream, D3D12TextureView view, MaterialPalette? palette,
        bool texturesEnabled)
    {
        var targets = (palette is null ? _pressureTargets : null) ?? _targets;
        return PublishCombined(stream, view, palette ?? _pressurePalette ?? _palette,
            texturesEnabled ? targets : [], texturesEnabled);
    }

    // A filtered map uploads every level from its tier down. Row padding and 64 KiB placement must fit the existing credit.
    internal void VerifyFilteredTierBudgets()
    {
        foreach (var map in _maps)
        {
            Require(MipPolicy.FineMip, NativeBytesPerMap);
            Require(MipPolicy.CoarseMip, CoarseBytesPerMap);

            void Require(int firstMip, int credit)
            {
                const int rowAlignment = 256, levelAlignment = 512, allocationAlignment = 64 * 1024;
                var staging = 0;
                foreach (var mip in map.Mips[firstMip..])
                {
                    var rows = mip.ByteLength / mip.RowBytes;
                    staging = Align(staging, levelAlignment) + Align(mip.RowBytes, rowAlignment) * rows;
                }
                if (Align(staging, allocationAlignment) > credit || staging > MaximumCookedBytes)
                    throw new InvalidOperationException($"A filtered texture tail exceeds its credit at mip {firstMip}.");
            }
        }

        static int Align(int value, int alignment) => (value + alignment - 1) & -alignment;
    }

    internal ReadOnlySpan<D3D12TextureTarget> Targets => _targets;
    internal ReadOnlySpan<CookedTexture> Maps => _maps;
    internal PropMaterialPalette? PropPalette => _propPalette;

    private bool PublishCombined(D3D12TextureHandoff stream, D3D12TextureView view, MaterialPalette terrain,
        ReadOnlySpan<D3D12TextureTarget> targets, bool texturesEnabled)
    {
        if (_propPalette is null)
            return stream.PublishTerrainAppearance(view, terrain, targets);
        if (_publishedPropPalette is null || _publishedPropPalette.VisualRevision != terrain.VisualRevision ||
            _publishedPropTextures != texturesEnabled)
        {
            var entries = _propPalette.Entries.ToArray();
            if (!texturesEnabled)
                for (var index = 0; index < entries.Length; index++)
                {
                    var material = entries[index].Descriptor;
                    entries[index] = entries[index] with
                    {
                        Descriptor = new(material.BaseColor, material.Metallic, material.Roughness,
                            material.AmbientOcclusion, material.Emissive, material.NormalStrength,
                            occlusionTextureStrength: material.OcclusionTextureStrength),
                    };
                }
            _publishedPropPalette = new(terrain.VisualRevision, entries);
            _publishedPropTextures = texturesEnabled;
        }
        return stream.PublishMaterials(view, terrain, _publishedPropPalette, targets);
    }

    internal Scheduling Publish(D3D12TextureHandoff stream, D3D12TextureView view, bool orbital,
        MaterialPalette? palette, bool texturesEnabled)
    {
        if (!PublishPalette(stream, view, palette, texturesEnabled))
            return Scheduling.Stopped;
        if (!texturesEnabled)
            return Scheduling.Scheduled;
        // Coarse backing comes first on both renderers. The fixed orbit proxy
        // stays coarse, while the walking renderer promotes each resident map.
        var distance = orbital ? MipPolicy.DemoteBeyond : 0;
        var targetMip = orbital ? MipPolicy.CoarseMip : MipPolicy.FineMip;
        var pending = false;
        for (var index = 0; index < _targets.Length; index++)
        {
            var target = _targets[index];
            if (stream.TryReadResidency(view, target, out var residency) && residency.ResidentMip == targetMip)
                continue;

            var map = _maps[index];
            var bytes = map.CanonicalBytes.Length;
            var fine = new D3D12TextureReservation(bytes, 0, bytes, NativeBytesPerMap, NativeBytesPerMap);
            var coarse = fine with { StagingBytes = CoarseBytesPerMap, NativeBytes = CoarseBytesPerMap };
            var result = stream.TryRequestTier(view, target, MipPolicy, distance, fine, coarse, out var ticket);
            if (result == D3D12TextureResult.Unavailable)
                continue;
            pending = true;
            if (result is D3D12TextureResult.Coalesced or D3D12TextureResult.Quota)
                continue;
            if (result != D3D12TextureResult.Accepted || stream.TryComplete(ticket, map) != D3D12TextureResult.Accepted)
                return Scheduling.Stopped;
        }
        return pending ? Scheduling.Retry : Scheduling.Scheduled;
    }

    private static Stream Open(string prefix, string name) =>
        typeof(OrbitTerrainMaterials).Assembly.GetManifestResourceStream(prefix + name)
        ?? throw new InvalidDataException($"Missing Orbit terrain resource: {name}.");

    private static JsonElement ReadEntries(JsonDocument manifest) =>
        TryReadManifestProperty(manifest.RootElement, "assets", out var entries) && entries.ValueKind == JsonValueKind.Array
            ? entries
            : throw new InvalidDataException($"Invalid Orbit texture manifest {ManifestName}: expected an assets list.");

    private static JsonDocument ReadManifest(string prefix)
    {
        using var stream = Open(prefix, ManifestName);
        if (stream.Length is <= 0 or > MaximumManifestBytes)
            throw new InvalidDataException($"Invalid Orbit texture manifest size: {ManifestName}.");

        try
        {
            return JsonDocument.Parse(stream);
        }
        catch (JsonException error)
        {
            throw new InvalidDataException($"Invalid Orbit texture manifest {ManifestName}: malformed JSON.", error);
        }
    }

    private static string FindDigest(JsonElement entries, string name)
    {
        string? digest = null;
        foreach (var entry in entries.EnumerateArray())
        {
            if (!TryReadManifestProperty(entry, "file", out var file) ||
                file.ValueKind != JsonValueKind.String)
                throw new InvalidDataException($"Invalid Orbit texture manifest {ManifestName}: asset entry has no file name.");
            if (!string.Equals(ReadManifestText(file, "file"), name, StringComparison.Ordinal))
                continue;
            if (digest is not null)
                throw new InvalidDataException($"Duplicate Orbit texture manifest entry: {name}.");
            digest = TryReadManifestProperty(entry, "cookedSha256", out var hash) && hash.ValueKind == JsonValueKind.String
                ? ReadManifestText(hash, $"digest for {name}") : null;
            if (digest is not { Length: 64 } || !digest.All(char.IsAsciiHexDigit))
                throw new InvalidDataException($"Invalid Orbit texture manifest digest: {name}.");
        }
        return digest ?? throw new InvalidDataException($"Missing Orbit texture manifest entry: {name}.");
    }

    private static bool TryReadManifestProperty(JsonElement element, string name, out JsonElement value)
    {
        value = default;
        try
        {
            return element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out value);
        }
        catch (InvalidOperationException error)
        {
            throw new InvalidDataException($"Invalid Orbit texture manifest {ManifestName}: malformed property name.", error);
        }
    }

    private static string? ReadManifestText(JsonElement element, string field)
    {
        try
        {
            return element.GetString();
        }
        catch (InvalidOperationException error)
        {
            throw new InvalidDataException($"Invalid Orbit texture manifest {ManifestName}: malformed {field} text.", error);
        }
    }
}
