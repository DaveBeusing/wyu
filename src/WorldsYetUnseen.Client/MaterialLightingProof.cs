using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Groundwork.Core;
using Groundwork.Diagnostics;
using Groundwork.Ecs;
using Groundwork.Platform.Windows;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;
using Groundwork.Rendering.Materials;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

internal static partial class GameHost
{
    private static readonly JsonSerializerOptions MaterialLightingJson = new() { IncludeFields = true, WriteIndented = true };

    // Execute the real managed admission constructors before any native fixture attempt.
    // No world, window, GPU attachment or selector mutation is involved.
    internal static void VerifyMaterialLightingFixtureContract()
    {
        MaterialDepthCapture.VerifyContract();
        var fixture = CreateMaterialLightingProps();
        if (fixture.Props.ReadStatistics().NativeBytes != 0)
            throw new InvalidOperationException("The managed lighting fixture constructor allocated native backing.");
        if (!MaterialReferenceExtentMatches(1920, 1080, 1920, 1080))
            throw new InvalidOperationException("The exact material reference extent was rejected.");
        foreach (var size in new[] { (1919, 1080, 1920, 1080), (1920, 1079, 1920, 1080),
            (1920, 1080, 1919, 1080), (1920, 1080, 1920, 1079), (1920, 1080, 2880, 1620),
            (944, 501, 1416, 750), (0, 0, 0, 0) })
            if (MaterialReferenceExtentMatches(size.Item1, size.Item2, size.Item3, size.Item4))
                throw new InvalidOperationException("A scaled or incomplete material reference extent was accepted.");
    }

    internal static bool MaterialReferenceExtentMatches(int nativeWidth, int nativeHeight, int captureWidth, int captureHeight) =>
        nativeWidth == 1920 && nativeHeight == 1080 && captureWidth == 1920 && captureHeight == 1080;

    private static (D3D12PropCells Props, D3D12PropAsset Tree, D3D12PropAsset Boulder) CreateMaterialLightingProps()
    {
        var near = PropUvMaterials.Boulder(0);
        var far = PropUvMaterials.Boulder(1);
        var boulder = new D3D12PropAsset(new(OrbitDemoPreset.BoulderModel, PropUvMaterials.MaterialKey, 1.35f, 128, 18, 23),
            near.Mesh, far.Mesh) { NearAttributes = near.Attributes, FarAttributes = far.Attributes };
        var tree = TreeUvMaterials.Asset();
        return (new(new(1, 1, 2, 2, 4), 2, 42, 1, [tree, boulder]), tree, boulder);
    }

