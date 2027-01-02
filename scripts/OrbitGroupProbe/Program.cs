using System.Numerics;
using System.Reflection;
using System.Text.Json;
using Groundwork.Rendering;
using Groundwork.Voxels;
using WorldsYetUnseen.Client;

if (args is ["--read-mesh-upload-observation", var meshObservationPath])
{
    try
    {
        using var input=File.OpenRead(Path.GetFullPath(meshObservationPath));
        var records=new MeshUploadObservationReader().Read(input);
        foreach(var observation in records)
            Console.WriteLine(JsonSerializer.Serialize(new{status=MeshUploadObservationContract.DiagnosticStatus,observation}));
    }
    catch(Exception exception) when(exception is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
    {
        Console.Error.WriteLine("Invalid mesh observation: "+exception.Message);
        Environment.ExitCode=1;
    }
    return;
}

if (args is ["--climate-preparation-contract-proof"])
{
    ClimatePreparationBenchmark.VerifyOutputContract();
    return;
}

if (args is ["--climate-preparation-events", var eventClient])
{
    ClimatePreparationBenchmark.Run(eventClient, diagnostic: true);
    return;
}

if (args is ["--climate-preparation", var climateClient])
{
    ClimatePreparationBenchmark.Run(climateClient);
    return;
}

if (args is ["--globe-build", var globeClient, ..] && args.Length <= 3)
{
    GlobeBuildBenchmark.Run(globeClient, args.Length == 3 ? int.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture) : 20);
    return;
}

if (args is ["--volume-frame-timing-proof"])
{
    NativeVolumeFullFrameTimingVerifierProbe.Verify();
    return;
}
if (args is ["--volume-frame-collector-proof", var volumeClient])
{
    NativeVolumeFullFrameTimingVerifierProbe.VerifyCollector(Assembly.LoadFrom(Path.GetFullPath(volumeClient)));
    return;
}
if (args is ["--volume-frame-timing", var volumeDirectory])
{
    try { Console.WriteLine(JsonSerializer.Serialize(NativeOrbitCaptureVerifier.VerifyVolumeFullFrameTiming(volumeDirectory))); }
    catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or
        JsonException or ArgumentException or InvalidOperationException or KeyNotFoundException or FormatException or OverflowException or NotSupportedException)
    {
        Console.Error.WriteLine("Invalid volume frame timing: " + exception.Message);
        Environment.ExitCode = 1;
    }
    return;
}

if (args is ["--flight-presentation-wait-proof"])
{
    await FlightPresentationWaitProof.VerifyAsync();
    return;
}

if (args is ["--full-frame-timing-proof"])
{
    NativeOrbitFullFrameTimingVerifierProbe.Verify();
    return;
}
if (args is ["--full-frame-timing", var fullFrameDirectory])
{
    try { Console.WriteLine(JsonSerializer.Serialize(NativeOrbitCaptureVerifier.VerifyFullFrameTiming(fullFrameDirectory))); }
    catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or
        JsonException or ArgumentException or InvalidOperationException or KeyNotFoundException or FormatException or OverflowException or NotSupportedException)
    {
        Console.Error.WriteLine("Invalid full-frame Orbit timing: " + exception.Message);
        Environment.ExitCode = 1;
    }
    return;
}
if (args is ["--native-timing", var timingDirectory])
{
    try
    {
        Console.WriteLine(JsonSerializer.Serialize(NativeOrbitCaptureVerifier.VerifyTiming(timingDirectory)));
        // Parsing and internally bound observations never grant phase or source qualification.
    }
    catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or
        JsonException or ArgumentException or InvalidOperationException or KeyNotFoundException or
        FormatException or OverflowException or NotSupportedException)
    {
        Console.Error.WriteLine("Invalid native Orbit timing: " + exception.Message);
        Environment.ExitCode = 1;
    }
    return;
}

if (args is ["--native-reasons-proof"])
{
    NativeOrbitCaptureVerifierProbe.VerifyReasons();
    return;
}

