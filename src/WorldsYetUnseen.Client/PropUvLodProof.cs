using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using Groundwork.Core;
using Groundwork.Diagnostics;
using Groundwork.Ecs;
using Groundwork.Platform.Windows;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

internal static partial class GameHost
{
    // Bounded correctness fixture, not a timing or installed-reference campaign.
    internal static async Task<int> RunPropUvLodProofAsync(bool warp, string outputDirectory, bool tree = false)
    {
        var lightingProof = Environment.GetEnvironmentVariable("WYU_MATERIAL_LIGHTING_PROOF");
        if (lightingProof is "1" or "1080p" or "1080p-depth")
        {
            if (!tree)
            {
                Console.Error.WriteLine("The material lighting proof requires the isolated opaque tree proof mode.");
                return 2;
            }
            return await RunMaterialLightingProofAsync(warp, outputDirectory,
                reference1080p: lightingProof is "1080p" or "1080p-depth", depthProof: lightingProof == "1080p-depth").ConfigureAwait(false);
        }
        if (lightingProof is not (null or "" or "0"))
        {
            Console.Error.WriteLine("WYU_MATERIAL_LIGHTING_PROOF must be 0, 1, 1080p or 1080p-depth.");
            return 2;
        }
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);
        var output = Path.GetFullPath(outputDirectory);
        if (output.Length > 1024 || output.Any(char.IsControl))
            throw new ArgumentException("Invalid prop UV proof directory.", nameof(outputDirectory));
        Directory.CreateDirectory(output);
        if ((File.GetAttributes(output) & FileAttributes.ReparsePoint) != 0 || Directory.EnumerateFileSystemEntries(output).Any())
            throw new InvalidOperationException("The prop UV proof requires an empty regular output directory.");
        if (!PropUvMaterials.Enabled)
            throw new InvalidOperationException("Enable the cooked Orbit PBR/Boulder UV-material selectors before running the proof.");
        if (tree && !TreeUvMaterials.Enabled)
            throw new InvalidOperationException("Enable the explicit tree UV-material selector before running the tree proof.");
        if (tree && TreeCutoutMaterials.Enabled)
            TreeCutoutMaterialProof.Run();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var token = deadline.Token;
        var clock = TimeProvider.System;
        var timing = new RuntimeTimingLimits(TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(15));
        var budget = new ProcessResourceBudget(new ProcessResourceLimits(1, RuntimeQuota));
        using var reservation = budget.TryReserveRuntime(RuntimeQuota)
            ?? throw new InvalidOperationException("Could not reserve the prop UV proof runtime.");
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
            if (!runtime.TryAllocateWorldId(out var id))
                throw new InvalidOperationException("Could not allocate the prop UV proof world.");
            var world = runtime.OpenWorld(id, WorldQuota,
                new BarrierSupervisorPolicy(WorldQuota.Diagnostics.RequiredEvidenceRecords),
                new CaveInventory(id, InventoryState.Empty), new ExplorationJobScope());
            var planet = new ReferencePlanet(new Guid("42e6b35a-f10b-4354-bbbc-e732f66be9ae"), 42);
            var exploration = new VolumeExploration(world, planet, window, null, null, null, null);
            terrain = exploration.CreateTerrain();
            D3D12PropAsset asset;
            if (tree) asset = TreeUvMaterials.Asset();
            else
            {
                var near = PropUvMaterials.Boulder(0);
                var far = PropUvMaterials.Boulder(1);
                asset = new D3D12PropAsset(new(OrbitDemoPreset.BoulderModel, PropUvMaterials.MaterialKey, 1.35f, 128, 18, 23),
                    near.Mesh, far.Mesh) { NearAttributes = near.Attributes, FarAttributes = far.Attributes };
            }
            props = new(new(1, 1, 1, 1, 2), 1, 42, 1, [asset]);
            var materials = OrbitTerrainMaterials.LoadWithPropMaterials(true, tree);
            if (tree && materials.Targets.Length != 12)
                throw new InvalidOperationException("The tree UV proof requires exactly twelve material targets.");
            textures = materials.CreateStream();
            renderer = D3D12Renderer.CreateWithColoredVolumeTerrain(window, runtime.RuntimeOwnership, terrain,
                terrain.View.RendererEpoch, static (_, _) => 0xff808080,
                new(true, true) { EnableResourceSnapshots = true, ObservedPropModel = tree ? TreeUvMaterials.ModelKey : OrbitDemoPreset.BoulderModel,
                    ObservedPropMaterial = tree ? TreeUvMaterials.MaterialKey : PropUvMaterials.MaterialKey }, warp, TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(15));
            renderer.AttachPropCells(props);
            renderer.AttachTextureHandoff(textures);
            await renderer.InitializeAsync(context, token).ConfigureAwait(false);
            await renderer.StartAsync(token).ConfigureAwait(false);
            await exploration.RunPropUvLodSceneAsync(terrain, renderer, props, textures, materials, asset, output, token, tree)
                .ConfigureAwait(false);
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
        if (failure is null)
        {
            try
            {
                var cleanup = new
                {
                    props = props?.ReadStatistics(), textures = textures?.ReadUsage(),
                    terrain = terrain is null ? null : new { terrain.Statistics.Readers, terrain.Statistics.Generations,
                        usedIsZero = terrain.Statistics.Used == default, terrain.Statistics.Used.CpuBytes,
                        terrain.Statistics.Used.NativeBytes },
                    renderer = renderer is null ? null : new { renderer.Read().LastPresentedSequence,
                        renderer.Read().AppliedWidth, renderer.Read().AppliedHeight },
                };
                await File.WriteAllTextAsync(Path.Combine(output, "cleanup.json"),
                    JsonSerializer.Serialize(cleanup), CancellationToken.None).ConfigureAwait(false);
                if (renderer is null || props is null || props.ReadStatistics().NativeBytes != 0 ||
                    textures is null || textures.ReadUsage() != default(D3D12TextureUsage) ||
                    terrain?.Statistics is not { Readers: 0, Generations: 0 } settled || settled.Used != default)
                    throw new InvalidOperationException("The prop UV proof retained resources or credits: " +
                        JsonSerializer.Serialize(cleanup));
                DesktopSmoke.VerifyShutdown(renderer, requireDebugLayer: true, requireNvidia: !warp, useWarp: warp);
                await File.WriteAllTextAsync(Path.Combine(output, "shutdown.json"),
                    JsonSerializer.Serialize(renderer.ReadDiagnostics()), CancellationToken.None).ConfigureAwait(false);
                Console.WriteLine(tree && TreeCutoutMaterials.Enabled ?
                    "PASS: native cutout tree material draws, repeated 22/28 m LOD hysteresis, rotation, rebase and clean shutdown; captures require visual review." :
                    tree ? "PASS: native tree UV lighting, repeated 22/28 m LOD hysteresis, rotation, rebase and clean shutdown." :
                    "PASS: native prop UV lighting, repeated 18/23 m LOD hysteresis, rotation, rebase and clean shutdown.");
                return 0;
            }
            catch (Exception error) { failure = error; }
        }
        Console.Error.WriteLine(failure);
        return 1;
    }
}