    // Explicit diagnostic fixture only. It neither changes the world recipe nor qualifies performance.
    internal static async Task<int> RunMaterialLightingProofAsync(bool warp, string outputDirectory,
        bool reference1080p = false, bool depthProof = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);
        if (depthProof && !reference1080p)
            throw new ArgumentException("Material depth requires the explicit exact-1080p fixture.");
        var output = Path.GetFullPath(outputDirectory);
        if (output.Length > 1024 || output.Any(char.IsControl))
            throw new ArgumentException("Invalid material lighting proof directory.", nameof(outputDirectory));
        Directory.CreateDirectory(output);
        if ((File.GetAttributes(output) & FileAttributes.ReparsePoint) != 0 || Directory.EnumerateFileSystemEntries(output).Any())
            throw new InvalidOperationException("The lighting proof requires an empty regular output directory.");
        if (!PropUvMaterials.Enabled || !TreeUvMaterials.Enabled || TreeCutoutMaterials.Enabled || TreeBarkSelection.Brown)
            throw new InvalidOperationException("The lighting proof requires prop UV, opaque Pine Bark tree UV, cutout off and brown bark off at startup.");
        TreeAtlas.VerifySourceHashes();
        if (reference1080p)
            MaterialReferenceDpi.RequirePhysicalPixels();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(180));
        var token = deadline.Token;
        var clock = TimeProvider.System;
        var timing = new RuntimeTimingLimits(TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(15));
        var budget = new ProcessResourceBudget(new ProcessResourceLimits(1, RuntimeQuota));
        using var reservation = budget.TryReserveRuntime(RuntimeQuota)
            ?? throw new InvalidOperationException("Could not reserve the lighting proof runtime.");
        var runtime = RuntimeSafetyAuthority.Create(clock, timing, reservation);
        var context = new EngineModuleContext(clock, timing, runtime.Reporter, runtime.StopControl);
        var window = new WindowsHostModule(new WindowsHostOptions(DesktopSmoke.WindowTitle, 960, 540, 256),
            runtime.UiWake, runtime.RuntimeOwnership);
        VolumeStreamingCoordinator? terrain = null;
        D3D12Renderer? renderer = null;
        D3D12PropCells? props = null;
        D3D12TextureHandoff? textures = null;
        Exception? failure = null;
        try
        {
            await window.InitializeAsync(context, token).ConfigureAwait(false);
            await window.StartAsync(token).ConfigureAwait(false);
            if (reference1080p && !AlphaWindowSize.TryApplyReference((1920, 1080)))
                throw new InvalidOperationException("The material reference requires an unobstructed 1920x1080 client area.");
            if (!runtime.TryAllocateWorldId(out var id)) throw new InvalidOperationException("Could not allocate the lighting proof world.");
            var world = runtime.OpenWorld(id, WorldQuota,
                new BarrierSupervisorPolicy(WorldQuota.Diagnostics.RequiredEvidenceRecords),
                new CaveInventory(id, InventoryState.Empty), new ExplorationJobScope());
            using var exploration = new VolumeExploration(world, null, window, null, null, null, null);
            var floor = new MaterialLightingFloor();
            terrain = exploration.CreateMaterialLightingTerrain(floor);
            var fixture = CreateMaterialLightingProps();
            props = fixture.Props;
            var tree = fixture.Tree;
            var boulder = fixture.Boulder;
            var materials = OrbitTerrainMaterials.LoadWithPropMaterials(true, true);
            if (materials.Targets.Length != 12) throw new InvalidOperationException("Expected exactly twelve existing map targets.");
            textures = materials.CreateStream();
            var materialPresentTrace = depthProof ? new D3D12NativePresentTrace(4096) : null;
            renderer = D3D12Renderer.CreateWithTexturedVolumeTerrain(window, runtime.RuntimeOwnership, terrain,
                terrain.View.RendererEpoch, new(true, true)
                { EnableResourceSnapshots = true, SceneColorOutput = new(1, SmoothEdges: false), NativePresentTrace = materialPresentTrace }, warp,
                TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(15));
            renderer.AttachPropCells(props);
            renderer.AttachTextureHandoff(textures);
            var depthCapture = materialPresentTrace is null ? null : new MaterialDepthCapture(materialPresentTrace);
            depthCapture?.Attach(renderer);
            await renderer.InitializeAsync(context, token).ConfigureAwait(false);
            await renderer.StartAsync(token).ConfigureAwait(false);
            await exploration.RunMaterialLightingSceneAsync(terrain, renderer, props, textures, materials, floor,
                tree, boulder, output, reference1080p, depthCapture, token).ConfigureAwait(false);
        }
        catch (Exception error) { failure = error; }
        finally
        {
            terrain?.Stop();
            try
            {
                await StopAsync(runtime, clock, renderer, window, null, new EcsStorageBudget(StorageBytes),
                    null, null, HostStopReason.ExternalCancellation).ConfigureAwait(false);
            }
            catch (Exception cleanup) { failure = failure is null ? cleanup : new AggregateException(failure, cleanup); }
        }
        // Retain cleanup diagnostics for failed scenes too; a failed witness is never a successful proof.
        try
        {
            var cleanup = new
            {
                created = new { props = props is not null, textures = textures is not null,
                    terrain = terrain is not null, renderer = renderer is not null },
                props = props?.ReadStatistics(), textures = textures?.ReadUsage(),
                terrain = terrain is null ? null : new { terrain.Statistics.Readers, terrain.Statistics.Generations,
                    usedIsZero = terrain.Statistics.Used == default, terrain.Statistics.Used.CpuBytes, terrain.Statistics.Used.NativeBytes },
            };
            await File.WriteAllTextAsync(Path.Combine(output, "cleanup.json"), JsonSerializer.Serialize(cleanup, MaterialLightingJson), CancellationToken.None).ConfigureAwait(false);
            if (renderer is null)
                await File.WriteAllTextAsync(Path.Combine(output, "shutdown.json"), JsonSerializer.Serialize(new
                { status = "NOT CREATED", gpuShutdownVerified = false, reason = "Renderer construction was not reached." }, MaterialLightingJson),
                    CancellationToken.None).ConfigureAwait(false);
            else
            {
                DesktopSmoke.VerifyShutdown(renderer, requireDebugLayer: true, requireNvidia: !warp, useWarp: warp);
                await File.WriteAllTextAsync(Path.Combine(output, "shutdown.json"), JsonSerializer.Serialize(renderer.ReadDiagnostics(), MaterialLightingJson), CancellationToken.None).ConfigureAwait(false);
            }
            if (props is not null && props.ReadStatistics().NativeBytes != 0 ||
                textures is not null && textures.ReadUsage() != default(D3D12TextureUsage) ||
                terrain is not null && (terrain.Statistics.Readers != 0 || terrain.Statistics.Generations != 0 || terrain.Statistics.Used != default))
                throw new InvalidOperationException("The lighting proof retained resources or credits: " + JsonSerializer.Serialize(cleanup));
            if (failure is null && (renderer is null || props is null || textures is null || terrain is null))
                throw new InvalidOperationException("The lighting proof did not construct all required components.");
        }
        catch (Exception cleanup) { failure = failure is null ? cleanup : new AggregateException(failure, cleanup); }
        if (failure is not null) { Console.Error.WriteLine(failure); return 1; }
        Console.WriteLine(depthProof
            ? "PASS: three exact-1080p opaque material baselines with paired native color/depth and clean shutdown; no performance or installed qualification."
            : "PASS: bounded opaque Pine Bark / Rock01 / RocksGround05 Day, LowSun, Night RGB contribution controls and clean shutdown; images require visual review; no depth or performance qualification.");
        return 0;
    }
}

