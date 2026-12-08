using System.Numerics;
using Groundwork.Rendering;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

internal static class OrbitDemoPreset
{
    internal const string DisplayName = "Orbit Demo";
    internal const ulong Seed = 42;
    internal const float Pitch = -0.12f;
    internal const uint BoulderModel = 2;
    internal const uint BoulderMaterial = 2;
    internal static bool PbrEnabled => Environment.GetEnvironmentVariable("WYU_ORBIT_PBR") != "off";
    internal static bool BoulderEnabled => Environment.GetEnvironmentVariable("WYU_ORBIT_BOULDER") != "off";

    private static readonly Vector3 Sunset = Vector3.Normalize(new(0.68f, 0.18f, 0.70f));
    private static readonly Vector3 SolarTangent = Vector3.Normalize(Vector3.Cross(Sunset, Vector3.UnitY));
    internal static Vector3 SolarAxis { get; } = Vector3.Normalize(Vector3.Cross(Sunset, SolarTangent));
    internal static Quaternion SolarAxisAlignment { get; } = Quaternion.Normalize(
        new Quaternion(Vector3.Cross(Vector3.UnitX, SolarAxis), 1 + SolarAxis.X));
    private static readonly Lazy<CookedStaticMesh> LegacyNearBoulder = new(() => LegacyBoulder(0, 2_500));
    private static readonly Lazy<CookedStaticMesh> LegacyFarBoulder = new(() => LegacyBoulder(1, 500));
    private static readonly Lazy<CookedStaticMesh> NearBoulder = new(() => CookedStaticAsset.WithLegacyFallback("BoulderLod0",
        () => CookedStaticAsset.LoadProp("BoulderLod0", 2_500, 1.35f), LegacyNearBoulder));
    private static readonly Lazy<CookedStaticMesh> FarBoulder = new(() => CookedStaticAsset.WithLegacyFallback("BoulderLod1",
        () => CookedStaticAsset.LoadProp("BoulderLod1", 500, 1.35f), LegacyFarBoulder));

    internal static Vector3 SunDirection(ulong tick, double fraction)
    {
        var phase = ((double)(tick % 36_000) - ReferenceWeather.InitialTick + fraction) * (Math.Tau / 36_000);
        var (sin, cos) = Math.SinCos(phase);
        return (float)cos * Sunset + (float)sin * SolarTangent;
    }

    internal static RenderMesh LoadBoulder(int lod) => Boulder(lod).Mesh;

    internal static CookedStaticMesh LoadUnmappedBoulder(int lod) => OriginalBoulder(lod);

    internal static string BoulderDigest(int lod) => Boulder(lod).GeometrySha256;

    internal static CookedStaticMesh Boulder(int lod) => PropUvMaterials.Enabled ? PropUvMaterials.Boulder(lod) : OriginalBoulder(lod);

    private static CookedStaticMesh OriginalBoulder(int lod) => lod switch
    {
        0 => (CookedStaticAsset.UseLegacy ? LegacyNearBoulder : NearBoulder).Value,
        1 => (CookedStaticAsset.UseLegacy ? LegacyFarBoulder : FarBoulder).Value,
        _ => throw new ArgumentOutOfRangeException(nameof(lod)),
    };

    private static CookedStaticMesh LegacyBoulder(int lod, int limit) =>
        CookedStaticAsset.LoadLegacyBoulder(name => typeof(OrbitDemoPreset).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidDataException($"Missing legacy Boulder resource: {name}."),
            $"WorldsYetUnseen.Client.Assets.OrbitDemo.boulder_01_lod{lod}.bin", $"BoulderLod{lod}", limit);
}