internal sealed partial class VolumeExploration
{
    internal async Task RunPropUvLodSceneAsync(VolumeStreamingCoordinator terrain, D3D12Renderer renderer,
        D3D12PropCells props, D3D12TextureHandoff textures, OrbitTerrainMaterials materials, D3D12PropAsset asset,
        string output, CancellationToken token, bool tree = false)
    {
        var player = await OpenTerrainAsync(terrain, renderer, token).ConfigureAwait(false);
        var center = player.Position with { Y = player.Position.Y + 100 };
        ulong sceneRevision = 0;
        var orientation = Quaternion.Identity;
        uint NeutralTint() => tree ? TreeUvMaterials.InstanceTint(asset, 0xff286933) : PropUvMaterials.InstanceTint(asset, 0xff8d8e99);
        var tint = NeutralTint();
        double nearSample = tree ? 21 : 17;
        double promoteSample = tree ? 21.9 : 17.9;
        double demoteSample = tree ? 28.1 : 23.1;
        Stage();
        using var capture = new SkyPixels.CaptureWindow();
        var rows = new List<object>(48);
        D3D12ResourceBalance? stableGeometry = null;
        for (int warmup = 0; warmup < OrbitTerrainMaterials.MaximumPreparationFrames; warmup++)
        {
            await Present(nearSample, captureFrame: false, "warmup", null).ConfigureAwait(false);
            if (materials.IsResident(textures, View(), false) && props.ReadStatistics() is { Instances: 1, Draws: 1, PayloadBytes: 0 })
                break;
        }
        if (!materials.IsResident(textures, View(), false))
            throw new InvalidOperationException("The prop UV proof did not finish bounded texture preparation.");
        var neutral = await Present(nearSample, true, "neutral-albedo", 0, ambientOnly: true).ConfigureAwait(false);
        // Controlled common attenuation factor: tree uses this solely as a diagnostic,
        // never as a substitute for its actual legacy tree tint (0xff286933).
        tint = 0xff8d8e99;
        Stage(replace: true);
        _ = await Present(nearSample, false, tree ? "controlled-tint-install" : "legacy-tint-install", null, ambientOnly: true).ConfigureAwait(false);
        var multiplied = await Present(nearSample, true, tree ? "controlled-common-double-tint" : "legacy-double-tint", 0, ambientOnly: true).ConfigureAwait(false);
        var ratio = SkyPixels.VerifyPropTintImprovement(multiplied!, neutral!);
        tint = NeutralTint();
        Stage(replace: true);
        _ = await Present(nearSample, false, "corrected-tint-install", null).ConfigureAwait(false);
        double[] distances = tree ? [21, 25, 27.9, 28.1, 30, 25, 22.1, 21.9, 21] : [17, 20, 22.9, 23.1, 25, 20, 18.1, 17.9, 17];
        int[] lods = [0, 0, 0, 1, 1, 1, 1, 0, 0];
        var cyclePixels = new string[distances.Length];
        for (int cycle = 0; cycle < 2; cycle++)
            for (int index = 0; index < distances.Length; index++)
            {
                var pixels = await Present(distances[index], true, $"cycle-{cycle}-{index:D2}", lods[index]).ConfigureAwait(false);
                var digest = SkyPixels.PropProofDigest(pixels!);
                if (cycle == 0) cyclePixels[index] = digest;
                else if (cyclePixels[index] != digest)
                    throw new InvalidOperationException($"Repeated LOD cycle changed pixels at distance {distances[index]}.");
            }
        orientation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, .7f);
        Stage(replace: true);
        _ = await Present(nearSample, false, "rotated-install", null).ConfigureAwait(false);
        _ = await Present(nearSample, true, "rotated-near", 0).ConfigureAwait(false);
        _ = await Present(demoteSample, true, "rotated-far", 1).ConfigureAwait(false);
        var beforeRebase = await Present(promoteSample, true, "before-rebase", 0).ConfigureAwait(false);
        if (!terrain.View.Frame.TryRebase(player.Position with { X = player.Position.X + 24 }, out var shifted) ||
            await LoadAsync(terrain, renderer, player.Position, player.Heading, shifted, token).ConfigureAwait(false) !=
                TerrainPublicationOutcome.Presented || terrain.View.Frame != shifted)
            throw new InvalidOperationException("The prop UV proof did not publish its shifted origin.");
        Stage();
        for (int warmup = 0; warmup < OrbitTerrainMaterials.MaximumPreparationFrames; warmup++)
        {
            _ = await Present(promoteSample, false, "rebase-prepare", null).ConfigureAwait(false);
            if (materials.IsResident(textures, View(), false) && props.ReadStatistics().PayloadBytes == 0) break;
        }
        var afterRebase = await Present(promoteSample, true, "after-rebase", 0).ConfigureAwait(false);
        var rebasePixels = SkyPixels.VerifyPropRebase(beforeRebase!, afterRebase!);
        _ = await Present(demoteSample, true, "rebased-far", 1).ConfigureAwait(false);
        _ = await Present(promoteSample, true, "rebased-near", 0).ConfigureAwait(false);
        object proof = tree ? new
        {
            scope = "bounded-native-correctness-only", seed = 42, mapping = TreeUvMaterials.MappingVersion,
            nearEnter = 22, nearExit = 28, instance = new PropInstanceId(42, 1, default, 0),
            material = TreeUvMaterials.MaterialKey, sourceNear = asset.NearAttributes?.SourceSha256,
            sourceFar = asset.FarAttributes?.SourceSha256,
            alphaMaskRequired = asset.AlphaMaskRequired, alphaMaskCutoff = TreeCutoutMaterials.Enabled ? TreeCutoutMaterials.Cutoff : (float?)null,
            tintComparison = "controlled-common-stone-attenuation-factor-not-legacy-tree",
            controlledDiagnosticTint = 0xff8d8e99u, actualLegacyTreeTint = 0xff286933u,
            neutralTreeTint = NeutralTint(), correctedToControlledSubjectLuminance = ratio,
            mapTargets = materials.Targets.Length, cyclePixelSha256 = cyclePixels,
            rebase = new { rebasePixels.ChangedPixels, rebasePixels.MaximumChannelDelta, rebasePixels.Pixels }, rows,
        } : new
        {
            scope = "bounded-native-correctness-only", seed = 42, mapping = PropUvMaterials.MappingVersion,
            nearEnter = 18, nearExit = 23, instance = new PropInstanceId(42, 1, default, 0),
            material = PropUvMaterials.MaterialKey, sourceNear = asset.NearAttributes?.SourceSha256,
            sourceFar = asset.FarAttributes?.SourceSha256, correctedToLegacySubjectLuminance = ratio,
            cyclePixelSha256 = cyclePixels,
            rebase = new { rebasePixels.ChangedPixels, rebasePixels.MaximumChannelDelta, rebasePixels.Pixels }, rows,
        };
        await File.WriteAllTextAsync(Path.Combine(output, "proof.json"), JsonSerializer.Serialize(proof), token).ConfigureAwait(false);