/// <summary>Separate authored fixture geometry, never a remap of Far Horizon sampling.</summary>
internal sealed class MaterialLightingFloor : IPlanetBrickSource
{
    internal const string Recipe = "wyu.material-lighting-fixture.v1;plane-y=4096.5;density=(y-4096)*256-128;material=OchreStone:2";
    internal const double Height = 4096.5;
    public PlanetDescriptor Descriptor { get; } = new(new("d1b3c23c-57dd-41ad-9a0b-6206b9228ac7"),
        new("c14b50ad-bcd0-46b0-93fb-23088783d803"), 42, PlanetDensityField.GeneratorVersion,
        PlanetDensityField.TerrainSchemaVersion, ReferencePlanet.MaterialCatalogVersion,
        Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Recipe))), ReferencePlanet.RadiusMeters);
    public long SampleDensity(LatticeCoordinate vertex) => checked((vertex.Y - 4096) * 256 - 128);
    public ushort SampleMaterial(LatticeCoordinate cell) => (ushort)ReferenceTerrainMaterial.OchreStone;
}

internal sealed partial class VolumeExploration
{
    private static readonly PlanetVector MaterialLightingEye = new(16, 4099.5, 30);
    private static readonly Vector3 MaterialLightingForward = Vector3.Normalize(new(0, -1.5f, -14));

    internal VolumeStreamingCoordinator CreateMaterialLightingTerrain(MaterialLightingFloor floor)
    {
        var selection = VolumeStreamingSelection.Select(floor.Descriptor, MaterialLightingEye, new(0, 0, -1));
        var unit = Charge(selection);
        var baseline = unit.Retained + unit.Retained;
        baseline = baseline with { LeaseSlots = baseline.LeaseSlots + 16, CpuBytes = baseline.CpuBytes + 32L * OverlayLimit };
        _streamingBudget = baseline + unit + unit + unit + unit;
        return new(world, floor, new(_streamingBudget, baseline, unit, unit, unit, unit, 12, 12, 256), OverlayLimit);
    }

    internal async Task RunMaterialLightingSceneAsync(VolumeStreamingCoordinator terrain, D3D12Renderer renderer,
        D3D12PropCells props, D3D12TextureHandoff textures, OrbitTerrainMaterials materials, MaterialLightingFloor floor,
        D3D12PropAsset tree, D3D12PropAsset boulder, string output, bool reference1080p,
        MaterialDepthCapture? depthCapture, CancellationToken token)
    {
        if (reference1080p)
            await WaitAsync(renderer, () => renderer.Read() is { AppliedWidth: 1920, AppliedHeight: 1080 } &&
                window.Read() is { ClientWidth: 1920, ClientHeight: 1080 }, token).ConfigureAwait(false);
        if (!terrain.View.Frame.TryRebase(MaterialLightingEye, out var frame))
            throw new InvalidOperationException("The authored lighting origin could not advance.");
        var view = terrain.ChangeView(frame, terrain.View.RendererEpoch);
        var mask = ++_sequence;
        RequireFrame(renderer.TrySubmitVolumeMask(view, mask, new(.08f, .1f, .14f, 1)));
        await WaitForPresentationAsync(renderer, mask, false, null, token).ConfigureAwait(false);
        // The normal presentation receipt confirms the mask before work admission.
        var selection = VolumeStreamingSelection.Select(floor.Descriptor, MaterialLightingEye, new(0, 0, -1));
        if (terrain.TryStage(VolumeWorkClass.Movement, selection, 0, 1, MeshBytes, Charge(selection), floor, out var staged) != VolumeAdmission.Accepted || staged is null)
            throw new InvalidOperationException("The authored lighting floor was not admitted.");
        using (var work = staged)
        {
            if (!await ExecuteTerrainAsync(work, token).ConfigureAwait(false)) throw new InvalidOperationException("The lighting floor did not build.");
            RequireMesh(renderer.TryStageVolumeTerrain(work.Generation));
            await WaitForNativeTerrainAsync(renderer, work.Generation, token).ConfigureAwait(false);
            await BeginAsync(token).ConfigureAwait(false);
            var commit = await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false);
            var publication = renderer.TryPrepareVolumePublication(work.Generation, commit, [], out var admission)
                ?? throw new InvalidOperationException($"The lighting floor publication was rejected ({admission}).");
            if (Finish(commit, publication).Status != BarrierStatus.Committed) throw new InvalidOperationException("The lighting floor did not commit.");
            using var lease = terrain.TryRead() ?? throw new InvalidOperationException("The lighting floor is unavailable.");
            _published = lease.Info;
            // Prove the actual published intended floor material, rather than merely loading its maps.
            Span<VolumeRayHit> hits = stackalloc VolumeRayHit[4];
            var ray = lease.Raycast(new(16, 4100, 20), new(16, 4095, 20), hits);
            if (ray.Status != VolumeQueryStatus.Contact || ray.Count != 1 || hits[0].Material != (ushort)ReferenceTerrainMaterial.OchreStone ||
                Math.Abs(hits[0].Position.Y - MaterialLightingFloor.Height) > .01 || hits[0].Normal.Y < .99)
                throw new InvalidOperationException("The published floor is not the authored horizontal RocksGround05 surface.");
        }
        var content = ++_sequence;
        RequireMesh(renderer.TrySubmitVolumeTerrain(_published.Generation, content, CameraFor(Pose(0))));
        await WaitForPresentationAsync(renderer, content, false, null, token).ConfigureAwait(false);
        props.Publish(new(terrain.WorldIdentity, _published.View.RendererEpoch, _published.TerrainRevision, _published.Generation), [default]);
        if (props.TryRequest(default, 2, out var request) != PropCellResult.Accepted ||
            props.TryStage(request, new(16, MaterialLightingFloor.Height, 16),
                [new(0, 0, new(-3, 0, 0), Quaternion.Identity, 1, uint.MaxValue),
                 new(1, 1, new(3, 0, 0), Quaternion.Identity, 1, uint.MaxValue)]) != PropCellResult.Accepted)
            throw new InvalidOperationException("The fixed lighting subjects were not admitted.");