if (args is ["--native-reasons", var reasonsDirectory])
{
    try
    {
        var report = NativeOrbitCaptureVerifier.VerifyReasons(reasonsDirectory);
        Console.WriteLine(JsonSerializer.Serialize(report));
        Environment.ExitCode = report.Verification.ObservedOracleMismatches > 0 ? 1 : 0;
    }
    catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or
        JsonException or ArgumentException or InvalidOperationException or KeyNotFoundException or
        FormatException or OverflowException or NotSupportedException)
    {
        Console.Error.WriteLine("Invalid native Orbit capture: " + exception.Message);
        Environment.ExitCode = 1;
    }
    return;
}

if (args is ["--native-capture", var captureDirectory])
{
    try
    {
        var report = NativeOrbitCaptureVerifier.Verify(captureDirectory);
        Console.WriteLine(JsonSerializer.Serialize(report));
        // A zero exit means the diagnostic was parsed, never qualified. Missing evidence
        // remains explicit in the report; any observed oracle mismatch still fails.
        Environment.ExitCode = report.ObservedOracleMismatches > 0 ? 1 : 0;
    }
    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
        JsonException or ArgumentException or InvalidOperationException or KeyNotFoundException or
        FormatException or OverflowException or NotSupportedException)
    {
        Console.Error.WriteLine("Invalid native Orbit capture: " + exception.Message);
        Environment.ExitCode = 1;
    }
    return;
}

NativeOrbitOracleProbe.Verify();
NativeOrbitCaptureVerifierProbe.Verify();
NativeOrbitTimingVerifierProbe.Verify();
NativeOrbitFullFrameTimingVerifierProbe.Verify();
NativeVolumeFullFrameTimingVerifierProbe.Verify();

if (args is ["--client", var clientAssembly])
{
    VerifyProduction(clientAssembly);
    return;
}
if (args.Length != 0)
    throw new ArgumentException("Expected no arguments, --client <built WYU client assembly>, --native-capture <capture directory>, --native-reasons <capture directory>, --native-reasons-proof, --native-timing <capture directory>, --full-frame-timing <capture directory>, --full-frame-timing-proof, --volume-frame-timing <capture directory>, --volume-frame-timing-proof, or --volume-frame-collector-proof <built WYU client assembly>.");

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

