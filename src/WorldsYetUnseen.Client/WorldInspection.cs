using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using Groundwork.Voxels;
using Groundwork.Core;

namespace WorldsYetUnseen.Client;

internal enum WorldInspectionState { Ready, InvalidPoint, CoverageUnavailable, PublicationChanged, BudgetHeld, InitialOverlap, NoSurface, InvalidQuery }
internal sealed record WorldInspectionAsset(string ManifestSha256, string GeometrySha256, int Vertices,
    int Triangles, bool VertexAttributes, int TextureMaps);
internal sealed record WorldInspectionAssets(string State, ImmutableArray<WorldInspectionAsset> Entries, int? BindingCount = 0)
{
    internal static WorldInspectionAssets Unavailable { get; } = new("unavailable", []);
}
internal sealed record WorldInspectionSnapshot(PlanetDescriptor World, string Profile, PlanetVector RequestedPoint,
    string? Biome, ulong? TerrainRevision, WorldInspectionState State, VolumeQueryStatus? CollisionStatus,
    PlanetVector? SurfacePoint, ushort? Material, int? Stride, bool Transition, WorldInspectionAssets Assets)
{
    internal PlanetVector? QueryStart { get; init; }
    internal PlanetVector? QueryEnd { get; init; }
}

// Captures from a caller-owned immutable lease. No lease acquisition, Core publication,
// terrain admission, asset loading or file I/O occurs in this helper.
internal static class WorldInspection
{
    internal const int MaximumFixtureBytes = 16 * 1024;
    private const int MaximumMeshes = 64;

    internal static bool ValidPoint(PlanetDescriptor world, PlanetVector point)
    {
        var radius = Math.Sqrt(point.X * point.X + point.Y * point.Y + point.Z * point.Z);
        return double.IsFinite(radius) && radius >= 1 && radius <= world.RadiusMeters + 1024;
    }

    // Normal acquisition services existing coordinator housekeeping. It does not
    // publish a committed world root or request new density/mesh/brick work.
    internal static WorldInspectionSnapshot ReadCurrent(VolumeStreamingCoordinator terrain, WorldPublicationPorts ports,
        PlanetDescriptor world, string profile, PlanetVector point, string? biome, VolumePublicationInfo expected,
        WorldInspectionAssets assets, PlanetVector? rayStart = null, PlanetVector? rayEnd = null)
    {
        if (!ValidPoint(world, point)) return Capture(world, profile, point, biome, null, expected, assets, rayStart, rayEnd);
        var before = ports.Committed.Read();
        if (before.Root is not VolumeWorldRoot root || root.Terrain != expected)
            return Capture(world, profile, point, biome, null, expected, assets, rayStart, rayEnd) with
                { State = expected.Generation == 0 ? WorldInspectionState.CoverageUnavailable : WorldInspectionState.PublicationChanged };
        using var lease = terrain.TryRead();
        var statistics = terrain.Statistics;
        var available = lease is not null && lease.Info == expected && !statistics.Stopped &&
            !statistics.MovementHeld && terrain.View == expected.View;
        var snapshot = Capture(world, profile, point, biome, available ? lease : null, expected, assets, rayStart, rayEnd);
        var after = ports.Committed.Read();
        return before.Stamp == after.Stamp && ReferenceEquals(before.Root, after.Root) ? snapshot :
            snapshot with { State = WorldInspectionState.PublicationChanged, SurfacePoint = null,
                Material = null, Stride = null, Transition = false, CollisionStatus = null };
    }

