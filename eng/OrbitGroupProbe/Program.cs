using System.Numerics;
using Groundwork.Rendering;
using Groundwork.Voxels;
using WorldsYetUnseen.Client;

var charts = Enum.GetValues<PlanetFace>();
var pair = new RenderMeshPair(BuildHalf(charts.AsSpan(0, 3), marker: false),
    BuildHalf(charts.AsSpan(3), marker: true));
if (!OrbitGroupPartition.TryPartition(pair, out var region) || region is null || region.Instances.Length != 7)
    throw new InvalidOperationException("The two reference halves did not partition into six chart groups and a marker.");

VerifyUnchanged(pair.First, region.Instances[..3]);
VerifyUnchanged(pair.Second, region.Instances[3..]);

var badIndices = pair.First.Mesh.Indices.ToArray();
badIndices[1] = OrbitGroupPartition.PositionsPerFace;
var badFirst = RenderMesh.Create(pair.First.Mesh.Positions, badIndices, pair.First.Mesh.Colors);
if (OrbitGroupPartition.TryPartition(new(new(badFirst, Vector3.Zero), pair.Second), out _))
    throw new InvalidOperationException("A triangle crossing the fixed grouping boundary was accepted.");

var empty = new RenderMeshInstance(RenderMesh.Create([], []), Vector3.Zero);
if (OrbitGroupPartition.TryPartition(new RenderMeshPair(empty, empty), out _))
    throw new InvalidOperationException("An unsupported source layout was accepted.");

Console.WriteLine($"Fixed-resolution parity: {region.Instances.Length} groups, " +
    $"{(pair.First.Mesh.Indices.Length + pair.Second.Mesh.Indices.Length) / 3} triangles.");
Console.WriteLine("Unsupported layout and cross-group triangles preserved the fallback.");
VerifyHorizon(pair, region);

static void VerifyHorizon(RenderMeshPair pair, RenderMeshRegion region)
{
    var shell = region.Instances[..6];
    VerifyClosedShell(shell);
    if (!OrbitalHorizon.TryGetClosedShellRadiusBounds(shell, Vector3.Zero, out var inner, out var outer))
        throw new InvalidOperationException("The closed procedural chart fixture has no conservative shell radii.");

    Console.WriteLine($"CPU geometry diagnostic only. Shell radii: inner={inner:F3} m, outer={outer:F3} m.");
    Console.WriteLine("Grouping,View,LegacyFrustum,GroupedFrustum,GroupedHorizon");
    CompareViews("six-chart", pair, region.Instances, inner, outer);
    CompareViews("96-patch", pair, SplitFacesIntoPatches(region), inner, outer);
}

static RenderMeshInstance[] SplitFacesIntoPatches(RenderMeshRegion charts)
{
    const int patchesPerFace = 16;
    const int positionsPerPatch = OrbitGroupPartition.PositionsPerFace / patchesPerFace;
    const int indicesPerPatch = OrbitGroupPartition.IndicesPerFace / patchesPerFace;
    var patches = new RenderMeshInstance[6 * patchesPerFace + 1];
    for (var face = 0; face < 6; face++)
    {
        var instance = charts.Instances[face];
        for (var patch = 0; patch < patchesPerFace; patch++)
        {
            var firstVertex = patch * positionsPerPatch;
            var source = instance.Mesh.Indices.Slice(patch * indicesPerPatch, indicesPerPatch);
            var indices = new uint[indicesPerPatch];
            for (var corner = 0; corner < source.Length; corner++)
            {
                var value = unchecked(source[corner] - (uint)firstVertex);
                if (value >= positionsPerPatch)
                    throw new InvalidOperationException("The source face has a triangle crossing a fixed patch boundary.");
                indices[corner] = value;
            }

            var mesh = RenderMesh.Create(instance.Mesh.Positions.Slice(firstVertex, positionsPerPatch), indices,
                instance.Mesh.Colors.Slice(firstVertex, positionsPerPatch));
            patches[face * patchesPerFace + patch] = new RenderMeshInstance(mesh, instance.Translation);
        }
        VerifyUnchanged(instance, patches.AsSpan(face * patchesPerFace, patchesPerFace));
    }

    patches[^1] = charts.Instances[^1];
    return patches;
}

