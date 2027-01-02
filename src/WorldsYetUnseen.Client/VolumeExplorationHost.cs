using Groundwork.Core;
using Groundwork.Diagnostics;
using Groundwork.Ecs;
using Groundwork.Persistence;
using Groundwork.Platform.Windows;
using Groundwork.Rendering.D3D12;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using System.Runtime.ExceptionServices;

namespace WorldsYetUnseen.Client;

internal static partial class GameHost
{
    internal static async Task RunExplorationAsync(ulong? smokeSeed, bool useWarp, AlphaDiagnostics? diagnostics,
        CancellationToken cancellationToken, string? settingsDirectory = null,
        string? saveRoot = null, string? saveSmoke = null, bool flightSmoke = false, string? caveSmoke = null, bool freeTestWorld = false,
        bool constructionContinue = false, bool constructionMotion = false, bool constructionMeasure = false,
        TerrainEditFeedbackMode terrainEditProof = TerrainEditFeedbackMode.None, bool twilightPreview = false, bool modularCraft = false, bool looseBodies = false, bool treeMaterialPreview = false,
        VolumeAuroraOptions? volumeAurora = null, WalkingPreviewOptions? walkingPreview = null, SceneView? sceneView = null, StartRequest? start = null)
    {
        walkingPreview?.RequireHostMode(volumeAurora, settingsDirectory, saveRoot, freeTestWorld,
            smokeSeed.HasValue || useWarp || saveSmoke is not null || flightSmoke || caveSmoke is not null ||
            constructionContinue || constructionMotion || constructionMeasure ||
            terrainEditProof != TerrainEditFeedbackMode.None || twilightPreview || modularCraft || looseBodies || treeMaterialPreview);
        var worldTreeMaterials = volumeAurora?.PreviewTreeCutouts == true;
        if (worldTreeMaterials && (!PropUvMaterials.Enabled || !TreeUvMaterials.Enabled || !TreeCutoutMaterials.Enabled))
            throw new InvalidOperationException("Far Horizon tree cutouts require all existing material selectors before host startup.");
        if (treeMaterialPreview && (smokeSeed.HasValue || saveSmoke is not null || caveSmoke is not null ||
            !freeTestWorld || !twilightPreview || saveRoot is null || !TreeUvMaterials.Enabled))
            throw new InvalidOperationException("Tree preview requires its isolated interactive Orbit profile and complete material selection.");
        var measuredEffects = volumeAurora is not null && flightSmoke && saveSmoke == "flight" &&
            volumeAurora == SkyMeasurements.Effects;
        if (volumeAurora is not null && !measuredEffects && (smokeSeed.HasValue || saveSmoke is not null || caveSmoke is not null ||
            treeMaterialPreview || modularCraft || twilightPreview || (saveRoot is not null && walkingPreview is null) || constructionContinue ||
            constructionMotion || constructionMeasure || terrainEditProof != TerrainEditFeedbackMode.None))
            throw new InvalidOperationException("Playable Aurora requires its interactive Far Horizon world selector.");
        volumeAurora?.RequireHostMode(freeTestWorld);
        var interactiveRoot = saveRoot ?? (volumeAurora?.SelectSaveRoot(DefaultVolumeRoot(), Path.Combine(FreeTestWorldRoot(), "v2"))
            ?? (freeTestWorld ? Path.Combine(FreeTestWorldRoot(), "v2") : DefaultVolumeRoot()));
        var terrainEditFeedback = terrainEditProof != TerrainEditFeedbackMode.None;
        var clock = TimeProvider.System;
        var timeout = TimeSpan.FromSeconds(10);
        var timing = new RuntimeTimingLimits(timeout, timeout, timeout);
        var runtimeQuota = looseBodies ? LooseBodyFleetOwner.WithPublicationQuota(RuntimeQuota) : RuntimeQuota;
        var budget = new ProcessResourceBudget(new ProcessResourceLimits(1, runtimeQuota));
        using var reservation = budget.TryReserveRuntime(runtimeQuota)
            ?? throw new InvalidOperationException("Could not reserve the exploration runtime.");
        var runtime = RuntimeSafetyAuthority.Create(clock, timing, reservation);
        var context = new EngineModuleContext(clock, timing, runtime.Reporter, runtime.StopControl);
        var scripted = smokeSeed.HasValue || saveSmoke is not null || caveSmoke is not null;
        var readbackSmoke = flightSmoke && saveSmoke is "readback" or "marker-readback";
        var orbitSmoke = scripted && !readbackSmoke && caveSmoke is null &&
            Environment.GetEnvironmentVariable("WYU_ORBIT_DEMO_SMOKE") == "1";
        var measureSunlight = scripted && SunlightMeasurements.Enabled;
        var title = terrainEditProof switch
        {
            TerrainEditFeedbackMode.Keyboard => "Worlds Yet Unseen — Terrain feedback proof",
            TerrainEditFeedbackMode.OutcomesKeyboardE => "Worlds Yet Unseen — Terrain outcomes E",
            TerrainEditFeedbackMode.OutcomesKeyboardQ => "Worlds Yet Unseen — Terrain outcomes Q",
            // The scripted shutdown finds its window by this title.
            _ when measuredEffects => DesktopSmoke.WindowTitle,
            _ when treeMaterialPreview => TreeCutoutMaterials.Enabled
                ? "Worlds Yet Unseen Tree Cutout Preview (Unqualified)"
                : "Worlds Yet Unseen Tree Material Preview (Unqualified)",
            _ when start is not null => "Worlds Yet Unseen",
            _ when walkingPreview is not null => WalkingPreviewOptions.Title,
            _ when volumeAurora?.PreviewGroundFog == true => "Worlds Yet Unseen - Terrain fog preview (Unqualified)",
            _ when volumeAurora?.PreviewPropMips == true => "Worlds Yet Unseen - Filtered tree materials preview (Unqualified)",
            _ when volumeAurora is not null => "Worlds Yet Unseen - Playable Aurora Preview (Unqualified)",
            _ when twilightPreview => "Worlds Yet Unseen Twilight Preview (Unqualified)",
            _ when VolumeExploration.SpatialAudioPreviewRequested => "Worlds Yet Unseen — Spatial Audio Preview (Unqualified)",
            _ => scripted ? DesktopSmoke.WindowTitle : "Worlds Yet Unseen — New World",
        };
        // Scripted runs compare pixels, so their window keeps the same size at every display scale.
        var (width, height) = scripted ? (960, 540) : WindowDpi.Primary.Pixels((960, 540));
        var window = new WindowsHostModule(new WindowsHostOptions(title, width, height, 256),
            runtime.UiWake, runtime.RuntimeOwnership);
        using var stage = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var token = stage.Token;
        Task<bool> watchClose = Task.FromResult(false);
        D3D12Renderer? renderer = null;
        var measure = NativeSummitPerformance.Current is not null || measureSunlight ||
            scripted && (BiomeMeasurements.Enabled || SkyMeasurements.Enabled || looseBodies && LooseBodyGate.Enabled);
        var measureR09 = scripted && (flightSmoke && saveSmoke == "flight" &&
            Environment.GetEnvironmentVariable("WYU_R09_LATENCY") == "1" || looseBodies && LooseBodyGate.TimesTerrainWork);
        var orbitPressure = measureR09 && R09IndependentTexturePressure.OrbitRequested;
        using var renderHost = new ProceduralRenderHost(window, useWarp, timing, runtimeQuota, measure, measureR09, volumeAurora: volumeAurora is not null,
            propMipTailPreview: volumeAurora?.PreviewPropMips == true, groundFogPreview: volumeAurora?.RequiresForegroundOptics == true)
        {
            ConstructionVisuals = scripted && !modularCraft && !looseBodies ? null : new ConstructionVisuals { CraftEnabled = modularCraft, LooseBodiesEnabled = looseBodies,
                LooseBodyCapacity = scripted && looseBodies && LooseBodyGate.Enabled ? Groundwork.Voxels.LooseBodyFleet.Capacity : LooseBodyCheckpoint.MaximumBodies },
            WarpReadback = readbackSmoke
                ? new Wp11WarpReadback(saveRoot!, markerOnly: saveSmoke == "marker-readback") : null,
        };
        VolumeStreamingCoordinator? terrain = null;
        VolumeExploration? exploration = null;
        AlphaOverlay? overlay = null;
        PrototypeMouseLook? mouse = null;
        VolumeWorldSlot? slot = null;
        var reason = HostStopReason.StartupFault;
        Exception? failure = null;
        try
        {
            diagnostics?.Enter("WorldSelection");
            await window.InitializeAsync(context, token).ConfigureAwait(false);
            await window.StartAsync(token).ConfigureAwait(false);
            var referenceExtent = Environment.GetEnvironmentVariable("WYU_ORBIT_NATIVE_CAPTURE_REFERENCE_EXTENT");
            if (referenceExtent is not (null or "" or "0" or "1"))
                throw new InvalidOperationException("WYU_ORBIT_NATIVE_CAPTURE_REFERENCE_EXTENT must be 0 or 1.");
            if (referenceExtent == "1" && (!scripted || !flightSmoke || saveSmoke != "flight" ||
                Environment.GetEnvironmentVariable("WYU_ORBIT_NATIVE_CAPTURE") != "1"))
                throw new InvalidOperationException("Reference extent requires the scripted native orbit capture flight.");
            if (referenceExtent == "1" ? !AlphaWindowSize.TryApplyReference((1920, 1080)) :
                (orbitPressure || measureSunlight || orbitSmoke && OrbitPbrMeasurements.Enabled || SkyMeasurements.Enabled && !SkyMeasurements.Smoke) &&
                !AlphaWindowSize.TryApplyPixels((1920, 1080)))
                throw new InvalidOperationException("The renderer probe requires a 1920x1080 client area.");
            watchClose = WatchWindowCloseAsync(window, stage);
            var (settings, settingsNotice) = settingsDirectory is null ? (AlphaSettings.Defaults, null) : new AlphaSettingsStore(settingsDirectory).Load();
            renderHost.SceneColor = ReferenceSceneColor.ForBrightness(settings.Brightness);
            if (!scripted)
            {
                overlay = new AlphaOverlay(activateOwner: true, GameInterface.TryCreate(diagnostics));
                // Menus send no scene. Without scene color they would stay invisible.
                if (renderHost.DrawsInterfaceAlone)
                    renderHost.Interface = overlay.Interface;
                else
                    overlay.Interface?.Refuse("It needs scene color, which is off.");
                _ = VolumeExploration.PrepareFirstStepsAsync(token);
                if (start is not null && overlay.Interface is not { HasFailed: false })
                {
                    // Without its fonts or scene color the game keeps the menus that need neither.
                    GameInterface.Requested = false;
                    reason = HostStopReason.ExternalCancellation;
                    return;
                }
                _ = VolumeExploration.PrepareWorldAsync();
                var wanted = settings;
                if (!AlphaWindow.TryOpen(ref settings) && settings.SizeIndex != 0 && start is not null)
                {
                    settings = settings with { SizeIndex = 0 };
                    settingsNotice = "Saved window size does not fit this display";
                    AlphaWindow.TryApply(settings.Window);
                }
                else if (settings != wanted)
                    settingsNotice = "Full screen is not available; using a window";
            }
            if (constructionContinue || terrainEditFeedback || NativeSummitPerformance.Current is not null)
            {
                if (saveRoot is null || constructionContinue && renderHost.ConstructionVisuals is null)
                    throw new InvalidOperationException("The exploration proof requires a fixture and its renderer.");
                var selected = VolumeWorldSlot.List(saveRoot).Single();
                slot = VolumeWorldSlot.Open(saveRoot, selected, out var loaded);
                if (slot is null || loaded != VolumeSlotStatus.Loaded || slot.NeedsInventoryImport)
                    throw new InvalidDataException($"The exploration proof could not continue the fixture ({loaded}).");
            }
            else if (treeMaterialPreview)
                slot = await Task.Run(() => VolumeWorldSlot.Create(saveRoot!, OrbitDemoPreset.Seed,
                    VolumeWorldSlot.WorldProfile.OrbitDemo), token).ConfigureAwait(false);
            else if (!scripted && volumeAurora?.ContinueSlot is { } continueSlot)
            {
                var opened = await Task.Run(() =>
                {
                    var existing = VolumeWorldSlot.Open(interactiveRoot, continueSlot, out var status);
                    return (Slot: existing, Status: status);
                }, token).ConfigureAwait(false);
                slot = opened.Slot;
                if (slot is null || opened.Status != VolumeSlotStatus.Loaded)
                    throw new InvalidDataException($"The requested Aurora world could not continue ({opened.Status}). Its files were kept.");
            }
            else if (!scripted && sceneView is not null)
                slot = await Task.Run(() => VolumeWorldSlot.Create(SceneView.SaveRoot, sceneView.Seed,
                    sceneView.World), token).ConfigureAwait(false);
            else if (!scripted && overlay!.Interface is { HasFailed: false } drawn && (start is not null || !modularCraft && !looseBodies && !twilightPreview &&
                volumeAurora is null && walkingPreview is null))
            {
                var store = settingsDirectory is null ? null : new AlphaSettingsStore(settingsDirectory);
                var target = new SettingsTarget(() => settings, applied => settings = applied, store is null ? null : store.Publish);
                using var games = new StartLibrary(interactiveRoot, Path.Combine(FreeTestWorldRoot(), "v2"), freeTestWorld, start?.MissionFolder, () => settings);
                var screens = new StartScreens(games, start is null ? null : target, KeyInput.Name,
                    start is null ? "" : start.Notice.Length > 0 ? start.Notice : settingsNotice ?? "");
                (slot, freeTestWorld) = await RunStartScreensAsync(window, overlay, screens, new(window, drawn, timing, runtimeQuota),
                    () => settings, start, diagnostics, token).ConfigureAwait(false);
                slot?.EnableAutosave();
                // The device of the world is not there yet, so a new brightness still counts.
                renderHost.SceneColor = ReferenceSceneColor.ForBrightness(settings.Brightness);
            }
            else if (!scripted)
            {
                slot = await ChooseVolumeSlotAsync(window, overlay!, interactiveRoot,
                    token, freeTestWorld, modularCraft, referenceAurora: volumeAurora is not null).ConfigureAwait(false);
                // Only worlds from the selector: other starts cannot offer the autosave that a new one would replace.
                slot?.EnableAutosave();
            }
            else if (caveSmoke is not null)
                slot = await OpenCaveSmokeSlotAsync(saveRoot!, caveSmoke, token).ConfigureAwait(false);
            else if (saveSmoke is not null)
                slot = await OpenVolumeSmokeSlotAsync(saveRoot!, readbackSmoke || saveSmoke is "flight" or "abort" ? "init" : saveSmoke,
                    token, flightSmoke ? smokeSeed ?? 42 : 42, orbitSmoke)
                    .ConfigureAwait(false);
            if (!scripted && slot is null)
            {
                reason = HostStopReason.ExternalCancellation;
                return;
            }

            var setupStarted = BiomeMeasurements.Start();
            string? skyEffectsReason = null;
            var skyEffectsFromSettings = false;
            if (!scripted && volumeAurora is null)
            {
                (volumeAurora, skyEffectsReason) = SkyEffectsMode.Select(settings.Sky,
                    farHorizon: slot is { Planet: not null, Cave: null, OrbitDemo: false }, slot!.NeedsInventoryImport,
                    testMode: modularCraft || looseBodies || twilightPreview || treeMaterialPreview || constructionContinue || terrainEditFeedback,
                    freeTestWorld);
                if (volumeAurora is not null)
                {
                    skyEffectsFromSettings = true;
                    volumeAurora = volumeAurora with { GlobeSky = true };
                    renderHost.EnableSkyEffects(volumeAurora);
                }
            }
            if (volumeAurora is not null && (slot?.Planet is null || slot.Cave is not null || slot.OrbitDemo || slot.NeedsInventoryImport))
                throw new InvalidOperationException("Aurora requires a current Far Horizon save. Cave/connected/Orbit and import saves were kept unchanged.");
            if (overlay is not null)
                overlay.Reticle = slot?.Cave is not null;
            diagnostics?.Enter("PlanetTerrain");
            if (!runtime.TryAllocateWorldId(out var id))
                throw new InvalidOperationException("Could not allocate an exploration world.");
            InventoryState? inventory = scripted ? InventoryState.Empty : InventoryState.Starter;
            ConstructionState? construction = ConstructionState.Empty;
            ProceduralLanding? landed = null;
            ModularCraftState? restoredCraft = null;
            var waypoints = WaypointState.Empty;
            var power = PowerState.Empty;
            var life = PlayerLife.New;
            var outpostChanges = OutpostState.Empty;
            if (slot?.Resume is { } checkpoint &&
                InventoryCheckpoint.Read(checkpoint, out inventory, out construction, out landed, out _, out restoredCraft, out _, out waypoints, out power, out life, out outpostChanges) != SaveGameValidation.Valid)
                throw new InvalidDataException("The game checkpoint could not be restored.");
            if (sceneView is not null)
                (construction, power) = sceneView.Build(slot?.Planet);
            var initial = new CaveInventory(id, inventory!, landed) { Construction = construction!, Craft = restoredCraft, Waypoints = waypoints, Power = power, Life = life, Outposts = outpostChanges,
                FreeGround = scripted };
            var worldQuota = looseBodies ? LooseBodyFleetOwner.WithPublicationQuota(WorldQuota) : WorldQuota;
            var world = runtime.OpenWorld(id, worldQuota,
                new BarrierSupervisorPolicy(worldQuota.Diagnostics.RequiredEvidenceRecords), initial,
                measureR09 ? new R09JobScope() : new ExplorationJobScope(), slot?.Resume?.Tick ?? 0);
            var planet = slot?.Planet ?? (slot?.Cave is null
                ? new ReferencePlanet(new Guid("d89e4d83-1228-4780-b2c4-1af37f48468e"), smokeSeed!.Value) : null);
            // The graphics start takes longer than this search. A failure appears where the start is needed.
            _ = planet?.PrepareStartAsync();
            if (!scripted)
                mouse = new PrototypeMouseLook(window, settings);
            var retrySmoke = scripted ? Environment.GetEnvironmentVariable("WYU_HOST_RETRY_SMOKE") : null;
            var orbitDemo = slot?.OrbitDemo ?? orbitSmoke;
            string? orbitMaterialFallbackNotice = null;
            var treeMaterialsAdmitted = false;
            if ((orbitDemo && OrbitDemoPreset.PbrEnabled) || worldTreeMaterials)
            {
                try
                {
                    var preparedMaterials = worldTreeMaterials
                        ? await Task.Run(() => OrbitTerrainMaterials.LoadWithPropMaterials(true, true, OrbitTerrainMaterials.GravelRequested), token).ConfigureAwait(false)
                        : await Task.Run(OrbitTerrainMaterials.Load, token).ConfigureAwait(false);
                    if ((treeMaterialPreview || worldTreeMaterials) && preparedMaterials.Targets.Length != 12)
                        throw new InvalidDataException("Tree preview requires twelve atomic material targets.");
                    renderHost.OrbitMaterials = preparedMaterials;
                    treeMaterialsAdmitted = treeMaterialPreview && preparedMaterials.Targets.Length == 12;
                }
                catch (Exception error) when (worldTreeMaterials &&
                    error is InvalidDataException or IOException or UnauthorizedAccessException)
                {
                    // A required alpha tree cannot silently acquire an ordinary opaque fallback.
                    throw new InvalidDataException("Far Horizon tree cutout startup could not validate all twelve material maps; no material-ready claim was made.", error);
                }
                catch (InvalidDataException error)
                {
                    if (scripted && OrbitPbrMeasurements.Enabled)
                        throw new InvalidDataException($"Orbit PBR measurement stopped. {error.Message}", error);

                    orbitMaterialFallbackNotice = $"{error.Message}\nUsing base colors for Orbit terrain.";
                    diagnostics?.Write("orbit-texture-fallback", error.ToString());
                    if (scripted)
                        Console.Error.WriteLine(orbitMaterialFallbackNotice);
                }
            }
            if (treeMaterialPreview)
            {
                if (!orbitDemo || !treeMaterialsAdmitted)
                    throw new InvalidDataException("Tree preview cannot start without the Orbit profile and all twelve atomic material targets.");
                Console.WriteLine("Tree preview admitted: Orbit Demo seed42; twelve atomic material targets.");
            }
            IRuinSites? outposts = slot is not { HasOutposts: true } || planet is null ? null :
                slot.HasWrecks ? new WorldRuins(new OutpostSites(planet), new WreckSites(planet)) : new OutpostSites(planet);
            if (outposts is not null && renderHost.ConstructionVisuals is { } shown)
                shown.OutpostsEnabled = true;
            exploration = new VolumeExploration(world, planet, window, overlay, mouse, slot, diagnostics, freeTestWorld, orbitDemo, volumeAurora)
            {
                Loading = overlay?.Interface is null || slot is null ? null : DescribeLoading(slot, ""),
                LooseBodySession = looseBodies,
                Outposts = outposts,
                LooseBodyReferenceTerrain = scripted && looseBodies && LooseBodyGate.Enabled && LooseBodyGate.ReferenceMesh,
                ConsolePresetDirectory = settingsDirectory ?? (saveRoot is not null
                    ? Path.Combine(saveRoot, "console")
                    : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "WorldsYetUnseen", "Alpha")),
                ConstructionRenderer = renderHost.ConstructionVisuals,
                SkyEffectsFromSettings = skyEffectsFromSettings,
                SkyEffectsReason = skyEffectsReason,
                SceneColor = renderHost.SceneColor,
                CurrentRenderer = () => renderHost.Current,
                VerifyTerrainRetries = retrySmoke == "1",
                R09RenderHost = measureR09 ? renderHost : null,
                OrbitMaterialHost = renderHost.BuildsOrbitalMaterials ? renderHost : null,
                OrbitMaterialFallbackNotice = orbitMaterialFallbackNotice,
                ExhaustTerrainRetry = retrySmoke switch
                {
                    _ when terrainEditProof is TerrainEditFeedbackMode.Outcomes or TerrainEditFeedbackMode.OutcomesKeyboardE or
                        TerrainEditFeedbackMode.OutcomesKeyboardQ => VolumeWorkClass.FirstEdit,
                    "Movement" => VolumeWorkClass.Movement,
                    "FirstEdit" => VolumeWorkClass.FirstEdit,
                    "Recovery" => VolumeWorkClass.Recovery,
                    _ => null,
                },
            };
            exploration.AudioSettingsStore = settingsDirectory is null ? null : new AlphaSettingsStore(settingsDirectory);
            exploration.StartAudioPreview(settings);
            exploration.ApplyAuroraStartupPresentation();
            if (sceneView is not null) exploration.ApplySceneView(sceneView);
            var propsSmoke = scripted && (orbitDemo || Environment.GetEnvironmentVariable("WYU_WP16_SMOKE") == "1");
            if (planet is not null && (propsSmoke || !scripted && Environment.GetEnvironmentVariable("WYU_WP16") != "off"))
                exploration.Props = renderHost.Props = new ReferenceProps(planet,
                    orbitDemo && OrbitDemoPreset.BoulderEnabled, observeBoulder: orbitPressure, texturedStones: worldTreeMaterials,
                    distant: volumeAurora?.PreviewDistantTerrain == true, shadows: volumeAurora?.PreviewPropShadows == true, plants: !scripted && !orbitDemo)
                {
                    Fade = scripted || Environment.GetEnvironmentVariable("WYU_WP16_FADE") == "off" ? default : ReferenceProps.GameFade,
                    Solid = !scripted && ReferenceProps.SolidUnlessOff,
                    Cover = Environment.GetEnvironmentVariable("WYU_GROUND_COVER") != "off",
                    Buildings = () => exploration.ReadInventory()?.Construction,
                    Outposts = outposts,
                };
            if (!scripted && slot?.Cave is { } stoneCave && renderHost.ConstructionVisuals is not null && CaveProps.EnabledUnlessOff)
                exploration.CaveProps = renderHost.CaveProps = new(stoneCave) { Buildings = () => exploration.ReadInventory()?.Construction };
            if (orbitPressure && (!orbitDemo || !renderHost.BuildsOrbitalMaterials || exploration.Props is null ||
                !ReferenceSunlight.Enabled))
                throw new InvalidOperationException("Orbit Combined pressure requires Orbit PBR maps, boulder props and shadows.");
            if (planet is not null && (!scripted || BiomeMeasurements.UseBiomes || propsSmoke))
                renderHost.SetBiomes(new ReferenceBiomes(planet));
            if (slot?.Cave is { } cave)
                renderHost.SetCaveColors(cave);
            if (measureR09)
                terrain = exploration.CreateTerrain();
            await using var earlyTerrain = terrain is null ? null
                : await exploration.StartR09LookaheadAsync(terrain, saveSmoke, token).ConfigureAwait(false);
            if (planet is not null)
            {
                var planStarted = BiomeMeasurements.Start();
                ProceduralGlobe.Prepare();
                BiomeMeasurements.Write("globe-plan", planStarted);
            }
            terrain ??= exploration.CreateTerrain();
            if (looseBodies) exploration.LooseBodiesOwner = new LooseBodyFleetOwner(terrain, LooseBodyFleetOwner.ProjectedContactRequested,
                LooseBodyFleetOwner.BodyContactsRequested);
            diagnostics?.Enter("GraphicsStartup");
            diagnostics?.CheckGraphics();
            BiomeMeasurements.Write("world-setup", setupStarted);
            var graphicsStarted = BiomeMeasurements.Start();
            await renderHost.NearAsync(terrain, token).ConfigureAwait(false);
            BiomeMeasurements.Write("graphics-start", graphicsStarted);
            renderer = renderHost.Active;
            diagnostics?.Write("adapter", renderer.ReadDiagnostics().Adapter?.Description);
            if (!scripted && slot?.NeedsInventoryImport == true)
            {
                var imported = await exploration.ImportInventoryAsync(terrain, renderer, token).ConfigureAwait(false);
                if (imported.Slot is not { } importedSlot)
                {
                    overlay!.Interface?.SetLoading(null);
                    overlay.Menu = $"Import stopped\n{imported.Reason ?? imported.Status.ToString()}\nThe original slot was kept.\nEsc to return";
                    while (!PrototypeMenu.Pressed(window.Capture(), InputControl.Escape))
                        await Task.Delay(16, token).ConfigureAwait(false);
                    reason = HostStopReason.ExternalCancellation;
                    return;
                }
                slot.Dispose();
                slot = importedSlot;
                slot.EnableAutosave();
            }
            diagnostics?.Enter("PlanetTerrain");
            reason = HostStopReason.RuntimeFault;
            if (caveSmoke is not null)
                await exploration.RunCaveSmokeAsync(terrain, renderHost, caveSmoke, token).ConfigureAwait(false);
            else if (flightSmoke)
                await exploration.RunFlightSmokeAsync(terrain, renderHost, saveSmoke!, token).ConfigureAwait(false);
            else if (saveSmoke is null || modularCraft || looseBodies)
                await exploration.ExploreAsync(terrain, renderHost, scripted, token, constructionContinue, constructionMotion, constructionMeasure,
                    terrainEditProof, modularCraft, looseBodies)
                    .ConfigureAwait(false);
            else
                await exploration.RunSaveSmokeAsync(terrain, renderer, saveSmoke, token, saveRoot).ConfigureAwait(false);
            if (Program.NativeSummitProofRoot is not null || NativeSummitPerformance.Current is not null)
                renderHost.EndSession();
            if (scripted)
            {
                renderHost.EndSession();
                DesktopSmoke.RequestNativeClose(renderHost.Active.Read(), caveSmoke is null ? "WP11 exploration" : "WP12 cave");
            }
            reason = HostStopReason.ExternalCancellation;
        }
        catch (OperationCanceledException) when (!scripted && !terrainEditFeedback && token.IsCancellationRequested)
        {
            reason = HostStopReason.ExternalCancellation;
        }
        catch (RendererClosedException error) when (!scripted && !terrainEditFeedback)
        {
            // Closing the window stops the renderer and the world. A walking step, a flight or a loading step can notice that
            // before the close watcher. A recorded fault stays an error.
            if (runtime.Diagnostics.ReadEmergency().Primary is null && await WindowClosesAsync(() => window.Read().Phase).ConfigureAwait(false))
                reason = HostStopReason.ExternalCancellation;
            else
                failure = error;
        }
        catch (Exception error)
        {
            failure = error;
        }
        finally
        {
            stage.Cancel();
            await watchClose.ConfigureAwait(false);
            if (exploration is not null)
                await exploration.DropWalkTerrainAsync().ConfigureAwait(false);
            try { exploration?.Dispose(); } catch (Exception audioFailure) { failure ??= audioFailure; }
            mouse?.Dispose();
            overlay?.Dispose();
            slot?.Dispose();
            if (renderHost.Props is { } props)
                await props.StopAsync().ConfigureAwait(false);
            if (renderHost.CaveProps is { } caveProps)
                await caveProps.StopAsync().ConfigureAwait(false);
            exploration?.LooseBodiesOwner?.Dispose();
            terrain?.Stop();
            renderer = renderHost.Current;
            if (renderer?.Read() is { } graphics &&
                (graphics.FirstFault is not null || graphics.FirstCleanupFault is not null))
                diagnostics?.MarkGraphicsFailure();
            try
            {
                try
                {
                    try
                    {
                        if (measureR09 && exploration is not null)
                            await exploration.StopR09JobsAsync().ConfigureAwait(false);
                    }
                    finally
                    {
                        await renderHost.StopAsync().ConfigureAwait(false);
                    }
                }
                finally
                {
                    await StopAsync(runtime, clock, null, window, null, new EcsStorageBudget(StorageBytes),
                        null, null, reason).ConfigureAwait(false);
                }
            }
            catch (Exception cleanup) when (failure is not null)
            {
                failure = new AggregateException(failure, cleanup);
            }
        }