    internal static WorldInspectionSnapshot Capture(PlanetDescriptor world, string profile, PlanetVector point,
        string? biome, VolumeStreamingLease? lease, VolumePublicationInfo expected, WorldInspectionAssets assets,
        PlanetVector? rayStart = null, PlanetVector? rayEnd = null, VolumeQueryLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (profile.Length is < 1 or > 64 || biome?.Length > 64)
            throw new ArgumentException("Inspection labels exceed their bounds.");
        PlanetVector? queryStart = null, queryEnd = null;
        WorldInspectionSnapshot Result(WorldInspectionState state, VolumeQueryStatus? collision = null) =>
            new(world, profile, point, biome, expected.Generation == 0 ? null : expected.TerrainRevision,
                state, collision, null, null, null, false, assets) { QueryStart = queryStart, QueryEnd = queryEnd };
        if (!ValidPoint(world, point)) return Result(WorldInspectionState.InvalidPoint);
        var radius = Math.Sqrt(point.X * point.X + point.Y * point.Y + point.Z * point.Z);
        var up = new PlanetVector(point.X * 2 / radius, point.Y * 2 / radius, point.Z * 2 / radius);
        var start = rayStart ?? new(point.X + up.X, point.Y + up.Y, point.Z + up.Z);
        var end = rayEnd ?? new(point.X - up.X, point.Y - up.Y, point.Z - up.Z);
        if (!Finite(start) || !Finite(end) || rayStart.HasValue != rayEnd.HasValue) return Result(WorldInspectionState.InvalidPoint);
        queryStart = start; queryEnd = end;
        if (lease is null) return Result(WorldInspectionState.CoverageUnavailable);
        if (expected.Generation == 0 || lease.Info != expected) return Result(WorldInspectionState.PublicationChanged);
        Span<VolumeRayHit> hits = stackalloc VolumeRayHit[8];
        var result = lease.Raycast(start, end, hits, limits);
        if (result.Terrain != expected || lease.Info != expected) return Result(WorldInspectionState.PublicationChanged);
        if (result.Status != VolumeQueryStatus.Contact || result.Count == 0)
            return Result(result.Status switch
            {
                VolumeQueryStatus.Clear => WorldInspectionState.NoSurface,
                VolumeQueryStatus.CoverageUnavailable => WorldInspectionState.CoverageUnavailable,
                VolumeQueryStatus.BudgetExceeded => WorldInspectionState.BudgetHeld,
                VolumeQueryStatus.InitialOverlap => WorldInspectionState.InitialOverlap,
                _ => WorldInspectionState.InvalidQuery,
            }, result.Status);
        var hit = hits[0];
        var stride = hit.IsTransition ? null : PublishedStride(lease, world, hit.Position);
        return new(world, profile, point, biome, expected.TerrainRevision, WorldInspectionState.Ready,
            result.Status, hit.Position, hit.Material, stride, hit.IsTransition, assets) { QueryStart = start, QueryEnd = end };
    }

    private static int? PublishedStride(VolumeStreamingLease lease, PlanetDescriptor world, PlanetVector point)
    {
        var brick = world.SampleAt(point).Vertex.Locate().Brick;
        var meshes = lease.Meshes;
        if (meshes.Length > MaximumMeshes) return null;
        int? found = null;
        foreach (var mesh in meshes)
        {
            if (mesh.Descriptor != world || mesh.TerrainRevision != lease.Info.TerrainRevision ||
                !string.Equals(mesh.PlanIdentity, lease.Info.PlanIdentity, StringComparison.Ordinal)) return null;
            var minimum = mesh.Origin.Locate().Brick;
            var x = brick.X - minimum.X; var y = brick.Y - minimum.Y; var z = brick.Z - minimum.Z;
            if (x is < 0 or > 1 || y is < 0 or > 1 || z is < 0 or > 1) continue;
            var slot = (int)(x | y << 1 | z << 2);
            var stride = (mesh.LodMask & 1 << slot) == 0 ? 1 : 2;
            if (found is { } previous && previous != stride) return null;
            found = stride;
        }
        return found;
    }

    internal static string Describe(WorldInspectionSnapshot snapshot)
    {
        static string Point(PlanetVector p) => FormattableString.Invariant($"{Clean(p.X):R}, {Clean(p.Y):R}, {Clean(p.Z):R}");
        var revision = snapshot.TerrainRevision?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "unavailable";
        var status = snapshot.State switch
        {
            WorldInspectionState.Ready => "Contact",
            WorldInspectionState.InvalidPoint => "Coordinates outside world",
            WorldInspectionState.PublicationChanged => "Published view changed; inspect again",
            WorldInspectionState.CoverageUnavailable => "Coverage unavailable",
            WorldInspectionState.BudgetHeld => "Query budget held",
            WorldInspectionState.InitialOverlap => "Query starts inside terrain",
            WorldInspectionState.NoSurface => "No surface in query range",
            _ => "Query unavailable",
        };
        var surface = snapshot.SurfacePoint is { } hit ? Point(hit) : "unavailable";
        var material = snapshot.Material is { } value ? value.ToString(System.Globalization.CultureInfo.InvariantCulture) : "unavailable";
        var lod = snapshot.Transition ? "transition" : snapshot.Stride is { } stride ? $"stride {stride}" : "unavailable";
        var assets = snapshot.Assets.State == "available" ? $"{snapshot.Assets.Entries.Length} consumed cooked manifests" : snapshot.Assets.State;
        return FormattableString.Invariant($"Inspector · {snapshot.Profile}\nSeed {snapshot.World.Seed} · revision {revision}\nPoint {Point(snapshot.RequestedPoint)}\nBiome {snapshot.Biome ?? "unavailable"} · {status}\nSurface {surface}\nMaterial {material} · LOD {lod}\nDecorative assets {assets}\ninspect export <route> · this snapshot");
    }