        D3D12TextureView View() => new(terrain.WorldIdentity, _published.View, _published.TerrainRevision, _published.Generation);
        void Stage(bool replace = false)
        {
            var publication = new PropPublication(terrain.WorldIdentity, _published.View.RendererEpoch,
                _published.TerrainRevision, _published.Generation);
            if (replace)
            {
                if (!props.TryReviseCoverage(publication, [default], [default], [default], ++sceneRevision))
                    throw new InvalidOperationException("The proof replacement was not admitted.");
            }
            else props.Publish(publication, [default]);
            if (props.TryRequest(default, 1, out var request) != PropCellResult.Accepted ||
                props.TryStage(request, new(center.X, center.Y, center.Z),
                    [new(0, 0, Vector3.Zero, orientation, 1, tint)]) != PropCellResult.Accepted)
                throw new InvalidOperationException("The proof prop cell was not admitted.");
        }
        async Task<SkyPixels?> Present(double distance, bool captureFrame, string name, int? expectedLod, bool ambientOnly = false)
        {
            var begin = await BeginAsync(token).ConfigureAwait(false);
            terrain.BeginTick(begin);
            Finish(await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
            var cut = View();
            if (materials.Publish(textures, cut, false, null, true) == OrbitTerrainMaterials.Scheduling.Stopped)
                throw new InvalidOperationException("The proof appearance cut was rejected.");
            // LOD measures distance from the unchanged instance origin. Raise the tree eye
            // to half height, compensating Z so requested 22/28 m probes stay exact.
            const double treeEyeHeight = 2.1;
            var eye = tree ? center with { Y = center.Y + treeEyeHeight, Z = center.Z + Math.Sqrt(distance * distance - treeEyeHeight * treeEyeHeight) }
                : center with { Z = center.Z + distance };
            var camera = new VolumeCamera(_published.View, eye, -Vector3.UnitZ, Vector3.UnitY,
                tree ? .28f : .18f, .1f, 64, Vector4.One, new(.12f, .12f, .12f, 1))
            {
                Sunlight = ambientOnly ? new(Vector3.UnitZ, Vector3.Zero, Vector3.One) :
                    new(Vector3.Normalize(new(.5f, .8f, 1)), new(.8f), new(.35f)),
            };
            var sequence = ++_sequence;
            RequireFrame(renderer.TrySubmitVolumeCamera(_published.Generation, sequence, camera));
            D3D12ResourceSnapshot snapshot = default;
            await WaitAsync(renderer, () => renderer.Read().LastPresentedSequence >= sequence &&
                renderer.TryReadResourceDiagnostics(out snapshot) && snapshot.FrameSequence == sequence &&
                snapshot.RetiredPresentSequence == sequence, token).ConfigureAwait(false);
            Drain(terrain);
            var statistics = props.ReadStatistics();
            var near = snapshot.ObservedNearPropDraw;
            var far = snapshot.ObservedFarPropDraw;
            if (expectedLod is { } lod && (statistics.Instances != 1 || statistics.Draws != 1 ||
                (lod == 0 ? near.Instances != 1 || far.Instances != 0 : far.Instances != 1 || near.Instances != 0) ||
                (lod == 0 ? near.IndicesPerInstance != asset.Near.Indices.Length : far.IndicesPerInstance != asset.Far.Indices.Length)))
                throw new InvalidOperationException($"Native LOD mismatch at {name}/{distance}: near={near}, far={far}, props={statistics}.");
            if (captureFrame)
            {
                if (statistics.UploadBytes != statistics.MetadataBytes || statistics.PayloadBytes != 0 || !materials.IsResident(textures, cut, false))
                    throw new InvalidOperationException($"Camera-only sample {name} uploaded mesh/instance payload or sampled incomplete maps.");
                var geometry = snapshot.GetBalance(D3D12ResourceOwner.Props);
                if (stableGeometry is { } previous && (geometry.Live != previous.Live || geometry.LiveBytes != previous.LiveBytes))
                    throw new InvalidOperationException("The native prop geometry backing changed across the proof.");
                stableGeometry = geometry;
                var size = renderer.Read();
                capture.RequireUnobstructed(size.AppliedWidth, size.AppliedHeight);
                var pixels = SkyPixels.Capture(size.AppliedWidth, size.AppliedHeight, clientSurface: true);
                pixels.SaveBmp(Path.Combine(output, name + ".bmp"));
                rows.Add(new { name, sequence, distance, expectedLod, near, far, statistics,
                    origin = _published.View.Frame, generation = _published.Generation,
                    mapsResident = true, nativeWidth = size.AppliedWidth, nativeHeight = size.AppliedHeight,
                    captureWidth = pixels.Width, captureHeight = pixels.Height,
                    texture = renderer.ReadTextureDiagnostics(), geometry });
                return pixels;
            }
            return null;
        }
    }
}