static void CompareViews(string grouping, RenderMeshPair pair, ReadOnlySpan<RenderMeshInstance> groups,
    double inner, double outer)
{
    var legacyBounds = new[] { GetBounds(pair.First), GetBounds(pair.Second) };
    var legacyCounts = new[] { pair.First.Mesh.Indices.Length / 3, pair.Second.Mesh.Indices.Length / 3 };
    var groupedBounds = groups.ToArray().Select(GetBounds).ToArray();
    const float aspect = 16f / 9;
    const float fov = 1.05f;
    const float near = 1f;
    var halfTangent = Math.Tan(fov * 0.5);
    var nearRay = near * Math.Sqrt(1 + halfTangent * halfTangent * (1 + aspect * aspect));
    (string Name, Vector3 Eye)[] views =
    [
        ("ascent-axis", new(580, 0, 0)),
        ("orbit-axis", new(1100, 0, 0)),
        ("orbit-diagonal", new(700, 650, 440)),
        ("orbit-offset", new(-900, 250, 620)),
        ("land-axis", new(0, 0, 580)),
    ];

    var testedCorners = 0;
    var rejectedGroups = 0;
    foreach (var (name, eye) in views)
    {
        if (!OrbitalHorizon.TryCreate(eye, Vector3.Zero, inner, outer, nearRay, out var horizon))
            throw new InvalidOperationException($"Camera {name} cannot safely use this shell.");

        var matrix = Matrix4x4.CreateLookAt(eye, Vector3.Zero, Vector3.UnitY) *
            Matrix4x4.CreatePerspectiveFieldOfView(fov, aspect, near, 10_000f);
        var baseline = 0;
        for (var index = 0; index < legacyBounds.Length; index++)
        {
            if (!OutsideFrustum(legacyBounds[index], matrix))
                baseline += legacyCounts[index];
        }

        var grouped = 0;
        var culled = 0;
        for (var index = 0; index < groupedBounds.Length; index++)
        {
            var instance = groups[index];
            var count = instance.Mesh.Indices.Length / 3;
            if (OutsideFrustum(groupedBounds[index], matrix))
                continue;

            grouped += count;
            // Keep the separately drawn marker out of the occluder and horizon decisions.
            if (index == groups.Length - 1 || !horizon.IsOccluded(groupedBounds[index]))
            {
                culled += count;
                continue;
            }

            rejectedGroups++;
            foreach (var vertexIndex in instance.Mesh.Indices)
            {
                var point = instance.Mesh.Positions[(int)vertexIndex] + instance.Translation;
                if (!RayInterceptsBeforePoint(eye, point, inner, nearRay))
                    throw new InvalidOperationException($"Horizon falsely rejected {grouping} group {index} at {name}.");
                testedCorners++;
            }
        }

        Console.WriteLine($"{grouping},{name},{baseline},{grouped},{culled}");
    }

    if (rejectedGroups == 0)
        throw new InvalidOperationException("The chosen views exercised no actual grouped horizon rejection.");

    Console.WriteLine($"{grouping}: ray oracle verified {testedCorners} corners across {rejectedGroups} rejected groups.");
}

static OrbitalMeshBounds GetBounds(RenderMeshInstance instance)
{
    if (!OrbitalMeshBounds.TryCreate(instance.Mesh.Positions, instance.Translation, out var bounds))
        throw new InvalidOperationException("The bounded chart fixture lost its finite scene positions.");
    return bounds;
}

static void VerifyClosedShell(ReadOnlySpan<RenderMeshInstance> shell)
{
    // The certification is fixture-local. A live caller must also guarantee a current,
    // uncut, opaque shell before enabling horizon rejection.
    var openEdges = new HashSet<(Vector3 From, Vector3 To)>();
    foreach (var instance in shell)
    {
        var mesh = instance.Mesh;
        for (var index = 0; index < mesh.Indices.Length; index += 3)
        {
            var a = mesh.Positions[(int)mesh.Indices[index]] + instance.Translation;
            var b = mesh.Positions[(int)mesh.Indices[index + 1]] + instance.Translation;
            var c = mesh.Positions[(int)mesh.Indices[index + 2]] + instance.Translation;
            AddEdge(a, b);
            AddEdge(b, c);
            AddEdge(c, a);
        }
    }

    if (openEdges.Count != 0)
        throw new InvalidOperationException("The procedural shell has open chart or patch edges.");

    void AddEdge(Vector3 from, Vector3 to)
    {
        if (!openEdges.Remove((to, from)) && !openEdges.Add((from, to)))
            throw new InvalidOperationException("The procedural shell repeats an oriented edge.");
    }
}

