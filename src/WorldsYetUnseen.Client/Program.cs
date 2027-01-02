using System.Globalization;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

internal static class Program
{
    internal static bool R1WalkingProofRequested { get; private set; }
    internal static string? R1EditWalkingFixture { get; private set; }
    internal static string? R1SavedOverlapFixture { get; private set; }
    internal static string? CaveFallbackAdapter { get; private set; }
    internal static string? NativeSummitProofRoot { get; private set; }
    internal static bool NativeSummitContinue { get; private set; }

    private static async Task<int> Main(string[] args)
    {
        WindowDpi.UsePhysicalPixels();
        if (args.Contains("--summit-pass-fixture-settle", StringComparer.Ordinal))
        {
            if (args is not ["--summit-pass-fixture-settle", "coast" or "snow", _, _]) return 2;
            return NativeSummitPerformance.SettleFixture(args[1], args[2], args[3]);
        }
        if (args is ["--summit-pass-contract-proof"])
            return SummitPassMeasurements.VerifyContract();
        if (args.Contains("--native-summit-performance", StringComparer.Ordinal))
        {
            if (args is not ["--native-summit-performance", "coast" or "snow", _, _]) return 2;
            return await NativeSummitPerformance.RunAsync(args[1], args[2], args[3]).ConfigureAwait(false);
        }
        if (args is ["--snowfall-proof"])
        {
            GameHost.VerifySnowfall();
            return 0;
        }
        if (args is ["--native-snow-fixture", var snowFixture])
            return GameHost.CreateNativeSnowFixture(snowFixture);
        if (args is ["--native-snow-fixture", var transitionFixture, "transition"])
            return GameHost.CreateNativeSnowFixture(transitionFixture, transition: true);
        if (args.Contains("--native-snow-preview", StringComparer.Ordinal))
        {
            if (args is not ["--native-snow-preview", _]) return 2;
            return await GameHost.RunNativeSnowPreviewAsync(args[1]).ConfigureAwait(false);
        }
        if (args is ["--native-summit-fixture", var summitFixture])
            return GameHost.CreateNativeSummitFixture(summitFixture);
        if (args.Contains("--native-summit-proof", StringComparer.Ordinal))
        {
            if (args is not ["--native-summit-proof", "first" or "continue", _]) return 2;
            NativeSummitProofRoot = NativeSummitFixture.RequireRoot(args[2], existing: true);
            NativeSummitContinue = args[1] == "continue";
            try
            {
                await GameHost.RunNativeSummitProofAsync(NativeSummitProofRoot, NativeSummitContinue).ConfigureAwait(false);
                Console.WriteLine($"PASS: native Summit Sea scripted {args[1]} session.");
                return 0;
            }
            finally { NativeSummitProofRoot = null; NativeSummitContinue = false; }
        }
        if (args is ["--cave-fallback-fixture", _])
            return GameHost.CreateCaveFallbackFixture(args[1]);
        if (args is ["--cave-fallback-proof", _] or ["--cave-fallback-proof", _, "warp" or "hardware"])
        {
            var fixture = Path.GetFullPath(args[1]);
            if (!CaveFallbackFixture.IsComplete(fixture)) return 2;
            CaveFallbackAdapter = args.Length == 3 ? args[2] : "warp";
            try { return await Main(["--construction-motion-proof", fixture]).ConfigureAwait(false); }
            finally { CaveFallbackAdapter = null; }
        }
        if (args.Contains("--r1-walking-overlap-fixture", StringComparer.Ordinal))
        {
            if (args is not ["--r1-walking-overlap-fixture", _, _]) return 2;
            return R1SavedOverlapInputs.Create(args[1], args[2]);
        }
        if (args.Contains("--r1-walking-overlap-proof", StringComparer.Ordinal))
        {
            if (args is not ["--r1-walking-overlap-proof", _]) return 2;
            var fixture = R1SavedOverlapInputs.CheckRoot(args[1]);
            R1SavedOverlapInputs.RequireMarker(fixture);
            _ = R1SavedOverlapInputs.Hashes(fixture);
            R1SavedOverlapFixture = fixture;
            try { return await Main(["--r1-walking-proof", fixture]).ConfigureAwait(false); }
            finally { R1SavedOverlapFixture = null; }
        }
        if (args.Contains("--r1-walking-edit-proof", StringComparer.Ordinal))
        {
            if (args is not ["--r1-walking-edit-proof", _]) return 2;
            if (!Path.IsPathFullyQualified(args[1])) return 2;
            var fixture = Path.TrimEndingDirectorySeparator(Path.GetFullPath(args[1]));
            R1EditWalkingFixture = fixture;
            try { return await Main(["--r1-walking-proof", fixture]).ConfigureAwait(false); }
            finally { R1EditWalkingFixture = null; }
        }
        if (args.Contains("--r1-walking-contact-cpu-proof", StringComparer.Ordinal))
        {
            if (args is not ["--r1-walking-contact-cpu-proof", _]) return 2;
            return GameHost.RunR1WalkingContactCpuProof(args[1]);
        }
        if (args.Contains("--r1-walking-cpu-proof", StringComparer.Ordinal))
        {
            if (args is not ["--r1-walking-cpu-proof", _]) return 2;
            return GameHost.RunR1WalkingCpuProof(args[1]);
        }
        if (args.Contains("--r1-walking-proof", StringComparer.Ordinal))
        {
            if (args is not ["--r1-walking-proof", _]) return 2;
            R1WalkingProofRequested = true;
            try { return await Main(["--construction-motion-proof", args[1]]).ConfigureAwait(false); }
            finally { R1WalkingProofRequested = false; }
        }
        if (args.Contains("--retained-exact-slide-proof", StringComparer.Ordinal))
        {
            if (args.Length != 2 || args[0] != "--retained-exact-slide-proof")
            {
                Console.Error.WriteLine("Usage: --retained-exact-slide-proof <absolute-retained-R5-packet>; no preview combinations.");
                return 2;
            }
            return RetainedExactSlideProof.Run(args[1]);
        }
        if (args is ["--walking-preview-proof"]) return WalkingPreviewProof.Run();
        if (args is ["--feature-soak-proof", var soakSessions]) return GameHost.RunFeatureSoak(soakSessions);
        if (args is ["--spatial-audio-proof"]) return GameplayAudioProof.Run();
        if (args.Contains("--spatial-audio-preview", StringComparer.Ordinal) &&
            (args.Length != 2 || args[0] != "--spatial-audio-preview" ||
             string.IsNullOrWhiteSpace(args[1]) || args[1].StartsWith("--", StringComparison.Ordinal)))
        {
            Console.Error.WriteLine("Usage: --spatial-audio-preview <preview-root>; do not combine preview modes.");
            return 2;
        }
        if (args.Contains(GameInterface.Argument, StringComparer.Ordinal))
        {
            GameInterface.Requested = true;
            args = args.Where(value => value != GameInterface.Argument).ToArray();
        }
        int audioFlags = args.Count(value => value == "--preview-spatial-audio");
        if (audioFlags > 1) { Console.Error.WriteLine("Specify --preview-spatial-audio only once."); return 2; }
        if (audioFlags == 1)
        {
            VolumeExploration.SpatialAudioPreviewRequested = true;
            args = args.Where(value => value != "--preview-spatial-audio").ToArray();
            if (args.Length == 0) { Console.Error.WriteLine("Audio preview requires an existing playable volume mode."); return 2; }
        }
        // Pure classification follows audio flag normalization; malformed launches grant no exception.
        var worldTreeRequest = VolumeTreeMaterialPreview.IsRequested(args);
        var cutoutMode = args is ["--tree-cutout-preview"] or ["--tree-cutout-material-contract-proof"] or
            ["--tree-cutout-lod-proof", "hardware" or "warp", _];
        var treeMode = cutoutMode || args is ["--tree-uv-preview"] or ["--tree-material-contract-proof"] or
            ["--tree-uv-lod-proof", "hardware" or "warp", _];
        if (Environment.GetEnvironmentVariable("WYU_TREE_CUTOUT_MATERIALS") == "1" && !cutoutMode && !worldTreeRequest)
        {
            Console.Error.WriteLine("Tree cutout materials require an isolated --tree-cutout-preview, --tree-cutout-material-contract-proof or --tree-cutout-lod-proof mode.");
            return 2;
        }
        if (Environment.GetEnvironmentVariable("WYU_TREE_UV_MATERIALS") == "1" && !treeMode && !worldTreeRequest)
        {
            Console.Error.WriteLine("Tree materials require an isolated --tree-uv-preview, --tree-material-contract-proof or --tree-uv-lod-proof mode; existing diagnostics and R09 receipts do not admit twelve maps.");
            return 2;
        }
        if (args.Contains("--walking-preview", StringComparer.Ordinal))
        {
            try { return await RunWalkingPreviewAsync(WalkingPreviewOptions.Parse(args)).ConfigureAwait(false); }
            catch (Exception failure)
            {
                Console.Error.WriteLine(failure.Message);
                return failure is ArgumentException or NotSupportedException ? 2 : 1;
            }
        }
        if (args is ["--spatial-audio-preview", var audioRoot])
            return await RunSpatialAudioPreviewAsync(audioRoot).ConfigureAwait(false);
        SceneView? sceneView = null;
        if (args is ["--scene-view", ..])
        {
            sceneView = args.Length == 2 ? SceneView.Find(args[1]) : null;
            if (sceneView is null)
            {
                Console.Error.WriteLine(SceneView.Usage);
                return 2;
            }
            if (sceneView.World == VolumeWorldSlot.WorldProfile.Cave)
                return await RunExplorationAsync(["--new-world"], null, sceneView: sceneView).ConfigureAwait(false);
            args = sceneView.Arguments;
        }
        if (args is ["--flight-recording", ..])
        {
            sceneView = FlightRecorder.Parse(args);
            if (sceneView is null)
            {
                Console.Error.WriteLine(FlightRecorder.Usage);
                return 2;
            }
            args = sceneView.Arguments;
        }
        if (args is ["--volume-aurora-contract-proof"])
            return VolumeAuroraProof.Run();
        if (args is ["--volume-aurora", ..])
        {
            try
            {
                var options = VolumeAuroraOptions.Parse(args[1..]) with { GlobeSky = sceneView?.Orbit is not null };
                if (options.PreviewTreeCutouts) VolumeTreeMaterialPreview.Configure(args);
                Console.WriteLine(options.PreviewActivity.HasValue
                    ? "Playable Aurora: explicit visual activity preview; saved clock and hazard schedule remain unchanged."
                    : "Playable Aurora: saved-world schedule; visibility follows the actual local sun and certified sky coverage.");
                return await RunExplorationAsync(["--new-world"], null, volumeAurora: options, sceneView: sceneView).ConfigureAwait(false);
            }
            catch (Exception failure)
            {
                Console.Error.WriteLine(failure.Message);
                return failure is ArgumentException ? 2 : 1;
            }
        }
        if (args is ["--aurora-reference-contract-proof"])
            return AuroraReferencePreview.VerifyContract();
        if (args is ["--aurora-reference-preview", ..])
            return await AuroraReferencePreview.RunAsync(args[1..]).ConfigureAwait(false);
        if (treeMode)
        {
            if (cutoutMode) Environment.SetEnvironmentVariable("WYU_TREE_CUTOUT_MATERIALS", "1");
            // Select once before any static prop/material factory is used.
            Environment.SetEnvironmentVariable("WYU_TREE_UV_MATERIALS", "1");
            Environment.SetEnvironmentVariable("WYU_PROP_UV_MATERIALS", "1");
            Environment.SetEnvironmentVariable("WYU_ORBIT_PBR", "1");
            Environment.SetEnvironmentVariable("WYU_ORBIT_BOULDER", "1");
            Environment.SetEnvironmentVariable("WYU_STATIC_PROP_ASSETS", "cooked");
            Environment.SetEnvironmentVariable("GROUNDWORK_TWILIGHT_PREVIEW", "1");
            try
            {
                if (args is ["--tree-cutout-material-contract-proof"])
                {
                    TreeCutoutMaterialProof.Run();
                    return 0;
                }
                if (args is ["--tree-material-contract-proof"])
                {
                    TreeMaterialProof.Run();
                    return 0;
                }
                if (args is ["--tree-uv-lod-proof" or "--tree-cutout-lod-proof", var adapter, var output])
                    return await GameHost.RunPropUvLodProofAsync(adapter == "warp", output, tree: true).ConfigureAwait(false);
                var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "WorldsYetUnseen", cutoutMode ? "TreeCutoutPreview" : "TreeMaterialPreview");
                Console.WriteLine(cutoutMode
                    ? "Tree Cutout Preview: authored alpha-tested bark/needles; isolated worlds/settings. Prop shadows remain unavailable."
                    : "Tree Material Preview: opaque authored bark/needles; isolated worlds/settings. Cutout is disabled in this mode; prop shadows remain unavailable.");
                return await RunExplorationAsync(["--new-world"], root, treeMaterialPreview: true).ConfigureAwait(false);
            }
            catch (Exception failure)
            {
                Console.Error.WriteLine(failure);
                return 1;
            }
        }
        if (args is ["--loose-body-proof", ..])
            return LooseBodyProof.Run(args);
        if (args is ["--loose-body-demo"] or ["--loose-body-demo", _] or ["--loose-body-demo", _, "warp" or "hardware"] or ["--loose-body-smoke", _, "warp" or "hardware"])
            return await RunLooseBodiesAsync(args).ConfigureAwait(false);
        if (args is ["--modular-craft-proof", ..])
            return await ModularCraftProof.RunAsync(args).ConfigureAwait(false);
        if (args is ["--modular-test-craft"] or ["--modular-test-craft", _] or
            ["--modular-test-craft", _, "warp" or "hardware"] or ["--modular-test-craft-smoke", _, "warp" or "hardware"])
            return await RunModularCraftAsync(args).ConfigureAwait(false);
        if (args is ["--night-sky-credits"])
            return ReferenceNightSky.WriteCredits();
        if (args is ["--night-sky-contract-proof"])
            return NightSkyVerification.Run();
        if (args is ["--native-reference-extent-proof"])
            return AlphaWindowSize.RunReferenceSelectionProof();
        if (args is ["--r09-observer-contract-proof"])
            return R09ReadinessObserverProof.Run();
        if (args is ["--cooked-static-asset-proof"])
            return CookedStaticAssetVerification.Run();
        if (args is ["--prop-uv-lod-proof", "hardware" or "warp", var propUvOutput])
            return await GameHost.RunPropUvLodProofAsync(args[1] == "warp", propUvOutput).ConfigureAwait(false);
        if (args is ["--wp16-cooked-qualification", "hardware" or "warp"])
            return await GameHost.RunWp16CookedQualificationAsync(args[1] == "warp").ConfigureAwait(false);