        using var capture = new SkyPixels.CaptureWindow();
        var rows = new List<object>();
        ulong revision = 1;
        D3D12ResourceBalance? stableGeometry = null;
        HostWindowSnapshot? stableWindow = null;
        var inputs = new
        {
            scope = depthCapture is null ? "authored-fixture-opaque-RGB-only-not-original-1080p-qualification" : "authored-material-fixture-native-color-depth-source-correctness",
            floorRecipe = MaterialLightingFloor.Recipe,
            captureMode = depthCapture is not null ? "exact-1080p-depth-three-baselines" : reference1080p ? "exact-1080p" : "legacy-requested-960x540",
            requestedClientExtent = reference1080p ? new { width = 1920, height = 1080 } : new { width = 960, height = 540 },
            sceneColorOutput = new D3D12SceneColorOutput(1, SmoothEdges: false),
            captureObstructionCheck = "bounded-pre-post-visible-Z-order-client-rectangle-intersection;not-atomic-against-transient-overlays",
            floorDescriptor = floor.Descriptor, poses = new[] { Pose(0), Pose(1), Pose(2) }, camera = CameraFor(Pose(0)),
            treeRecipe = TreeAtlas.Recipe, treeMaterial = TreeUvMaterials.MaterialKey, rockMaterial = PropUvMaterials.MaterialKey,
            floorMaterial = (ushort)ReferenceTerrainMaterial.OchreStone,
            treeGeometryNear = TreeUvMaterials.Tree(0).GeometrySha256, treeGeometryFar = TreeUvMaterials.Tree(1).GeometrySha256,
            rockGeometryNear = PropUvMaterials.Boulder(0).GeometrySha256, rockGeometryFar = PropUvMaterials.Boulder(1).GeometrySha256,
            targetMaps = materials.Targets.ToArray(), terrainPalette = materials.CreatePalette(1, true).Entries.ToArray(),
            propPalette = materials.PropPalette!.Entries.ToArray(),
            orbitManifest = ReadMaterialLightingManifest("WorldsYetUnseen.Client.Assets.OrbitDemo.manifest.json"),
            treeManifest = ReadMaterialLightingManifest(TreeAtlas.Prefix + "manifest.json"), clientBuild = ClientBuild,
            nativeDepthProvider = depthCapture is null ? null : MaterialDepthCapture.BuildIdentity(),
        };
        var json = new JsonSerializerOptions { IncludeFields = true, WriteIndented = true };
        await File.WriteAllTextAsync(Path.Combine(output, "inputs.json"), JsonSerializer.Serialize(inputs, json), token).ConfigureAwait(false);
        // Exactly three explicit poses. All other inputs and subjects remain fixed.
        for (int poseIndex = 0; poseIndex < 3; poseIndex++)
        {
            var pose = Pose(poseIndex);
            await Prepare(pose).ConfigureAwait(false);
            var baseline = await Present(pose, pose.Name, capturePixels: true).ConfigureAwait(false);
            if (depthCapture is not null) continue;
            foreach (var material in new[] { "PineBark", "Rock01", "RocksGround05" })
            {
                PublishControl(material, ++revision);
                _ = await Present(pose, material + "-install", false).ConfigureAwait(false);
                var control = await Present(pose, pose.Name + "-" + material + "-textures-off", true).ConfigureAwait(false);
                var witness = SkyPixels.MaterialLightingWitness(baseline!, control!, material, CameraFor(pose));
                rows.Add(new { pose = pose.Name, material, witness, diagnosticOnly = true,
                    control = "only-selected-material-all-textures-off;opaque-fixed-geometry;RGB-only-no-depth-readback" });
                // Restoring a target may require bounded reupload; no residency transfer is assumed.
                await Prepare(pose).ConfigureAwait(false);
                var restored = await Present(pose, pose.Name + "-" + material + "-restored", true).ConfigureAwait(false);
                if (SkyPixels.PropProofDigest(restored!) != SkyPixels.PropProofDigest(baseline!))
                    throw new InvalidOperationException($"Restored {material}/{pose.Name} changed fixed-scene pixels.");
            }
        }
        depthCapture?.VerifyComplete();
        var proof = new
        {
            scope = depthCapture is null ? "bounded-native-opaque-material-RGB-correctness-only" : "bounded-native-opaque-material-color-depth-correctness-only",
            depthWitness = depthCapture is null ? "NOT AVAILABLE: desktop RGB only" : "three exact retired native back-buffer RGBA8/D32_FLOAT pairs; lighting-only depth hashes identical",
            nativeDepthProvider = depthCapture is null ? null : MaterialDepthCapture.BuildIdentity(),
            captureObstructionCheck = "bounded-pre-post-visible-Z-order-client-rectangle-intersection;not-atomic-against-transient-overlays",
            performanceQualification = false, original1080pQualification = false,
            nativeAndCapture1080pVerified = reference1080p,
            requestedClientExtent = reference1080p ? new { width = 1920, height = 1080 } : new { width = 960, height = 540 },
            sceneColorOutput = new D3D12SceneColorOutput(1, SmoothEdges: false),
            authoredFixture = true, floorRecipe = MaterialLightingFloor.Recipe,
            floorDescriptor = floor.Descriptor, floorMaterial = (ushort)ReferenceTerrainMaterial.OchreStone,
            treeRecipe = TreeAtlas.Recipe, treeMapping = TreeUvMaterials.MappingVersion,
            boulderMapping = PropUvMaterials.MappingVersion, opaque = true, poses = new[] { Pose(0), Pose(1), Pose(2) },
            camera = CameraFor(Pose(0)), treeOrigin = new PlanetVector(13, MaterialLightingFloor.Height, 16),
            boulderOrigin = new PlanetVector(19, MaterialLightingFloor.Height, 16),
            treeSourceNear = tree.NearAttributes?.SourceSha256, treeSourceFar = tree.FarAttributes?.SourceSha256,
            boulderSourceNear = boulder.NearAttributes?.SourceSha256, boulderSourceFar = boulder.FarAttributes?.SourceSha256,
            clientBuild = ClientBuild, engineBuild = typeof(D3D12Renderer).Assembly.FullName,
            rendererDiagnostics = renderer.ReadDiagnostics(),
            engineInformationalVersion = typeof(D3D12Renderer).Assembly.GetCustomAttributes(false)
                .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().SingleOrDefault()?.InformationalVersion,
            orbitManifest = ReadMaterialLightingManifest("WorldsYetUnseen.Client.Assets.OrbitDemo.manifest.json"),
            treeManifest = ReadMaterialLightingManifest(TreeAtlas.Prefix + "manifest.json"),
            selectors = new { PropUvMaterials.Enabled, treeUv = TreeUvMaterials.Enabled, cutout = TreeCutoutMaterials.Enabled, brown = TreeBarkSelection.Brown }, rows,
        };
        await File.WriteAllTextAsync(Path.Combine(output, "proof.json"), JsonSerializer.Serialize(proof, json), token).ConfigureAwait(false);