internal sealed partial class SkyPixels
{
    internal static string PropProofDigest(SkyPixels image) => Convert.ToHexString(SHA256.HashData(image.Colors));

    internal static (int ChangedPixels, int MaximumChannelDelta, int Pixels) VerifyPropRebase(SkyPixels before, SkyPixels after)
    {
        if (before.Width != after.Width || before.Height != after.Height)
            throw new InvalidOperationException("Prop rebase capture extents differ.");
        int changed = 0, maximum = 0;
        for (int index = 0; index < before.Colors.Length; index += 4)
        {
            var delta = Math.Max(Math.Abs(before.Colors[index] - after.Colors[index]),
                Math.Max(Math.Abs(before.Colors[index + 1] - after.Colors[index + 1]),
                    Math.Abs(before.Colors[index + 2] - after.Colors[index + 2])));
            if (delta != 0) changed++;
            maximum = Math.Max(maximum, delta);
        }
        int pixels = before.Width * before.Height;
        // Permit sparse subpixel edge rounding, not a shifted map or an interior color change.
        if (changed > Math.Max(1, pixels / 1000) || maximum > 32)
            throw new InvalidOperationException($"Rebase changed prop pixels beyond the edge tolerance: {changed}/{pixels}, max {maximum}.");
        return (changed, maximum, pixels);
    }