        if (failure is not null)
            ExceptionDispatchInfo.Throw(failure);

        if (scripted || Program.NativeSummitProofRoot is not null || NativeSummitPerformance.Current is not null)
        {
            DesktopSmoke.VerifyShutdown(renderer!, requireDebugLayer: !measure, requireNvidia: !useWarp, useWarp: useWarp,
                expectedSessionIdentity: renderHost.RetentionIdentity);
            if (terrain!.Statistics is not { Readers: 0, Generations: 0 } settled || settled.Used != default)
                throw new InvalidOperationException("Exploration retained terrain after shutdown.");
            if (measureR09)
                exploration!.WriteR09SettledResources(renderer!, terrain.View.RendererEpoch, settled);
            if (Environment.GetEnvironmentVariable("WYU_HOST_RETRY_SMOKE") is "1" or "Movement" or "FirstEdit" or "Recovery")
                Console.WriteLine("WP11 HOST RETRY SETTLED terrain=0 readers=0 generations=0");
            Console.WriteLine(caveSmoke is null ? "PASS: WYU WP11 exploration, rebase and native shutdown."
                : "PASS: WYU WP12 cave route and native shutdown.");
        }
    }

    internal static async Task VerifyConnectedProfilesAsync(WindowsHostModule window, VolumeWorldSlot slot,
        Groundwork.Rendering.RenderMeshPair globe, CancellationToken token)
    {
        // The profile sites are away from the route. Publish them without changing the saved player's coverage.
        var clock = TimeProvider.System;
        var timeout = TimeSpan.FromSeconds(10);
        var timing = new RuntimeTimingLimits(timeout, timeout, timeout);
        var budget = new ProcessResourceBudget(new ProcessResourceLimits(1, RuntimeQuota));
        using var reservation = budget.TryReserveRuntime(RuntimeQuota)
            ?? throw new InvalidOperationException("Could not reserve the connected relief profile runtime.");
        var runtime = RuntimeSafetyAuthority.Create(clock, timing, reservation);
        VolumeStreamingCoordinator? terrain = null;
        try
        {
            if (!runtime.TryAllocateWorldId(out var id))
                throw new InvalidOperationException("Could not allocate the connected relief profile world.");
            var world = runtime.OpenWorld(id, WorldQuota,
                new BarrierSupervisorPolicy(WorldQuota.Diagnostics.RequiredEvidenceRecords), new CaveInventory(id, 0, 1),
                new ExplorationJobScope(), slot.Checkpoint?.Tick ?? 0);
            var exploration = new VolumeExploration(world, null, window, null, null, slot, null);
            terrain = exploration.CreateTerrain(restore: false);
            await exploration.VerifyConnectedProfilesAsync(terrain, globe, token).ConfigureAwait(false);
        }
        finally
        {
            terrain?.Stop();
            await StopAsync(runtime, clock, null, null, null, new EcsStorageBudget(StorageBytes),
                null, null, HostStopReason.ExternalCancellation).ConfigureAwait(false);
        }
    }

    private static string DefaultVolumeRoot() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WorldsYetUnseen", "WP11", "v2");

    private static string FreeTestWorldRoot() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WorldsYetUnseen", "TestWorlds");

    private sealed class ExplorationJobScope : IJobScopePolicy
    {
        public JobScopeAdmission ValidateAdmission(JobSubmission submission, in CommittedWorldView world) =>
            new(JobScopeStatus.InvalidAccess, null);
        public bool CanDispatch(IAdmittedJobScope scope, in CommittedWorldView world) => false;
        public JobScopeOverlap EvaluateOverlap(IAdmittedJobScope first, IAdmittedJobScope second,
            in CommittedWorldView world) => JobScopeOverlap.Independent;
    }
}