        D3D12TextureView Cut() => new(terrain.WorldIdentity, _published.View, _published.TerrainRevision, _published.Generation);
        VolumeCamera CameraFor(MaterialLightingPose pose) => new(_published.View, MaterialLightingEye, MaterialLightingForward,
            Vector3.UnitY, .65f, .1f, 64, Vector4.One, new(.08f, .1f, .14f, 1)) { Sunlight = pose.Sunlight };
        async Task Prepare(MaterialLightingPose pose)
        {
            var palette = materials.CreatePalette(++revision, true);
            for (int attempt = 0; attempt < OrbitTerrainMaterials.MaximumPreparationFrames; attempt++)
            {
                if (materials.Publish(textures, Cut(), false, palette, true) == OrbitTerrainMaterials.Scheduling.Stopped)
                    throw new InvalidOperationException("The lighting appearance was rejected.");
                _ = await Present(pose, "prepare", false).ConfigureAwait(false);
                if (materials.IsResident(textures, Cut(), false) && props.ReadStatistics() is { Instances: 2, Draws: 2, PayloadBytes: 0 }) return;
            }
            throw new InvalidOperationException("The lighting fixture did not finish bounded preparation.");
        }
        void PublishControl(string material, ulong controlRevision)
        {
            var terrainEntries = materials.CreatePalette(controlRevision, true).Entries.ToArray();
            var propEntries = materials.PropPalette!.Entries.ToArray();
            if (material == "RocksGround05")
            {
                for (int i = 0; i < terrainEntries.Length; i++)
                    if (terrainEntries[i].MaterialId == (ushort)ReferenceTerrainMaterial.OchreStone)
                        terrainEntries[i] = terrainEntries[i] with { Descriptor = WithoutTextures(terrainEntries[i].Descriptor) };
            }
            else
            {
                uint selected = material == "PineBark" ? TreeUvMaterials.MaterialKey : PropUvMaterials.MaterialKey;
                for (int i = 0; i < propEntries.Length; i++)
                    if (propEntries[i].MaterialId == selected)
                        propEntries[i] = propEntries[i] with { Descriptor = WithoutTextures(propEntries[i].Descriptor) };
            }
            var targets = materials.Targets.ToArray().Where(target => material switch
            {
                "PineBark" => !target.Slot.IsProp || target.Slot.PropMaterial != TreeUvMaterials.MaterialKey,
                "Rock01" => !target.Slot.IsProp || target.Slot.PropMaterial != PropUvMaterials.MaterialKey,
                _ => target.Slot.IsProp || target.Slot.Material != (ushort)ReferenceTerrainMaterial.OchreStone,
            }).ToArray();
            if (!textures.PublishMaterials(Cut(), new(controlRevision, terrainEntries), new(controlRevision, propEntries), targets))
                throw new InvalidOperationException("The selected material control was rejected.");
        }
        async Task<SkyPixels?> Present(MaterialLightingPose pose, string name, bool capturePixels)
        {
            var hostBefore = window.Read();
            if (capturePixels || stableWindow.HasValue)
            {
                if (hostBefore.Phase != HostWindowPhase.Open || !hostBefore.Focused ||
                    hostBefore.ClientWidth <= 0 || hostBefore.ClientHeight <= 0 ||
                    reference1080p && (hostBefore.ClientWidth != 1920 || hostBefore.ClientHeight != 1080) ||
                    stableWindow is { } held && hostBefore != held)
                    throw new InvalidOperationException("The lighting capture window lost focus, extent or its held revision.");
            }
            var begin = await BeginAsync(token).ConfigureAwait(false);
            terrain.BeginTick(begin);
            Finish(await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
            var sequence = ++_sequence;
            if (capturePixels) depthCapture?.Arm(sequence);
            RequireFrame(renderer.TrySubmitVolumeCamera(_published.Generation, sequence, CameraFor(pose)));
            D3D12ResourceSnapshot snapshot = default;
            await WaitAsync(renderer, () => renderer.Read().LastPresentedSequence >= sequence &&
                renderer.TryReadResourceDiagnostics(out snapshot) && snapshot.FrameSequence == sequence &&
                snapshot.RetiredPresentSequence == sequence, token).ConfigureAwait(false);
            Drain(terrain);
            if (!capturePixels) return null;
            var statistics = props.ReadStatistics();
            if (statistics is not { Instances: 2, Draws: 2, PayloadBytes: 0 } || statistics.UploadBytes != statistics.MetadataBytes)
                throw new InvalidOperationException("The fixed subjects were not stably drawn.");
            var geometry = snapshot.GetBalance(D3D12ResourceOwner.Props);
            if (stableGeometry is { } previous && (geometry.Live != previous.Live || geometry.LiveBytes != previous.LiveBytes))
                throw new InvalidOperationException("The fixed prop backing changed.");
            stableGeometry = geometry;
            var size = renderer.Read();
            if (size.AppliedWidth != hostBefore.ClientWidth || size.AppliedHeight != hostBefore.ClientHeight || window.Read() != hostBefore)
                throw new InvalidOperationException("The lighting capture surface changed before capture.");
            capture.RequireUnobstructed(size.AppliedWidth, size.AppliedHeight);
            var guardedClient = SkyPixels.RequireMaterialClientUnobstructed(size.AppliedWidth, size.AppliedHeight);
            var pixels = SkyPixels.Capture(size.AppliedWidth, size.AppliedHeight, clientSurface: true);
            var guardedAfter = SkyPixels.RequireMaterialClientUnobstructed(size.AppliedWidth, size.AppliedHeight);
            capture.RequireUnobstructed(size.AppliedWidth, size.AppliedHeight);
            var after = renderer.Read();
            if (reference1080p && !GameHost.MaterialReferenceExtentMatches(size.AppliedWidth, size.AppliedHeight, pixels.Width, pixels.Height))
                throw new InvalidOperationException($"The material reference requires native and captured 1920x1080 pixels without desktop scaling: native={size.AppliedWidth}x{size.AppliedHeight}, capture={pixels.Width}x{pixels.Height}.");
            if (guardedAfter != guardedClient || pixels.Width != guardedClient.Rectangle.Right - guardedClient.Rectangle.Left ||
                pixels.Height != guardedClient.Rectangle.Bottom - guardedClient.Rectangle.Top ||
                window.Read() != hostBefore || after.AppliedWidth != size.AppliedWidth || after.AppliedHeight != size.AppliedHeight ||
                after.LastPresentedSequence != sequence)
                throw new InvalidOperationException("The lighting capture window or presentation changed during capture.");
            var nativeReadback = depthCapture is null ? null :
                await depthCapture.WriteAsync(renderer, sequence, output, name, guardedClient.Window, token).ConfigureAwait(false);
            stableWindow ??= hostBefore;
            pixels.SaveBmp(Path.Combine(output, name + ".bmp"));
            var residency = materials.Targets.ToArray().Select(target => new
            {
                target, readable = textures.TryReadResidency(Cut(), target, out var resident), resident,
            }).ToArray();
            rows.Add(new { name, sequence, camera = CameraFor(pose), publication = _published, statistics, geometry,
                host = hostBefore, nativeWidth = size.AppliedWidth, nativeHeight = size.AppliedHeight, captureWidth = pixels.Width, captureHeight = pixels.Height,
                pixelSha256 = SkyPixels.PropProofDigest(pixels), nativeReadback,
                readbackBacking = snapshot.GetBalance(D3D12ResourceOwner.Readback),
                residency, usage = textures.ReadUsage(), texture = renderer.ReadTextureDiagnostics() });
            // Persist each settled sample so an early failed control keeps its actual inputs/evidence.
            await File.WriteAllTextAsync(Path.Combine(output, "samples.json"), JsonSerializer.Serialize(rows, json), token).ConfigureAwait(false);
            return pixels;
        }
    }