static bool OutsideFrustum(OrbitalMeshBounds bounds, Matrix4x4 matrix)
{
    var common = 0x3f;
    for (var corner = 0; corner < 8; corner++)
    {
        var point = new Vector4((corner & 1) == 0 ? bounds.Minimum.X : bounds.Maximum.X,
            (corner & 2) == 0 ? bounds.Minimum.Y : bounds.Maximum.Y,
            (corner & 4) == 0 ? bounds.Minimum.Z : bounds.Maximum.Z, 1);
        var clip = Vector4.Transform(point, matrix);
        const float margin = 0.01f;
        var outside = (clip.X < -clip.W - margin ? 1 : 0) | (clip.X > clip.W + margin ? 2 : 0) |
            (clip.Y < -clip.W - margin ? 4 : 0) | (clip.Y > clip.W + margin ? 8 : 0) |
            (clip.Z < -margin ? 16 : 0) | (clip.Z > clip.W + margin ? 32 : 0);
        common &= outside;
    }

    return common != 0;
}

static bool RayInterceptsBeforePoint(Vector3 eye, Vector3 point, double radius, double nearRay)
{
    var x = (double)point.X - eye.X;
    var y = (double)point.Y - eye.Y;
    var z = (double)point.Z - eye.Z;
    var length = Math.Sqrt(x * x + y * y + z * z);
    var projection = -(eye.X * x + eye.Y * y + eye.Z * z) / length;
    var eyeSquared = (double)eye.X * eye.X + (double)eye.Y * eye.Y + (double)eye.Z * eye.Z;
    var discriminant = projection * projection - (eyeSquared - radius * radius);
    if (discriminant <= 0)
        return false;

    var entry = projection - Math.Sqrt(discriminant);
    return entry > nearRay && entry < length;
}

static RenderMeshInstance BuildHalf(ReadOnlySpan<PlanetFace> charts, bool marker)
{
    const int level = 2;
    const int tilesPerAxis = 1 << level;
    var positions = new List<Vector3>();
    var colors = new List<uint>();
    var indices = new List<uint>();
    foreach (var face in charts)
    for (var y = 0; y < tilesPerAxis; y++)
    for (var x = 0; x < tilesPerAxis; x++)
    {
        var patch = PlanetPatchMesh.Build(new(face, level, x, y), 500, Height);
        foreach (var index in patch.Indices)
            indices.Add(index + (uint)positions.Count);
        for (var i = 0; i < patch.Positions.Length; i++)
        {
            var position = patch.Positions[i];
            positions.Add(new((float)position.X, (float)position.Y, (float)position.Z));
            colors.Add(Height(patch.Samples[i]) < 0 ? 0xff123456 : 0xffabcdef);
        }
    }

    if (marker)
    {
        var offset = (uint)positions.Count;
        positions.AddRange([new(470, 4, 4), new(471, 3, 4), new(471, 3, 3), new(470, 4, 3)]);
        colors.AddRange([0xff19eaff, 0xff19eaff, 0xff19eaff, 0xff19eaff]);
        indices.AddRange([offset, offset + 1, offset + 2, offset, offset + 2, offset + 3]);
    }

    return new(RenderMesh.Create(positions.ToArray(), indices.ToArray(), colors.ToArray()), Vector3.Zero);
}

static double Height(PlanetSampleKey sample)
{
    var direction = PlanetCoordinates.Direction(sample);
    return 19 * direction.X * direction.Z - 11 * direction.Y;
}

static void VerifyUnchanged(RenderMeshInstance source, ReadOnlySpan<RenderMeshInstance> partition)
{
    var corner = 0;
    foreach (var group in partition)
    {
        var sourceMesh = source.Mesh;
        var groupMesh = group.Mesh;
        foreach (var index in groupMesh.Indices)
        {
            var original = (int)sourceMesh.Indices[corner++];
            if (sourceMesh.Positions[original] + source.Translation != groupMesh.Positions[(int)index] + group.Translation ||
                sourceMesh.Colors[original] != groupMesh.Colors[(int)index])
                throw new InvalidOperationException("A position, material color or triangle order changed.");
        }
    }

    if (corner != source.Mesh.Indices.Length)
        throw new InvalidOperationException("Partition changed the number of draw corners.");
}