        var nightSkyPreview = args is ["--night-sky-preview", ..];
        if (nightSkyPreview)
        {
            Environment.SetEnvironmentVariable("WYU_NIGHT_SKY", "1");
            args[0] = "--twilight-preview";
        }
        if (args is ["--twilight-atlas-preview", ..])
        {
            // Process-local opt-in: the ordinary game and Direct reference stay independent.
            foreach (var name in new[] { "GROUNDWORK_SKY_LOOKUP_PROTOTYPE", "GROUNDWORK_SKY_LOOKUP_REUSE_RESOURCES",
                "GROUNDWORK_SKY_SPLIT_DRAW", "GROUNDWORK_SKY_FUSED_FLAT", "GROUNDWORK_SKY_FALLBACK_ATLAS" })
                Environment.SetEnvironmentVariable(name, null);
            foreach (var name in new[] { "GROUNDWORK_SKY_SCATTERING_ATLAS", "GROUNDWORK_SKY_ATLAS_PREFILTER",
                "GROUNDWORK_SKY_FUSE_TERRAIN", "GROUNDWORK_SKY_REUSE_BACKGROUND", "GROUNDWORK_SKY_PARALLEL_CHART",
                "GROUNDWORK_SKY_AIR_ONLY_CHART" })
                Environment.SetEnvironmentVariable(name, "1");
            args[0] = "--twilight-preview";
        }
        string? previewData = null;
        if (args is ["--twilight-preview", ..])
        {
            if (args is ["--twilight-preview"])
            {
                previewData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "WorldsYetUnseen", nightSkyPreview ? "NightSkyPreview" : "TwilightPreview");
                args = ["--new-world"];
            }
            else if (args is ["--twilight-preview", "--volume-smoke", _, "warp" or "hardware"])
                args = args[1..];
            else
            {
                Console.Error.WriteLine("Usage: WorldsYetUnseen.Client --twilight-preview [--volume-smoke seed warp|hardware]");
                return 2;
            }