    internal static bool ValidRoute(string route) => route.Length is >= 1 and <= 24 &&
        route.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-');

    internal static byte[] Serialize(WorldInspectionSnapshot snapshot, string route)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (!ValidRoute(route) || !ValidPoint(snapshot.World, snapshot.RequestedPoint) ||
            snapshot.Profile.Length is < 1 or > 64 || snapshot.Biome?.Length > 64 ||
            !Enum.IsDefined(snapshot.State) || snapshot.CollisionStatus is { } collision && !Enum.IsDefined(collision) ||
            snapshot.Assets.State is not ("available" or "partial" or "unavailable" or "metadata-limit") ||
            snapshot.Assets.BindingCount is < 0 or > 16 || snapshot.Assets.Entries.IsDefault || snapshot.Assets.Entries.Length > 16)
            throw new ArgumentException("Invalid bounded inspection fixture.");
        foreach (var asset in snapshot.Assets.Entries)
            if (!Digest(asset.ManifestSha256) || !Digest(asset.GeometrySha256) || asset.Vertices < 3 ||
                asset.Triangles < 1 || asset.TextureMaps is < 0 or > 6)
                throw new ArgumentException("Invalid inspection asset metadata.");
        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WriteNumber("schema", 1); json.WriteString("route", route);
            json.WriteString("worldId", snapshot.World.WorldId); json.WriteString("planetId", snapshot.World.PlanetId);
            json.WriteNumber("seed", snapshot.World.Seed); json.WriteString("profile", snapshot.Profile);
            json.WriteNumber("generatorVersion", snapshot.World.GeneratorVersion);
            json.WriteNumber("terrainSchemaVersion", snapshot.World.TerrainSchemaVersion);
            json.WriteNumber("materialCatalogVersion", snapshot.World.MaterialCatalogVersion);
            json.WriteString("recipeSha256", snapshot.World.ParameterSha256);
            WritePoint(json, "point", snapshot.RequestedPoint);
            if (snapshot.QueryStart is { } start) WritePoint(json, "queryStart", start); else json.WriteNull("queryStart");
            if (snapshot.QueryEnd is { } end) WritePoint(json, "queryEnd", end); else json.WriteNull("queryEnd");
            json.WriteString("biome", snapshot.Biome);
            if (snapshot.TerrainRevision is { } revision) json.WriteNumber("terrainRevision", revision); else json.WriteNull("terrainRevision");
            json.WriteString("state", snapshot.State.ToString()); json.WriteString("collision", snapshot.CollisionStatus?.ToString());
            if (snapshot.SurfacePoint is { } surface) WritePoint(json, "surface", surface); else json.WriteNull("surface");
            if (snapshot.Material is { } material) json.WriteNumber("material", material); else json.WriteNull("material");
            if (snapshot.Stride is { } stride) json.WriteNumber("stride", stride); else json.WriteNull("stride");
            json.WriteBoolean("transition", snapshot.Transition);
            json.WriteString("assetScope", "current-decorative-props"); json.WriteString("assetState", snapshot.Assets.State);
            if (snapshot.Assets.BindingCount is { } bindings) json.WriteNumber("assetBindings", bindings); else json.WriteNull("assetBindings");
            json.WriteStartArray("assets");
            foreach (var asset in snapshot.Assets.Entries.OrderBy(x => x.ManifestSha256, StringComparer.Ordinal))
            {
                json.WriteStartObject(); json.WriteString("manifestSha256", asset.ManifestSha256);
                json.WriteString("geometrySha256", asset.GeometrySha256); json.WriteNumber("vertices", asset.Vertices);
                json.WriteNumber("triangles", asset.Triangles); json.WriteBoolean("vertexAttributes", asset.VertexAttributes);
                json.WriteNumber("textureMaps", asset.TextureMaps); json.WriteEndObject();
            }
            json.WriteEndArray(); json.WriteEndObject();
        }
        if (buffer.Length > MaximumFixtureBytes) throw new InvalidDataException("Inspection fixture exceeds its limit.");
        return buffer.ToArray();
    }

    internal static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static void WritePoint(Utf8JsonWriter json, string name, PlanetVector p)
    {
        if (!Finite(p)) throw new InvalidDataException("Nonfinite inspection point.");
        json.WriteStartArray(name); json.WriteNumberValue(Clean(p.X)); json.WriteNumberValue(Clean(p.Y));
        json.WriteNumberValue(Clean(p.Z)); json.WriteEndArray();
    }
    private static bool Finite(PlanetVector p) => double.IsFinite(p.X) && double.IsFinite(p.Y) && double.IsFinite(p.Z);
    private static bool Digest(string value) => value is { Length: 64 } && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
    private static double Clean(double value) => value == 0 ? 0 : value;
}