static void VerifyProduction(string clientAssembly)
{
    const BindingFlags Internal = BindingFlags.Static | BindingFlags.NonPublic;
    var clientPath = Path.GetFullPath(clientAssembly);
    var client = Assembly.LoadFrom(clientPath);
    NativeVolumeFullFrameTimingVerifierProbe.VerifyCollector(client);
    var gameplay = Assembly.LoadFrom(Path.Combine(Path.GetDirectoryName(clientPath)!, "WorldsYetUnseen.Gameplay.dll"));
    var planetType = gameplay.GetType("WorldsYetUnseen.Gameplay.ReferencePlanet", throwOnError: true)!;
    var referenceWorld = Enum.Parse(gameplay.GetType("WorldsYetUnseen.Gameplay.ReferenceWorld", throwOnError: true)!, "FarHorizon");
    var planet = Activator.CreateInstance(planetType, new Guid("d89e4d83-1228-4780-b2c4-1af37f48468e"), 42UL, referenceWorld, false)!;
    var descriptor = (PlanetDescriptor)planetType.GetProperty("Descriptor")!.GetValue(planet)!;
    var field = (PlanetDensityField)planetType.GetProperty("Field")!.GetValue(planet)!;
    var globe = client.GetType("WorldsYetUnseen.Client.ProceduralGlobe", throwOnError: true)!;
    var modeType = globe.GetNestedType("MeshMode", BindingFlags.NonPublic)!;
    VerifyModeSelection();
    var build = globe.GetMethods(Internal).Single(method => method.Name == "Build" &&
        method.GetParameters()[0].ParameterType == typeof(PlanetDescriptor));
    var geometryType = build.ReturnType;
    var meshesProperty = geometryType.GetProperty("Meshes", BindingFlags.Instance | BindingFlags.NonPublic)!;
    var groupedProperty = geometryType.GetProperty("Grouped")!;
    var texturedProperty = geometryType.GetProperty("Textured")!;
    var horizonProperty = typeof(RenderMeshRegion).GetProperty("UsesOrbitalHorizon")!;
    var appearanceField = typeof(RenderMesh).GetField("_appearance", BindingFlags.Instance | BindingFlags.NonPublic)!;
    var pad = new PlanetVector(21, 4105, 16);

    foreach (var (fixture, elevation) in new (string Name, Func<LatticeCoordinate, PlanetLandform> Read)[]
    {
        ("reference", field.SampleLandform),
        ("extreme-relief", vertex =>
        {
            var sampled = field.SampleLandform(vertex);
            var x = Math.Clamp(vertex.X / (double)descriptor.RadiusMeters, -1, 1);
            var offset = (long)Math.Round(x * 240 * PlanetDensityField.UnitsPerCell);
            return sampled with { BaseElevation = sampled.BaseElevation + offset };
        }),
    })
    foreach (var textured in new[] { false, true })
    {
        var baseline = Build("Baseline", elevation, textured);
        var pair = (RenderMeshPair)meshesProperty.GetValue(baseline)!;
        if ((bool)texturedProperty.GetValue(baseline)! != textured || groupedProperty.GetValue(baseline) is not null)
            throw new InvalidOperationException("The legacy baseline changed renderer mode.");
        var baselinePolicy = new RenderMeshRegion([pair.First, pair.Second]);
        if (!baselinePolicy.UsesFrustumCulling || baselinePolicy.UsesOrbitalHorizon)
            throw new InvalidOperationException("The existing two-mesh reference must retain its original frustum policy.");

        foreach (var mode in new[] { "Grouped", "GroupedUnculled", "Horizon" })
        {
            var candidate = Build(mode, elevation, textured);
            if ((bool)texturedProperty.GetValue(candidate)! != textured ||
                groupedProperty.GetValue(candidate) is not RenderMeshRegion region || region.Instances.Length != 97 ||
                (bool)horizonProperty.GetValue(region)! || region.UsesFrustumCulling != (mode != "GroupedUnculled"))
                throw new InvalidOperationException("The production build must retain the actual grouped frustum/horizon policy.");

            var groups = region.Instances;
            VerifyUnchanged(pair.First, groups[..48]);
            VerifyUnchanged(pair.Second, groups[48..]);
            if (groups[^1].Mesh.Indices.Length != 6 ||
                groups.ToArray().Sum(group => group.Mesh.Indices.Length / 3) != 49_154)
                throw new InvalidOperationException("Production groups must retain all 49,154 triangles and a separate marker.");
            foreach (var group in groups)
            {
                var appearance = (Array)appearanceField.GetValue(group.Mesh)!;
                if (appearance.Length != (textured ? group.Mesh.Positions.Length : 0))
                    throw new InvalidOperationException("A production group lost its textured or untextured vertex contract.");
            }
            VerifyClosedShell(groups[..^1]);

            if (mode == "Horizon")
            {
                var reason = geometryType.GetProperty("HorizonAdmission", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(candidate)!.ToString();
                if (reason != "NoAuthoritativeProof") throw new InvalidOperationException("Live-world horizon denial reason was lost.");
                VerifyProductionVisibility(groups[..^1]);
            }
            Console.WriteLine($"PASS: production {fixture}, {mode}, textured={textured}, groups=97, triangles=49154, " +
                $"frustum={region.UsesFrustumCulling}, horizon={region.UsesOrbitalHorizon}; no live-world proof inferred.");
        }
    }

    LiveCoreAdmissionProbe.Verify(client);

    void VerifyModeSelection()
    {
        var readMode = globe.GetMethod("ReadMode", Internal)!;
        var previous = Environment.GetEnvironmentVariable("WYU_ORBIT_MESHES");
        try
        {
            (string? Value, string Mode)[] cases =
            [
                (null, "Baseline"), ("", "Baseline"), ("baseline", "Baseline"),
                ("grouped", "Grouped"), ("grouped-unculled", "GroupedUnculled"), ("horizon", "Horizon"),
            ];
            foreach (var (value, expected) in cases)
            {
                Environment.SetEnvironmentVariable("WYU_ORBIT_MESHES", value);
                if (readMode.Invoke(null, null)!.ToString() != expected)
                    throw new InvalidOperationException($"Unexpected fixed Orbit selection for {value ?? "default"}.");
            }
            Environment.SetEnvironmentVariable("WYU_ORBIT_MESHES", "unknown-reference");
            try
            {
                _ = readMode.Invoke(null, null);
                throw new InvalidOperationException("An invalid fixed Orbit selection was accepted.");
            }
            catch (TargetInvocationException error) when (error.InnerException is InvalidOperationException) { }
            Console.WriteLine("PASS: six explicit/default Orbit selections and invalid selection rejection; legacy grouped remains frustum-only.");
        }
        finally { Environment.SetEnvironmentVariable("WYU_ORBIT_MESHES", previous); }
    }

    object Build(string mode, Func<LatticeCoordinate, PlanetLandform> elevation, bool textured) =>
        build.Invoke(null, [descriptor, elevation, (Func<LatticeCoordinate, ushort>)field.SampleMaterial,
            pad, null, CancellationToken.None, textured, Enum.Parse(modeType, mode)])!;

}

static void VerifyProductionVisibility(ReadOnlySpan<RenderMeshInstance> shell)
{
    const float Aspect = 16f / 9;
    const float FieldOfView = 1.05f;
    const float Near = 1f;
    if (!OrbitalHorizon.TryGetClosedShellRadiusBounds(shell, Vector3.Zero, out var inner, out var outer) ||
        inner <= 0 || outer < inner)
        throw new InvalidOperationException("The production closed shell does not supply conservative bounds.");

    var height = (float)outer;
    var east = new Vector3(2 * height, 0, 0);
    var west = -east;
    var corners = Math.Tan(FieldOfView * 0.5);
    var nearRay = Near * Math.Sqrt(1 + corners * corners * (1 + Aspect * Aspect));
    var eastHidden = Rejected(east, Vector3.Zero, shell);
    var westHidden = Rejected(west, Vector3.Zero, shell);
    if (eastHidden.Count == 0 || westHidden.Count == 0 || eastHidden.SetEquals(westHidden))
        throw new InvalidOperationException("A camera cut must change the production groups behind the horizon.");

    var translated = new Vector3(8192, -4096, 128);
    var rebasedHidden = Rejected(east, translated, shell);
    if (!eastHidden.SetEquals(rebasedHidden))
        throw new InvalidOperationException("Moving both the origin and camera changed the hidden production groups.");

    var firstBounds = GetBounds(shell[0]);
    VerifyFailOpen(Scene(new Vector3(height + 0.25f, 0, 0), Near), "near-plane overlap");
    VerifyFailOpen(Scene(east, Near) with { World = Matrix4x4.CreateTranslation(translated) }, "nonidentity world");
    VerifyFailOpen(Scene(east, Near) with { View = default }, "singular camera cut");
    Console.WriteLine($"PASS: ray oracle for production camera cut and translated rebase; {eastHidden.Count}/{westHidden.Count} rejected groups.");

    HashSet<int> Rejected(Vector3 relativeEye, Vector3 center, ReadOnlySpan<RenderMeshInstance> instances)
    {
        OrbitalHorizon horizon;
        var available = center == Vector3.Zero
            ? OrbitalHorizon.TryCreateForScene(Scene(relativeEye, Near), Aspect, inner, outer, out horizon)
            : OrbitalHorizon.TryCreate(relativeEye + center, center, inner, outer, nearRay, out horizon);
        if (!available)
            throw new InvalidOperationException("A valid orbital view should admit conservative horizon testing.");
        var rejected = new HashSet<int>();
        for (var index = 0; index < instances.Length; index++)
        {
            var instance = instances[index];
            var bounds = GetBounds(new RenderMeshInstance(instance.Mesh, instance.Translation + center));
            if (!horizon.IsOccluded(bounds))
                continue;
            foreach (var point in instance.Mesh.Positions)
            {
                if (!RayInterceptsBeforePoint(relativeEye + center, point + instance.Translation + center, inner, nearRay, center))
                    throw new InvalidOperationException($"The production horizon falsely rejected group {index}.");
            }
            rejected.Add(index);
        }
        return rejected;
    }

    void VerifyFailOpen(RenderScene scene, string reason)
    {
        if (OrbitalHorizon.TryCreateForScene(scene, Aspect, inner, outer, out var horizon) ||
            horizon.IsOccluded(firstBounds))
            throw new InvalidOperationException($"The production horizon did not fail open for {reason}.");
    }

    RenderScene Scene(Vector3 eye, float near) => new(Matrix4x4.Identity, Vector4.One,
        Matrix4x4.CreateLookAt(eye, Vector3.Zero, Vector3.UnitY), FieldOfView, near, 8 * height);
}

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

static bool RayInterceptsBeforePoint(Vector3 eye, Vector3 point, double radius, double nearRay, Vector3 center = default)
{
    var x = (double)point.X - eye.X;
    var y = (double)point.Y - eye.Y;
    var z = (double)point.Z - eye.Z;
    var length = Math.Sqrt(x * x + y * y + z * z);
    var eyeX = (double)eye.X - center.X;
    var eyeY = (double)eye.Y - center.Y;
    var eyeZ = (double)eye.Z - center.Z;
    var projection = -(eyeX * x + eyeY * y + eyeZ * z) / length;
    var eyeSquared = eyeX * eyeX + eyeY * eyeY + eyeZ * eyeZ;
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
    const BindingFlags Internal = BindingFlags.Instance | BindingFlags.NonPublic;
    var appearanceField = typeof(RenderMesh).GetField("_appearance", Internal)!;
    var normalsField = typeof(RenderMesh).GetField("_normals", Internal)!;
    var sourceAppearance = (Array)appearanceField.GetValue(source.Mesh)!;
    var sourceNormals = (uint[])normalsField.GetValue(source.Mesh)!;
    var corner = 0;
    foreach (var group in partition)
    {
        var sourceMesh = source.Mesh;
        var groupMesh = group.Mesh;
        var groupAppearance = (Array)appearanceField.GetValue(groupMesh)!;
        var groupNormals = (uint[])normalsField.GetValue(groupMesh)!;
        if ((sourceAppearance.Length == 0) != (groupAppearance.Length == 0) ||
            (sourceNormals.Length == 0) != (groupNormals.Length == 0))
            throw new InvalidOperationException("A group changed shader-attribute presence.");
        foreach (var index in groupMesh.Indices)
        {
            var original = (int)sourceMesh.Indices[corner++];
            if (sourceMesh.Positions[original] + source.Translation != groupMesh.Positions[(int)index] + group.Translation ||
                sourceMesh.Colors[original] != groupMesh.Colors[(int)index])
                throw new InvalidOperationException("A position, material color or triangle order changed.");
            if (sourceNormals.Length != 0 && sourceNormals[original] != groupNormals[(int)index])
                throw new InvalidOperationException("A packed normal changed at a draw corner.");
            if (sourceAppearance.Length != 0)
            {
                var a = sourceAppearance.GetValue(original)!;
                var b = groupAppearance.GetValue((int)index)!;
                var type = a.GetType();
                var texels = type.GetProperty("Texels")!;
                var mapping = type.GetProperty("MaterialAndMapping")!;
                var at = (Vector3)texels.GetValue(a)!; var bt = (Vector3)texels.GetValue(b)!;
                if (BitConverter.SingleToInt32Bits(at.X) != BitConverter.SingleToInt32Bits(bt.X) ||
                    BitConverter.SingleToInt32Bits(at.Y) != BitConverter.SingleToInt32Bits(bt.Y) ||
                    BitConverter.SingleToInt32Bits(at.Z) != BitConverter.SingleToInt32Bits(bt.Z) ||
                    (uint)mapping.GetValue(a)! != (uint)mapping.GetValue(b)!)
                    throw new InvalidOperationException("A canonical PBR texel coordinate or material/mapping attribute changed at a draw corner.");
            }
        }
    }

    if (corner != source.Mesh.Indices.Length)
        throw new InvalidOperationException("Partition changed the number of draw corners.");
}