            Environment.SetEnvironmentVariable("GROUNDWORK_TWILIGHT_PREVIEW", "1");
        }

        if (ReferenceDaylight.PreviewEnabled)
        {
            try
            {
                SkyMeasurements.RequirePreviewRenderer();
            }
            catch (InvalidOperationException error)
            {
                Console.Error.WriteLine(error.Message);
                return 1;
            }
        }
        if (args is ["--world-inspector-proof"]) return WorldInspectionProof.Run();
        if (args is ["--world-inspector-proof", var inspectorOutput]) return WorldInspectionProof.Run(inspectorOutput);
        if (args is ["--world-catalogue-proof"])
            return WorldCatalogueProof.Run();

        if (args is ["--action-feedback-contract-proof"])
            return VolumeExploration.VerifyActionFeedbackContract();

        if (args is ["--inventory-checkpoint-proof"])
            return InventoryCheckpointVerification.Run();
        if (args is ["--construction-collision-proof"])
            return ConstructionCollisionVerification.Run();

        if (args is ["--cave-smoke", "init" or "resume" or "v3-init" or "v3-resume" or "v3-landed", _])
            return await RunCaveSmokeAsync(args[1], args[2]).ConfigureAwait(false);

        if (args is ["--new-world"] or ["--free-test-world", _] or ["--construction-continue-proof", _] or
            ["--construction-motion-proof", _] or ["--construction-measure-proof", _] or
            ["--terrain-edit-feedback-proof", _] or ["--terrain-edit-feedback-proof", _, "keyboard" or "outcomes"] or
            ["--terrain-edit-feedback-proof", _, "outcomes-keyboard", "E" or "Q"] ||
            args is ["--planet-playtest", _] or ["--planet-playtest", _, "graphics" or "budget"] ||
            args is ["--volume-smoke", _, "warp" or "hardware"] ||
            args is ["--volume-save-smoke", "init" or "restore" or "interrupt" or "verify" or "protected" or "feedback", _] ||
            args is ["--volume-flight-smoke", "readback" or "marker-readback", _, "warp"] ||
            args is ["--volume-flight-smoke", "flight" or "resume" or "abort" or "preflight" or "interrupt" or "interrupt-installed" or "resume-installed", _, "warp" or "hardware"] or
                ["--volume-flight-smoke", "flight" or "resume", _, "warp" or "hardware", _])
            return await RunExplorationAsync(args, previewData).ConfigureAwait(false);

        string? diagnosticCase = null;
        string? diagnosticFixture = null;
        if (args is ["--diagnostics-smoke", "startup" or "graphics" or "close", _] &&
            File.Exists(Path.Combine(args[2], "wyu-diagnostics.fixture")))
        {
            diagnosticCase = args[1];
            diagnosticFixture = args[2];
            args = diagnosticCase == "graphics" ? ["--d3d12"]
                : ["--prototype", Path.Combine(diagnosticFixture, "save"), Path.Combine(diagnosticFixture, "settings")];
        }

        var saveSmoke = args is ["--save-smoke-init" or "--save-smoke-interrupt" or "--save-smoke-resume" or
            "--prototype-save-init" or "--prototype-save-before-publish" or "--prototype-save-after-publish" or
            "--prototype-save-finish" or "--prototype-save-verify" or "--prototype-save-mission-fixture", _, _];
        HostMode? mode = args switch
        {
            [] or ["--prototype"] or ["--prototype", _] or ["--prototype", _, _] => HostMode.Prototype,
            ["--prototype-smoke"] => HostMode.PrototypeSmoke,
            ["--d3d12"] => HostMode.D3D12,
            ["--d3d12-smoke"] => HostMode.D3D12Smoke,
            ["--terrain"] => HostMode.Terrain,
            ["--terrain-smoke"] => HostMode.TerrainSmoke,
            ["--walkable"] => HostMode.Walkable,
            ["--walkable-smoke"] => HostMode.WalkableSmoke,
            ["--planet"] => HostMode.Planet,
            ["--planet-smoke"] => HostMode.PlanetSmoke,
            ["--flight"] or ["--flight", _] => HostMode.Flight,
            ["--flight-smoke", _] => HostMode.FlightSmoke,
            ["--flight-reload-smoke", _] => HostMode.FlightReloadSmoke,
            ["--save-world"] or ["--save-world", _] => HostMode.SaveWorld,
            ["--window-smoke"] => HostMode.WindowSmoke,
            ["--headless-smoke"] => HostMode.HeadlessSmoke,
            ["--fault-smoke"] => HostMode.FaultSmoke,
            _ => null,
        };
        if (mode is null && !saveSmoke)
        {
            Console.Error.WriteLine("Usage: WorldsYetUnseen.Client [--new-world | --cave-smoke init|resume fixture-directory | --volume-smoke seed warp|hardware | --prototype [slot-directory [settings-directory]] | --prototype-smoke | --d3d12 | --d3d12-smoke | --terrain | --terrain-smoke | --walkable | --walkable-smoke | --planet | --planet-smoke | --flight [slot-directory] | --flight-smoke slot-directory | --flight-reload-smoke slot-directory | --save-world [slot-directory] | --window-smoke | --headless-smoke | --fault-smoke]");
            return 2;
        }

        using var cancellation = new CancellationTokenSource();
        if (diagnosticCase is not null)
            cancellation.CancelAfter(TimeSpan.FromSeconds(30));
        else if (saveSmoke)
            cancellation.CancelAfter(TimeSpan.FromSeconds(45));
        else if (!GameHost.IsInteractive(mode!.Value))
            cancellation.CancelAfter(TimeSpan.FromSeconds(mode is HostMode.FlightSmoke ? 150 :
                mode is HostMode.WalkableSmoke or HostMode.PrototypeSmoke or HostMode.PlanetSmoke ? 120 : 15));

        var diagnostics = mode is { } interactive && GameHost.IsInteractive(interactive)
            ? new AlphaDiagnostics(diagnosticFixture ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WorldsYetUnseen", "Logs"), diagnosticCase)
            : null;
        Console.CancelKeyPress += Cancel;
        try
        {
            diagnostics?.Write("start");
            diagnostics?.CheckStartup();
            if (saveSmoke)
                await GameHost.RunSaveSmokeAsync(args[0], args[1], args[2], cancellation.Token).ConfigureAwait(false);
            else
                await GameHost.RunAsync(mode!.Value, diagnostics, args.Length >= 2 ? args[1] : null,
                    args.Length == 3 ? args[2] : null, cancellation.Token).ConfigureAwait(false);
            diagnostics?.Write("exit");
            return 0;
        }
        catch (Exception failure)
        {
            Console.Error.WriteLine(failure);
            diagnostics?.Report(failure);
            return 1;
        }
        finally
        {
            Console.CancelKeyPress -= Cancel;
        }

        void Cancel(object? sender, ConsoleCancelEventArgs eventArgs)
        {
            eventArgs.Cancel = true;
            cancellation.Cancel();
        }
    }

    private static async Task<int> RunWalkingPreviewAsync(WalkingPreviewOptions options)
    {
        using var stop = new CancellationTokenSource();
        ConsoleCancelEventHandler cancel = (_, input) => { input.Cancel = true; stop.Cancel(); };
        Console.CancelKeyPress += cancel;
        try
        {
            Console.WriteLine($"Walking Preview (Unqualified): isolated worlds and settings at {options.Root}");
            await GameHost.RunExplorationAsync(null, false, null, stop.Token,
                settingsDirectory: options.SettingsDirectory, saveRoot: options.SaveRoot,
                freeTestWorld: true, volumeAurora: options.Aurora, walkingPreview: options).ConfigureAwait(false);
            return 0;
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { return 0; }
        finally { Console.CancelKeyPress -= cancel; }
    }

    private static async Task<int> RunSpatialAudioPreviewAsync(string directory)
    {
        using var stop = new CancellationTokenSource();
        ConsoleCancelEventHandler cancel = (_, input) => { input.Cancel = true; stop.Cancel(); };
        Console.CancelKeyPress += cancel;
        try
        {
            var root = Path.GetFullPath(directory);
            VolumeExploration.SpatialAudioPreviewRequested = true;
            Console.WriteLine($"Spatial Audio Preview (Unqualified): isolated worlds and settings at {root}");
            await GameHost.RunExplorationAsync(null, false, null, stop.Token,
                settingsDirectory: Path.Combine(root,"settings"),
                saveRoot: Path.Combine(root,"worlds","v2"), freeTestWorld: true).ConfigureAwait(false);
            return 0;
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { return 0; }
        catch (Exception failure)
        {
            Console.Error.WriteLine(failure);
            return failure is ArgumentException or NotSupportedException ? 2 : 1;
        }
        finally { Console.CancelKeyPress -= cancel; }
    }
    private static async Task<int> RunLooseBodiesAsync(string[] args)
    {
        bool smoke = args[0] == "--loose-body-smoke";
        string root = args.Length > 1 ? Path.GetFullPath(args[1]) : Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WorldsYetUnseen", "LooseBodyDemo");
        if (smoke && !File.Exists(Path.Combine(root, "wyu-volume-smoke.fixture")))
        { Console.Error.WriteLine("Loose body smoke requires an isolated wyu-volume-smoke.fixture directory."); return 2; }
        using var stop = new CancellationTokenSource();
        if (smoke) stop.CancelAfter(TimeSpan.FromMinutes(LooseBodyGate.Enabled ? 10 : 3));
        try
        {
            await GameHost.RunExplorationAsync(smoke ? 42UL : null, args.Length > 2 && args[2] == "warp", null, stop.Token,
                settingsDirectory: Path.Combine(root, "settings"), saveRoot: smoke ? root : Path.Combine(root, "v2"),
                saveSmoke: smoke ? "init" : null, freeTestWorld: true, looseBodies: true).ConfigureAwait(false);
            return 0;
        }
        catch (Exception failure) { Console.Error.WriteLine(failure); return 1; }
    }

    private static async Task<int> RunModularCraftAsync(string[] args)
    {
        bool smoke = args[0] == "--modular-test-craft-smoke";
        string root = args.Length > 1 ? Path.GetFullPath(args[1]) : Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WorldsYetUnseen", "ModularCraftPilot");
        if (smoke && !File.Exists(Path.Combine(root, "wyu-volume-smoke.fixture")))
        {
            Console.Error.WriteLine("Craft smoke requires an isolated wyu-volume-smoke.fixture directory."); return 2;
        }
        using var stop = new CancellationTokenSource();
        if (smoke) stop.CancelAfter(TimeSpan.FromMinutes(3));
        try
        {
            await GameHost.RunExplorationAsync(smoke ? 42UL : null, args.Length > 2 && args[2] == "warp", null, stop.Token,
                settingsDirectory: Path.Combine(root, "settings"), saveRoot: smoke ? root : Path.Combine(root, "v2"),
                saveSmoke: smoke ? "init" : null, freeTestWorld: true, modularCraft: true).ConfigureAwait(false);
            return 0;
        }
        catch (Exception failure) { Console.Error.WriteLine(failure); return 1; }
    }

    private static async Task<int> RunCaveSmokeAsync(string phase, string directory)
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        try
        {
            var root = Path.GetFullPath(directory);
            if (!File.Exists(Path.Combine(root, "wyu-cave-smoke.fixture")))
            {
                Console.Error.WriteLine("Expected an isolated cave smoke fixture directory.");
                return 2;
            }
            await GameHost.RunExplorationAsync(null, useWarp: false, diagnostics: null, cancellationToken: stop.Token,
                saveRoot: root, caveSmoke: phase).ConfigureAwait(false);
            return 0;
        }
        catch (Exception failure)
        {
            Console.Error.WriteLine(failure);
            return 1;
        }
    }

    private static async Task<int> RunExplorationAsync(string[] args, string? previewData, bool treeMaterialPreview = false,
        VolumeAuroraOptions? volumeAurora = null, SceneView? sceneView = null)
    {
        var saveSmoke = args[0] == "--volume-save-smoke";
        var flightSmoke = args[0] == "--volume-flight-smoke";
        if (args is ["--volume-flight-smoke", "flight", ..])
            volumeAurora ??= SkyMeasurements.Effects;
        var constructionMotion = args[0] == "--construction-motion-proof";
        var constructionMeasure = args[0] == "--construction-measure-proof";
        var constructionContinue = args[0] == "--construction-continue-proof" || constructionMotion || constructionMeasure;
        var terrainEditProof = args switch
        {
            ["--terrain-edit-feedback-proof", _, "keyboard"] => TerrainEditFeedbackMode.Keyboard,
            ["--terrain-edit-feedback-proof", _, "outcomes"] => TerrainEditFeedbackMode.Outcomes,
            ["--terrain-edit-feedback-proof", _, "outcomes-keyboard", "E"] => TerrainEditFeedbackMode.OutcomesKeyboardE,
            ["--terrain-edit-feedback-proof", _, "outcomes-keyboard", "Q"] => TerrainEditFeedbackMode.OutcomesKeyboardQ,
            ["--terrain-edit-feedback-proof", _] => TerrainEditFeedbackMode.Automated,
            _ => TerrainEditFeedbackMode.None,
        };
        var terrainEditFeedback = terrainEditProof != TerrainEditFeedbackMode.None;
        var freeTestWorld = args[0] == "--free-test-world" || constructionContinue || terrainEditFeedback;
        var playtest = args[0] == "--planet-playtest" || freeTestWorld;
        var scripted = !playtest && args.Length >= 3;
        ulong? seed = null;
        if (scripted && !saveSmoke && !flightSmoke)
        {
            if (!ulong.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out var parsed))
            {
                Console.Error.WriteLine("Expected an unsigned 64-bit seed.");
                return 2;
            }
            seed = parsed;
        }

        using var guard = new CancellationTokenSource();
        using var consoleCancellation = new CancellationTokenSource();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(guard.Token, consoleCancellation.Token);
        var guardAllowance = TimeSpan.Zero;
        var guardStarted = System.Diagnostics.Stopwatch.GetTimestamp();
        // The complete PBR/shadow scene is slower under the software adapter.
        // This is a bounded functional smoke allowance, not a hardware budget.
        var softwareCombinedSmoke = SkyMeasurements.Enabled && SkyMeasurements.Smoke && SkyMeasurements.OrbitCombined &&
            flightSmoke && args.Length >= 4 && args[3] == "warp";
        var skyMinutes = SkyMeasurements.Smoke ? softwareCombinedSmoke ? 6 : 3 : 10;
        if (scripted || constructionContinue || terrainEditFeedback)
        {
            var extendedProof = constructionMeasure || terrainEditProof is TerrainEditFeedbackMode.Keyboard or
                TerrainEditFeedbackMode.OutcomesKeyboardE or TerrainEditFeedbackMode.OutcomesKeyboardQ;
            var timeoutMinutes = extendedProof ? 10 :
                scripted && SkyMeasurements.Enabled ? skyMinutes :
                Environment.GetEnvironmentVariable("WYU_PACKAGE_E_TIMESTAMP_PAIRS") == "1" ? 6 : 3;
            guardAllowance = TimeSpan.FromMinutes(timeoutMinutes);
            guardStarted = System.Diagnostics.Stopwatch.GetTimestamp();
            guard.CancelAfter(guardAllowance);
        }
        var fixture = playtest ? Path.GetFullPath(args[1]) : null;
        if (fixture is not null && !File.Exists(Path.Combine(fixture, "wyu-planet-playtest.fixture")))
            return 2;
        if (terrainEditFeedback && !File.Exists(Path.Combine(fixture!, "wyu-terrain-edit-feedback.fixture")))
            return 2;
        var logDirectory = previewData is not null ? Path.Combine(previewData, "Logs")
            : fixture ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "WorldsYetUnseen", "Logs");
        var diagnostics = scripted ? null : new AlphaDiagnostics(logDirectory, playtest && !terrainEditFeedback && args.Length == 3 ? args[2] : null);
        Console.CancelKeyPress += Cancel;
        try
        {
            diagnostics?.Write("start");
            if (saveSmoke && args[1] == "protected")
            {
                GameHost.VerifyProtectedVolumeSmokeSlot(args[2]);
                return 0;
            }
            if (flightSmoke && args.Length == 5)
            {
                if (!ulong.TryParse(args[4], NumberStyles.None, CultureInfo.InvariantCulture, out var flightSeed))
                    return 2;
                seed = flightSeed;
            }
            var warp = constructionContinue && CaveFallbackAdapter != "hardware" || terrainEditFeedback || saveSmoke || scripted && (flightSmoke ? args[3] : args[^1]) == "warp";
            var saveRoot = previewData is not null ? Path.Combine(previewData, "Worlds", "v2")
                : fixture is not null ? freeTestWorld ? Path.Combine(fixture, "test-worlds", "v2") : Path.Combine(fixture, "v2")
                : saveSmoke || flightSmoke ? args[2] : null;
            await GameHost.RunExplorationAsync(seed, warp, diagnostics, stop.Token,
                settingsDirectory: previewData is not null ? Path.Combine(previewData, "Settings") : null,
                saveRoot: saveRoot,
                saveSmoke: saveSmoke || flightSmoke ? args[1] : null, flightSmoke: flightSmoke, freeTestWorld: freeTestWorld || treeMaterialPreview || volumeAurora?.FreeTestWorld == true || sceneView is not null,
                constructionContinue: constructionContinue, constructionMotion: constructionMotion, constructionMeasure: constructionMeasure,
                terrainEditProof: terrainEditProof, twilightPreview: previewData is not null, treeMaterialPreview: treeMaterialPreview,
                volumeAurora: volumeAurora, sceneView: sceneView)
                .ConfigureAwait(false);
            diagnostics?.Write("exit");
            return 0;
        }
        catch (Exception error)
        {
            sceneView?.Recorder?.Fail(error);
            if (error is OperationCanceledException cancelled)
                Console.Error.WriteLine(ExplorationCancellation.Describe(guardAllowance.TotalMilliseconds,
                    System.Diagnostics.Stopwatch.GetElapsedTime(guardStarted).TotalMilliseconds,
                    guard.Token, consoleCancellation.Token, cancelled.CancellationToken));
            Console.Error.WriteLine(error);
            if (terrainEditFeedback)
                diagnostics?.Write("fault", error.ToString());
            else
                diagnostics?.Report(error);
            return 1;
        }
        finally
        {
            Console.CancelKeyPress -= Cancel;
        }

        void Cancel(object? sender, ConsoleCancelEventArgs eventArgs)
        {
            eventArgs.Cancel = true;
            consoleCancellation.Cancel();
        }
    }
}