    private static PbrMaterialDescriptor WithoutTextures(PbrMaterialDescriptor material) =>
        new(material.BaseColor, material.Metallic, material.Roughness, material.AmbientOcclusion, material.Emissive,
            material.NormalStrength, occlusionTextureStrength: material.OcclusionTextureStrength);

    private static object ReadMaterialLightingManifest(string name)
    {
        using var source = typeof(OrbitTerrainMaterials).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidDataException("Missing lighting fixture manifest: " + name);
        if (source.Length is <= 0 or > 16384) throw new InvalidDataException("Lighting fixture manifest exceeds its bound.");
        var bytes = new byte[(int)source.Length];
        source.ReadExactly(bytes);
        using var document = JsonDocument.Parse(bytes);
        return new { resource = name, sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes)), content = document.RootElement.Clone() };
    }

    private readonly record struct MaterialLightingPose(string Name, RenderSunlight Sunlight)
    {
        public double ElevationDegrees => Math.Asin(Math.Clamp(Sunlight.Direction.Y, -1, 1)) * 180 / Math.PI;
    }
    private static MaterialLightingPose Pose(int index) => index switch
    {
        0 => new("Day", new(Vector3.Normalize(new(.5f, .8f, 1)), new(.8f), new(.35f))),
        1 => new("LowSun", new(LowSunDirection(), new(.7f, .42f, .22f), new(.18f, .21f, .28f))),
        2 => new("Night", new(Vector3.Normalize(new(.5f, -.8f, 1)), Vector3.Zero, new(.08f, .10f, .16f))),
        _ => throw new ArgumentOutOfRangeException(nameof(index)),
    };

    private static Vector3 LowSunDirection()
    {
        const double elevation = 5 * Math.PI / 180;
        var azimuth = Vector2.Normalize(new(.8f, 1));
        return new((float)Math.Cos(elevation) * azimuth.X, (float)Math.Sin(elevation), (float)Math.Cos(elevation) * azimuth.Y);
    }

}