    internal static double VerifyPropTintImprovement(SkyPixels legacy, SkyPixels corrected)
    {
        if (legacy.Width != corrected.Width || legacy.Height != corrected.Height)
            throw new InvalidOperationException("Prop tint comparison capture extents differ.");
        double before = 0, after = 0;
        int changed = 0;
        for (int index = 0; index < legacy.Colors.Length; index += 4)
        {
            if (Math.Abs(legacy.Colors[index] - corrected.Colors[index]) < 2 &&
                Math.Abs(legacy.Colors[index + 1] - corrected.Colors[index + 1]) < 2 &&
                Math.Abs(legacy.Colors[index + 2] - corrected.Colors[index + 2]) < 2) continue;
            before += .0722 * legacy.Colors[index] + .7152 * legacy.Colors[index + 1] + .2126 * legacy.Colors[index + 2];
            after += .0722 * corrected.Colors[index] + .7152 * corrected.Colors[index + 1] + .2126 * corrected.Colors[index + 2];
            changed++;
        }
        var ratio = after / Math.Max(1, before);
        if (changed < 100 || ratio < 1.4 || ratio > 2)
            throw new InvalidOperationException($"Neutral albedo tint did not improve the rendered rock subject: {changed} pixels, luminance ratio {ratio}.");
        return ratio;
    }
}