internal sealed partial class SkyPixels
{
    internal readonly record struct MaterialCaptureRectangle(int Left, int Top, int Right, int Bottom);

    // Conservative pre/post observation, not an atomic guarantee against transient overlay races.
    internal static (nint Window, MaterialCaptureRectangle Rectangle) RequireMaterialClientUnobstructed(int width, int height)
    {
        using var dpi = new CaptureDpiScope();
        using var process = System.Diagnostics.Process.GetCurrentProcess();
        var target = process.MainWindowHandle;
        if (target == 0 || GetWindowThreadProcessId(target, out var owner) == 0 || owner != (uint)Environment.ProcessId ||
            !IsMaterialWindowVisible(target))
            throw new InvalidOperationException("The material capture target is not a visible window owned by this process.");
        PhysicalClientBounds(target, ref width, ref height, out var origin, upperTwoThirds: false);
        var client = new MaterialCaptureRectangle(origin.X, origin.Y, checked(origin.X + width), checked(origin.Y + height));
        if (client.Left >= client.Right || client.Top >= client.Bottom)
            throw new InvalidOperationException("The material capture client bounds are empty.");
        var current = GetMaterialTopWindow(0);
        // GetWindow can cycle if the Z order changes. Bound the complete walk and fail closed.
        for (int count = 0; count < 4096 && current != 0; count++)
        {
            if (current == target)
            {
                if (GetWindowThreadProcessId(target, out owner) == 0 || owner != (uint)Environment.ProcessId)
                    throw new InvalidOperationException("The material capture target ownership changed.");
                return (target, client);
            }
            if (GetWindowThreadProcessId(current, out var aboveOwner) == 0 || aboveOwner == 0)
                throw new InvalidOperationException("The material capture window inventory changed during inspection.");
            if (IsMaterialWindowVisible(current))
            {
                if (!GetMaterialWindowRect(current, out var rectangle))
                    throw new InvalidOperationException("A window above the material client could not be inspected.");
                if (rectangle.Left > rectangle.Right || rectangle.Top > rectangle.Bottom)
                    throw new InvalidOperationException("A window above the material client has invalid rectangle bounds.");
                var above = new MaterialCaptureRectangle(rectangle.Left, rectangle.Top, rectangle.Right, rectangle.Bottom);
                // Include same-process popups and conservative rectangular bounds of layered windows.
                // Cloaked windows are also conservatively retained, without interpreting a failed DWM query.
                if (MaterialCaptureIntersects(client, above))
                    throw new InvalidOperationException("A visible window above the material capture target intersects its client rectangle.");
            }
            current = GetMaterialWindow(current, 2); // GW_HWNDNEXT: next lower top-level window.
        }
        throw new InvalidOperationException("The material capture Z-order inspection did not reach its owned target within the bound.");
    }

    private static bool MaterialCaptureIntersects(MaterialCaptureRectangle a, MaterialCaptureRectangle b) =>
        a.Left < a.Right && a.Top < a.Bottom && b.Left < b.Right && b.Top < b.Bottom &&
        a.Left < b.Right && b.Left < a.Right && a.Top < b.Bottom && b.Top < a.Bottom;

    // Pure managed checks; this method does not enumerate windows or capture any desktop pixels.
    internal static void VerifyMaterialCaptureGeometry()
    {
        var client = new MaterialCaptureRectangle(0, 0, 100, 100);
        var interior = new MaterialCaptureRectangle(10, 10, 20, 20);
        Require(MaterialCaptureIntersects(client, interior), "Interior occluder was missed.");
        foreach (var point in new (int X, int Y)[] { (1, 1), (98, 1), (1, 98), (98, 98), (50, 50) })
            Require(!MaterialCaptureIntersects(interior, new(point.X, point.Y, point.X + 1, point.Y + 1)),
                "The interior regression fixture must evade the old four-corner-and-center probes.");
        var negative = new MaterialCaptureRectangle(-1920, -300, -960, 240);
        Require(MaterialCaptureIntersects(negative, new(-1800, -250, -1700, -200)), "Negative-monitor intersection was missed.");
        Require(!MaterialCaptureIntersects(negative, new(-960, -300, -800, 240)), "Edge-touching bounds overlap.");
        Require(MaterialCaptureIntersects(client, new(-10, -10, 110, 110)), "Full-cover occluder was missed.");
        Require(!MaterialCaptureIntersects(client, new(100, 0, 110, 100)) &&
            !MaterialCaptureIntersects(client, new(0, 100, 100, 110)) &&
            !MaterialCaptureIntersects(client, new(101, 101, 110, 110)), "Disjoint or edge-touching bounds overlap.");
        Require(!MaterialCaptureIntersects(client, new(10, 10, 10, 20)) &&
            !MaterialCaptureIntersects(client, new(10, 10, 20, 10)) &&
            !MaterialCaptureIntersects(new(0, 0, 0, 0), client), "Empty bounds overlap.");
        Require(!MaterialCaptureIntersects(client, new(20, 20, 10, 10)), "Inverted bounds overlap.");
        static void Require(bool valid, string message)
        {
            if (!valid) throw new InvalidOperationException(message);
        }
    }

    [LibraryImport("user32.dll", EntryPoint = "GetTopWindow")]
    private static partial nint GetMaterialTopWindow(nint window);
    [LibraryImport("user32.dll", EntryPoint = "GetWindow")]
    private static partial nint GetMaterialWindow(nint window, uint command);
    [LibraryImport("user32.dll", EntryPoint = "IsWindowVisible")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsMaterialWindowVisible(nint window);
    [LibraryImport("user32.dll", EntryPoint = "GetWindowRect")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetMaterialWindowRect(nint window, out ClientRectangle rectangle);

    internal static object MaterialLightingWitness(SkyPixels baseline, SkyPixels control, string material, VolumeCamera camera)
    {
        if (baseline.Width != control.Width || baseline.Height != control.Height)
            throw new InvalidOperationException("The material control capture extents differ.");
        // The small authored trunk chart is below the first crown, so foliage cannot stand in for
        // Pine Bark contribution. Project it with the actual capture aspect, never an assumed 16:9.
        var barkA = Project(new(12.96f, 4096.9f, 16.13f));
        var barkB = Project(new(13.06f, 4097.2f, 16.13f));
        (double x0, double y0, double x1, double y1) = material switch
        {
            "PineBark" => (Math.Min(barkA.X, barkB.X), Math.Min(barkA.Y, barkB.Y),
                Math.Max(barkA.X, barkB.X), Math.Max(barkA.Y, barkB.Y)),
            "Rock01" => (.64, .56, .71, .65),
            "RocksGround05" => (.4, .82, .6, .92),
            _ => throw new ArgumentOutOfRangeException(nameof(material)),
        };
        int left = (int)(baseline.Width * x0), right = (int)(baseline.Width * x1);
        int top = (int)(baseline.Height * y0), bottom = (int)(baseline.Height * y1);
        if (left < 0 || top < 0 || right > baseline.Width || bottom > baseline.Height || left >= right || top >= bottom)
            throw new InvalidOperationException("The material interior region is outside the actual capture.");
        int changed = 0, maximum = 0;
        for (int y = top; y < bottom; y++)
            for (int x = left; x < right; x++)
            {
                int offset = (y * baseline.Width + x) * 4;
                int delta = Math.Max(Math.Abs(baseline.Colors[offset] - control.Colors[offset]),
                    Math.Max(Math.Abs(baseline.Colors[offset + 1] - control.Colors[offset + 1]),
                        Math.Abs(baseline.Colors[offset + 2] - control.Colors[offset + 2])));
                if (delta >= 2) changed++;
                maximum = Math.Max(maximum, delta);
            }
        if (changed < 8) throw new InvalidOperationException($"No positive interior RGB contribution for {material}: {changed} pixels, max delta {maximum}.");
        return new { left, top, right, bottom, changedPixels = changed, maximumChannelDelta = maximum,
            captureAspect = (double)baseline.Width / baseline.Height, fixedOpaqueGeometry = true, depthReadback = false };

        Vector2 Project(Vector3 point)
        {
            var eye = new Vector3((float)camera.Position.X, (float)camera.Position.Y, (float)camera.Position.Z);
            var matrix = Matrix4x4.CreateLookTo(eye, camera.Forward, camera.Up) *
                Matrix4x4.CreatePerspectiveFieldOfView(camera.FieldOfView, (float)baseline.Width / baseline.Height, camera.NearPlane, camera.FarPlane);
            var clip = Vector4.Transform(new Vector4(point, 1), matrix);
            if (!float.IsFinite(clip.W) || clip.W <= 0) throw new InvalidOperationException("The bark chart is behind the capture camera.");
            return new(.5f + .5f * clip.X / clip.W, .5f - .5f * clip.Y / clip.W);
        }
    }
}
