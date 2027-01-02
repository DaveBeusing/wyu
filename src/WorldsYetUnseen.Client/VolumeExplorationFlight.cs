using System.Buffers.Binary;
using System.Diagnostics;
using System.Numerics;
using System.Security.Cryptography;
using Groundwork.Core;
using Groundwork.Persistence;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using WorldsYetUnseen.Interface;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    private ProceduralRenderHost? _flightRenderHost;
    private FlightWeather? _flightWeather;

    private VolumePublicationInfo? ReadCurrentOrbitalSource() =>
        _ports.Committed.Read().Root is VolumeWorldRoot root ? root.Terrain : null;

    // World publications and submissions are sequenced by this single-writer host.
    // The guard binds this frame to the immutable committed cut; render owners never
    // read or mutate world authority. Unsupported/out-of-flight calls only disable horizon.
    private RenderSubmissionResult SubmitOrbitalFrame(D3D12Renderer renderer, RenderFrame frame,
        long hostBeginQpc = 0, string? phase = null) =>
        _flightRenderHost is { } host ? host.SubmitOrbitalFrame(renderer, frame, hostBeginQpc, phase) :
        renderer.TrySubmit(OrbitalOccluderAdmission.Suppress(frame));

    private static string FullFramePhase(ProceduralFlightPhase phase) => phase switch
    {
        ProceduralFlightPhase.Ascent => "ascent", ProceduralFlightPhase.Injection => "injection",
        ProceduralFlightPhase.Orbit => "orbit", ProceduralFlightPhase.Brake => "brake",
        ProceduralFlightPhase.Descent => "return", ProceduralFlightPhase.FinalApproach => "landing", _ => "diagnostic",
    };

    // The pad of another landing place is known only after its ground is loaded. Two metres of slow approach allow for this.
    private const double ArrivalTolerance = 1;

    private double OrbitMeters => reference?.OrbitMeters ?? ReferencePlanet.OrbitHeight * Descriptor.RadiusMeters / ReferencePlanet.RadiusMeters;

    private static FlightReadings ReadFlight(ProceduralFlight flight, bool aborted = false) =>
        new((FlightLeg)flight.Phase, flight.Height, Length(flight.State.Velocity), aborted);

    private double FlightFloor(PlanetVector place) => cave is null ? planet.FlightFloor(place) : 0;
    private double FlightBoundary(PlanetVector place) => Descriptor.RadiusMeters + FlightFloor(place) + LandingFootprint.OuterHeight;

    // A player exists from the first step on. A recording flies before that, from the confirmed start of a new world. It must not
    // take the step: ground without the player is refused, and a coast route loads the ground of another coast.
    private bool HasFlightPlayer => Recorder is not null || _ports.Committed.Read().Root is VolumeWorldRoot { Player: not null };

    private async Task<(PlanetWalkState Player, bool Quit)> FlyAsync(VolumeStreamingCoordinator terrain,
        ProceduralRenderHost renderHost, PlanetWalkState player, PlanetVector? scriptedAnchor, bool scripted,
        CancellationToken token, bool abortAtFar = false)
    {
        if (slot is null || slot.ReadOnly || !HasFlightPlayer)
        {
            Notice("Flight needs a writable world and a verified player pose.", HudTopic.Flight, HudSeverity.Warning);
            return (player, false);
        }

        if (Connected && CheckLaunchSurface(terrain, player.Position) is not TakeoffStatus.Ready and var held)
        {
            if (scripted)
                throw new InvalidOperationException($"V3 takeoff requires a confirmed surface position ({held}).");
            diagnostics?.Write("flight-held", $"launch surface {held}");
            Notice(LaunchSurface.Describe(held, Keys.Name(GameKey.Flight)), HudTopic.Flight, HudSeverity.Warning);
            return (player, false);
        }

        await DropWalkTerrainAsync().ConfigureAwait(false);
        diagnostics?.Write("flight-requested", $"revision={_published.TerrainRevision}");
        var anchors = scriptedAnchor is { } requested ? [requested] : LandingFootprint.Anchors(player);
        var center = LandingFootprint.CoverageCenter(Descriptor, player.Position, FlightFloor(player.Position));
        using (var prebuilt = await PrepareTakeoffTerrainAsync(terrain, renderHost.Active, player,
            SelectTerrain(center, player.Heading, supportCells: LandingFootprint.SupportCells), token).ConfigureAwait(false))
        {
            var holdStarted = BiomeMeasurements.Start();
            await LoadAsync(terrain, renderHost.Active, player.Position, player.Heading, terrain.View.Frame, token,
                coverageCenter: center, supportCells: LandingFootprint.SupportCells, prebuilt: prebuilt).ConfigureAwait(false);
            BiomeMeasurements.Write("takeoff-hold", holdStarted);
        }
        var anchor = default(PlanetVector);
        var pad = default(PlanetVector);
        var digest = "";
        var blocked = "";
        var padStatus = TakeoffStatus.NoLevelGround;
        foreach (var candidate in anchors)
        {
            if (!TryFlightPad(terrain, candidate, out pad, out digest, out blocked, out padStatus))
                continue;
            anchor = candidate;
            break;
        }
        if (anchor == default)
        {
            if (scripted)
                throw new InvalidOperationException($"Takeoff blocked: {blocked}.");
            diagnostics?.Write("flight-held", blocked);
            Notice(LaunchSurface.Describe(padStatus, Keys.Name(GameKey.Flight)), HudTopic.Flight, HudSeverity.Warning);
            return (player, false);
        }
        var flightObserverEnabled = R09ReadinessObserver.FlightEnabled(
            Environment.GetEnvironmentVariable("WYU_FLIGHT_OBSERVER_TRACE"));
        var flightObserverEpisodes = 0;
        var revision = _published.TerrainRevision;
        renderHost.SetOrbitalCaptureScripted(scripted);
        var globeMode = ProceduralGlobe.ReadMode();
        if (ProceduralGlobe.NormalConeRequested && globeMode != ProceduralGlobe.MeshMode.Horizon)
            throw new InvalidOperationException("WYU_ORBIT_NORMAL_CONE requires WYU_ORBIT_MESHES=horizon.");
        var heldFrames = scripted ? OrbitRouteMeasurements.ReadHeldFrames() : 0;
        var route = scripted && heldFrames == 0 && OrbitRouteMeasurements.Enabled
            ? new OrbitRouteMeasurements(terrain.WorldIdentity, revision, globeMode) : null;
        var heldRoute = heldFrames != 0
            ? new OrbitRouteMeasurements(terrain.WorldIdentity, revision, globeMode, heldFrames) : null;
        var nextHeldView = 0;
        var orbitalEpoch = 0UL;
        var orbitalGroups = 0;
        var orbitalHorizon = false;
        // Only a recorded route names another place. A player always returns to the pad.
        var landingPlace = _sceneView?.Landing;
        var flight = new ProceduralFlight(Descriptor.RadiusMeters, pad, player.Heading, OrbitMeters, landingPlace);
        var (arrival, arrivalCenter, arrivalAnchor) = (player, center, anchor);
        if (landingPlace is { } place)
            (arrival, arrivalCenter, arrivalAnchor) = (player with { Position = place },
                LandingFootprint.CoverageCenter(Descriptor, place, FlightFloor(place)), place);
        if (scripted)
            FlightTrace("launch", flight, revision, digest);
        // The globe shows the same hills as the ground, so the horizon stays in place when the view changes.
        var hills = DrawsDistantTerrain ? _distantTerrain : null;
        var globeTask = Task.Run(() =>
        {
            var buildSample = BiomeMeasurements.StartBuild();
            var globe = cave is { } geology
                ? ProceduralGlobe.Build(Descriptor, geology.Field.SampleLandform, geology.Field.SampleMaterial, pad, null, token,
                    mode: globeMode)
                : ProceduralGlobe.Build(planet, pad, renderHost.Biomes, token, renderHost.BuildsOrbitalMaterials, globeMode, hills);
            BiomeMeasurements.WriteBuild("globe-build", buildSample);
            return globe;
        }, token);
        var far = false;
        var usedFar = false;
        var texturedOrbit = false;
        var warpReadback = renderHost.WarpReadback;
        var orbitReadback = false;
        var orbitMeshReceipt = false;
        var skySmoke = scripted && Environment.GetEnvironmentVariable("WYU_PACKAGE_G_SMOKE") == "1" && !SkyMeasurements.Enabled;
        var recoveryAtHandoff = MeasureR09 && scripted &&
            Environment.GetEnvironmentVariable("WYU_R09_RECOVERY_AT_HANDOFF") == "1";
        var orbitSkyChecked = false;
        var returnSkyChecked = false;
        var orbitPressurePrepared = false;
        var previousPhase = flight.Phase;
        var orbitStepDrawn = false;
        using var returnCancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        FlightReturnTerrain? returnTerrain = null;
        _flightRenderHost = renderHost;
        _flightWeather = flight.Weather;
        try
        {
            while (flight.Phase != ProceduralFlightPhase.Landed)
            {
                token.ThrowIfCancellationRequested();
                if (flight.Tick >= ProceduralFlight.StepLimit)
                    throw new InvalidOperationException("The procedural flight exceeded its fixed-step horizon.");
                var hostFrameBegin = FullFrameReceipts.Begin();
                var input = window.Capture();
                if (!scripted && PrototypeMenu.Pressed(input, InputControl.Escape))
                {
                    ShowInstruments(ReadFlight(flight, aborted: true));
                    return (player, true);
                }
                if (ReadHealthyRenderer(renderHost.Active).Surface != Groundwork.Rendering.RenderSurfaceState.Drawable ||
                    !scripted && Recorder is null && !window.Read().Focused)
                {
                    SuspendAudio();
                    await Task.Delay(16, token).ConfigureAwait(false);
                    continue;
                }

                var steps = scripted && !BiomeMeasurements.Enabled ? 120 : 12;
                long transitionStarted = 0;
                long acceptedAt = 0;
                string? transition = null;
                ulong? handoffTick = null;
                SkyPixels[]? beforeSky = null;
                for (var step = 0; step < steps; step++)
                {
                    // A recording draws the step of a change of view with both renderers.
                    var repeats = orbitStepDrawn && !usedFar;
                    var next = repeats ? flight.State : flight.Propose();
                    if (far && Length(next.Position) <= FlightBoundary(next.Position))
                    {
                        if (Recorder is { } recording && recording.DrawnTick != flight.Tick)
                            break;
                        SkyMeasurements.BeginHandoff("to-ground");
                        transitionStarted = BiomeMeasurements.Start();
                        transition = "to-ground";
                        var handoffStarted = MeasureR09 ? Stopwatch.GetTimestamp() : 0;
                        // Freeze flight at the normal return boundary before starting measured Recovery.
                        if (recoveryAtHandoff)
                            returnTerrain = await PrepareFlightReturnAsync(terrain, renderHost, arrival, arrivalCenter, revision, texturedOrbit,
                                returnCancellation.Token, handoffStarted).ConfigureAwait(false);
                        if (skySmoke)
                        {
                            handoffTick = checked(_environmentTick + (ulong)flight.Tick);
                            beforeSky = await CaptureFlightSkyAsync(renderHost.Active, terrain.View, flight.State.Position,
                                player.Heading, handoffTick.Value, far: true, token).ConfigureAwait(false);
                        }
                        if (warpReadback is not null)
                            await CaptureHandoffAsync(warpReadback, "far-before-return", renderHost.Active, terrain, player,
                                flight, digest, pad, (await globeTask.ConfigureAwait(false)).Meshes, token).ConfigureAwait(false);
                        var recoveryTiming = returnTerrain?.Timing;
                        var stopStarted = BiomeMeasurements.StartStop();
                        if (recoveryTiming is not null)
                            recoveryTiming.FarRendererStopStarted = Stopwatch.GetTimestamp();
                        await renderHost.StopAsync(qualifyHandoff: scripted).ConfigureAwait(false);
                        if (recoveryTiming is not null)
                            recoveryTiming.FarRendererStopped = Stopwatch.GetTimestamp();
                        BiomeMeasurements.WriteStop("far-stop", stopStarted);
                        var prepared = returnTerrain ?? throw new InvalidOperationException("Return terrain was not staged.");
                        if (recoveryTiming is not null)
                            recoveryTiming.GroundRendererStartupStarted = Stopwatch.GetTimestamp();
                        var nearReady = renderHost.NearAsync(terrain, token,
                            recoveryTiming is null ? null : recoveryTiming.RecordGroundRendererStarted);
                        try
                        {
                            await LoadAsync(terrain, renderHost.Active, arrival.Position, player.Heading, prepared.View.Frame, token,
                                coverageCenter: arrivalCenter, flightCamera: flight.State.Position, supportCells: LandingFootprint.SupportCells,
                                rendererReady: nearReady, returnTerrain: prepared,
                                flightTick: checked(_environmentTick + (ulong)flight.Tick), handoffStarted: handoffStarted,
                                warpReturn: warpReadback is null ? null : new(warpReadback, flight.Tick, digest, pad)).ConfigureAwait(false);
                        }
                        finally
                        {
                            await nearReady.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                        }
                        far = false;
                        if (beforeSky is not null)
                        {
                            var pixels = await CaptureFlightSkyAsync(renderHost.Active, terrain.View, flight.State.Position,
                                player.Heading, handoffTick!.Value, far: false, token).ConfigureAwait(false);
                            VerifyFlightSky(beforeSky, pixels, transition);
                            beforeSky = null;
                            handoffTick = null;
                        }
                        if (_published.TerrainRevision != revision || !TryFlightPad(terrain, arrivalAnchor, out var returned,
                                out var returnedDigest, out blocked) || returnedDigest != digest ||
                            Length(Subtract(landingPlace ?? pad, returned)) > (landingPlace is null ? 0.01 : ArrivalTolerance))
                            throw new InvalidOperationException($"Landing coverage or revision changed ({blocked}).");
                        if (landingPlace is not null)
                            pad = returned;
                        if (scripted)
                        {
                            // A ray outside the admitted volume must fail closed before the descent proceeds.
                            using var lease = terrain.TryRead() ?? throw new InvalidOperationException("No return coverage.");
                            if (SweepGear(lease, Add(pad, new(1000, 0, 0)), pad).Status != VolumeQueryStatus.CoverageUnavailable)
                                throw new InvalidOperationException("An unstreamed landing approach was admitted.");
                            FlightTrace("near-return", flight, revision, digest);
                        }
                        if (Recorder is not null)
                            break;
                    }

                    if (flight.Phase == ProceduralFlightPhase.FinalApproach)
                        next = ResolveTouchdown(terrain, flight.State, next, pad, revision);
                    _ = checked(_environmentTick + (ulong)flight.Tick + 1);
                    if (!repeats)
                        flight.Accept(next);
                    acceptedAt = Stopwatch.GetTimestamp();

                    if (!far && !usedFar && Length(next.Position) > FlightBoundary(next.Position))
                    {
                        if (Recorder is not null && !orbitStepDrawn)
                        {
                            orbitStepDrawn = true;
                            break;
                        }
                        if (SkyMeasurements.Enabled)
                        {
                            var measuredTick = checked(_environmentTick + (ulong)flight.Tick);
                            await MeasureSkyPhaseAsync(terrain, renderHost.Active,
                                FlightCamera(terrain.View, next.Position, player.Heading, measuredTick),
                                "ascent", false, measuredTick, token).ConfigureAwait(false);
                        }
                        SkyMeasurements.BeginHandoff("to-orbit");
                        transitionStarted = BiomeMeasurements.Start();
                        transition = "to-orbit";
                        if (skySmoke)
                        {
                            handoffTick = checked(_environmentTick + (ulong)flight.Tick);
                            beforeSky = await CaptureFlightSkyAsync(renderHost.Active, terrain.View, next.Position,
                                player.Heading, handoffTick.Value, far: false, token).ConfigureAwait(false);
                        }
                        var globe = await globeTask.ConfigureAwait(false);
                        SkyHandoffDiagnostics.Mark("globe-ready");
                        if (warpReadback is { MarkerOnly: false })
                            await CaptureHandoffAsync(warpReadback, "near-before-ascent", renderHost.Active, terrain, player,
                                flight, digest, pad, null, token).ConfigureAwait(false);
                        var farPredecessor = _published;
                        var admission = default(OrbitalOccluderAdmission);
                        if (globeMode == ProceduralGlobe.MeshMode.Horizon)
                        {
                            // Explicit proof work stays outside the protected worker and uses the
                            // already-accounted reader. Drop it before the unchanged zero-reader cut.
                            using var source = terrain.TryRead();
                            if (source is not null)
                                admission = OrbitalOccluderAdmission.FromCommitted(source, Descriptor, farPredecessor,
                                    checked(farPredecessor.View.RendererEpoch + 1), renderHost.OrbitalProfile(globe));
                        }
                        var stopStarted = BiomeMeasurements.StartStop();
                        await renderHost.StopAsync(qualifyHandoff: scripted).ConfigureAwait(false);
                        BiomeMeasurements.WriteStop("near-stop", stopStarted);
                        if (terrain.Statistics is not { MovementHeld: true, Readers: 0 })
                            throw new InvalidOperationException("The near renderer retained collision readers during the far handoff.");
                        await renderHost.FarAsync(globe, Descriptor, farPredecessor, admission, ReadCurrentOrbitalSource, token).ConfigureAwait(false);
                        globe = renderHost.OrbitalGeometry ?? throw new InvalidOperationException("Far geometry was not bound.");
                        // Return prebuild can advance terrain.View while this far owner stays active.
                        orbitalEpoch = checked(farPredecessor.View.RendererEpoch + 1);
                        texturedOrbit = globe.Textured;
                        if (route is not null || heldRoute is not null)
                        {
                            orbitalGroups = globe.Grouped?.Instances.Length ?? 2;
                            orbitalHorizon = globe.Grouped?.UsesOrbitalHorizon ?? false;
                        }
                        far = true;
                        usedFar = true;
                        if (warpReadback is { MarkerOnly: true })
                        {
                            await CaptureHandoffAsync(warpReadback, "landing-marker", renderHost.Active, terrain, player,
                                flight, digest, pad, globe.Meshes, token).ConfigureAwait(false);
                            return (player, true);
                        }
                        if (warpReadback is not null)
                            await CaptureHandoffAsync(warpReadback, "far-after-ascent", renderHost.Active, terrain, player,
                                flight, digest, pad, globe.Meshes, token).ConfigureAwait(false);
                        if (beforeSky is not null)
                        {
                            var pixels = await CaptureFlightSkyAsync(renderHost.Active, terrain.View, next.Position,
                                player.Heading, handoffTick!.Value, far: true, token).ConfigureAwait(false);
                            VerifyFlightSky(beforeSky, pixels, transition);
                        }
                        if (scripted)
                            FlightTrace("far-ascent", flight, revision, digest);
                        break;
                    }
                    if (flight.Phase != previousPhase)
                    {
                        previousPhase = flight.Phase;
                        diagnostics?.Write("flight", FormattableString.Invariant(
                            $"stage={flight.Phase} tick={flight.Tick} revision={revision}"));
                        if (scripted)
                            FlightTrace(flight.Phase.ToString(), flight, revision, digest);
                        break;
                    }
                }
                if (landingPlace is not null)
                    _flightWeather = flight.Weather;
                ObserveFlightAudio(flight, player.Heading);
                var frameStarted = far && flight.Phase == ProceduralFlightPhase.Orbit ? BiomeMeasurements.Start() : 0;
                var sequence = ++_sequence;
                var renderer = renderHost.Active;
                OrbitMaterialHost?.RetryMaterials(renderer, sequence);
                var tick = checked(_environmentTick + (ulong)flight.Tick);
                var fraction = heldRoute is not null || SkyMeasurements.Enabled || Recorder is not null ||
                    acceptedAt == 0 || flight.Phase == ProceduralFlightPhase.Landed ? 1 :
                    Math.Clamp(Stopwatch.GetElapsedTime(acceptedAt).TotalSeconds * 60, 0, 1);
                var presentationTick = fraction == 1 ? tick : tick - 1;
                var subTick = fraction == 1 ? 0 : fraction;
                // The fixed heading of the player would point up or down a quarter of the planet later, and the view would turn around.
                var heading = flight.Heading;
                var camera = FlightCamera(terrain.View, flight.State.Position, heading, presentationTick, subTick);
                var nearCamera = ApplyFlightSunlight(camera, presentationTick, subTick);
                var orbitCamera = texturedOrbit ? nearCamera : nearCamera.Sunlight is { } sun
                    ? camera with { Tint = ReferenceSunlight.GlobeTint(camera.Position, sun) } : camera;
                var orbit = GlobeFrame(sequence, orbitCamera, flight.State.Position, heading, presentationTick, subTick);
                if (scripted && _weather is not null)
                {
                    if (camera.Fog is not { } fog || (far && fog.MaxOpacity != 0))
                        throw new InvalidOperationException("Flight weather did not fade at the orbit boundary.");
                    if (transition is not null)
                    {
                        if (nearCamera.ClearColor != orbit.ClearColor || orbitCamera.Tint != orbit.Scene!.Value.Tint ||
                            nearCamera.Sky != orbit.Sky ||
                            (orbit.Sky is { } sky && nearCamera.Sunlight is { } light && sky.SunDirection != light.Direction))
                            throw new InvalidOperationException("Daylight changed at the renderer handoff.");
                    }
                    if (flight.Phase == ProceduralFlightPhase.Landed && fog.MaxOpacity <= 0)
                        throw new InvalidOperationException("Local fog did not return after descent.");
                }
                var sampleOrbit = warpReadback is not null && !orbitReadback && far && flight.Phase == ProceduralFlightPhase.Orbit;
                if (sampleOrbit)
                    warpReadback!.Arm("orbit-globe", sequence);
                var orbitSubmit = frameStarted != 0 && orbitDemo && OrbitPbrMeasurements.Enabled
                    ? Stopwatch.GetTimestamp() : 0;
                if (!far)
                    PumpNearFlight(terrain);
                SkyHandoffDiagnostics.Mark(far ? "far-frame-submit" : "near-frame-submit", sequence);
                if (SkyMeasurements.RouteGpuEnabled)
                    SkyMeasurements.RegisterRoute(renderer, sequence, flight.Phase.ToString(), presentationTick,
                        far ? orbitCamera : nearCamera, far ? orbit.Scene : null, far, scripted);
                var flightObserver = R09ReadinessObserver.SampleFlight(flightObserverEnabled,
                    scripted && far && flight.Phase == ProceduralFlightPhase.Orbit,
                    new(far ? orbitalEpoch : _published.View.RendererEpoch, _published.Generation, revision, sequence),
                    ref flightObserverEpisodes);
                var flightStarted = flightObserver is null ? 0 : Stopwatch.GetTimestamp();
                RenderSubmissionResult? applicationSubmission = null;
                var orbitalHorizonHostEligible = false;
                var routeSubmit = route is null ? 0 : Stopwatch.GetTimestamp();
                long routeObserved = 0;
                // Flight and camera stand at the same step, so the numbers belong to this frame.
                if (!scripted)
                    ShowInstruments(ReadFlight(flight));
                try
                {
                    flightObserver?.RecordLive(R09ObserverPhase.SubmitEntered);
                    var submitted = far
                        ? SubmitOrbitalFrame(renderer, SkyMeasurements.Submit(orbit), hostFrameBegin, FullFramePhase(flight.Phase))
                        : renderer.TrySubmitVolumeCamera(_published.Generation, sequence, SkyMeasurements.Submit(nearCamera));
                    applicationSubmission = submitted;
                    flightObserver?.RecordLive(R09ObserverPhase.SubmitReturned);
                    RequireFrame(submitted);
                    BiomeQueryCounters.Current?.Frame(far ? "orbit" : "flight-near",
                        far ? orbitalEpoch : _published.View.RendererEpoch, far ? 0 : _published.Generation, globeIdle: far);
                    orbitalHorizonHostEligible = far && renderHost.LastOrbitalHorizonHostEligible;
                    if (scripted || Recorder is not null || flight.Phase == ProceduralFlightPhase.Landed)
                    {
                        await FlightPresentationWait.WaitAsync(
                            waitToken => renderer.WaitForPresentedAsync(sequence, waitToken).AsTask(),
                            () => renderer.Read().LastPresentedSequence >= sequence,
                            () => RequireHealthyRenderer(renderer.Read()),
                            () => window.Read().Phase == HostWindowPhase.Minimized, token).ConfigureAwait(false);
                        // This is an actual final readiness check after notification/fallback;
                        // no delay rows are invented for an event-assisted acknowledgement.
                        if (flightObserver is not null &&
                            !flightObserver.Check(() => renderer.Read().LastPresentedSequence >= sequence))
                            throw new InvalidOperationException("Flight presentation readiness changed after acknowledgment.");
                    }
                }
                finally
                {
                    routeObserved = route is null ? 0 : Stopwatch.GetTimestamp();
                    // Read/report only when explicitly enabled; never mask the original route failure.
                    if (flightObserver is not null)
                    {
                        try { flightObserver.TryWriteFlight(flightStarted, Stopwatch.GetTimestamp(),
                            renderer.Read().LastPresentedSequence, applicationSubmission?.ToString()); }
                        catch (Exception) { }
                    }
                }
                if (far && MeasureR09 && !orbitMeshReceipt && globeMode != ProceduralGlobe.MeshMode.Baseline)
                {
                    var presented = renderer.Read().LastPresentedSequence;
                    var geometry = renderHost.OrbitalGeometry ?? throw new InvalidOperationException("No bound far geometry.");
                    if (presented != sequence || geometry.Grouped is not { } orbitRegion)
                        throw new InvalidOperationException("R09 did not observe the exact requested grouped orbital frame.");
                    var mode = globeMode == ProceduralGlobe.MeshMode.Horizon ? "horizon" : "grouped";
                    Console.WriteLine(FormattableString.Invariant(
                        $"R09 ORBIT MESH receipt mode={mode} groups={orbitRegion.Instances.Length} horizon={(orbitRegion.UsesOrbitalHorizon ? 1 : 0)} textured={(geometry.Textured ? 1 : 0)} sequence={presented} epoch={orbitalEpoch}"));
                    orbitMeshReceipt = true;
                }
                // Legacy R09/route/hold horizon fields retain region-capability semantics.
                // The separate host decision cannot certify C: a native, sequence-bound record
                // of suppression/camera admission and actual rejected groups is still missing.
                if (far && globeMode == ProceduralGlobe.MeshMode.Horizon && SkyMeasurements.Enabled)
                    SkyMeasurements.Write(new { kind = "orbit-horizon-host-eligibility", sequence,
                        hostEligible = orbitalHorizonHostEligible,
                        regionHorizonCapable = renderHost.OrbitalGeometry?.Grouped?.UsesOrbitalHorizon ?? false,
                        nativeRecordAvailable = false,
                        source = renderHost.OrbitalGeometry?.Admission.Source, destinationEpoch = orbitalEpoch });
                var orbitReceipt = orbitSubmit != 0 ? Stopwatch.GetTimestamp() : 0;
                if (route is not null)
                {
                    var epoch = far ? orbitalEpoch : _published.View.RendererEpoch;
                    route.Record(flight.Phase, flight.Tick, sequence, renderer.Read().LastPresentedSequence,
                        epoch, far ? orbitalGroups : 0, far && orbitalHorizon, far && texturedOrbit, routeSubmit, routeObserved);
                }
                if (far && !orbitPressurePrepared && MeasureR09 && renderHost.TexturePressure is not null &&
                    R09IndependentTexturePressure.OrbitRequested)
                {
                    if (!texturedOrbit)
                        throw new InvalidOperationException("Orbit Combined pressure requires a textured orbit frame.");
                    await PrepareOrbitPressureMaterialsAsync(renderer, null,
                        next => { var started = FullFrameReceipts.Begin(); return SubmitOrbitalFrame(renderer, orbit with { Sequence = next }, started); }, token).ConfigureAwait(false);
                    orbitPressurePrepared = true;
                }
                if (SkyMeasurements.Enabled && far && !orbitSkyChecked && flight.Phase == ProceduralFlightPhase.Orbit)
                {
                    orbitSkyChecked = true;
                    await MeasureSkyPhaseAsync(terrain, renderer, camera, "orbit", true, presentationTick, token, texturedOrbit).ConfigureAwait(false);
                }
                // Sample the accepted, presented descent before the ordinary return handoff.
                // This hold is outside the completed frame and the later handoff/recovery clocks.
                if (far && !returnSkyChecked && flight.Phase == ProceduralFlightPhase.Descent &&
                    FullFrameReceipts.Current is not null && FullFrameReceipts.ReferenceSamplesFor("return"))
                {
                    // Interactive captures do not perform the scripted frame wait above.
                    if (!scripted)
                        await FlightPresentationWait.WaitAsync(
                            waitToken => renderer.WaitForPresentedAsync(sequence, waitToken).AsTask(),
                            () => renderer.Read().LastPresentedSequence >= sequence,
                            () => RequireHealthyRenderer(renderer.Read()),
                            () => window.Read().Phase == HostWindowPhase.Minimized, token).ConfigureAwait(false);
                    returnSkyChecked = true;
                    await MeasureSkyPhaseAsync(terrain, renderer, camera, "return", true, presentationTick, token, texturedOrbit).ConfigureAwait(false);
                }
                if (sampleOrbit)
                {
                    await warpReadback!.CompleteAsync(renderer, terrain, _published,
                        new(Descriptor.Seed, flight.Tick, presentationTick, subTick, digest, pad, null, orbit.Scene!.Value, false),
                        (await globeTask.ConfigureAwait(false)).Meshes, token).ConfigureAwait(false);
                    orbitReadback = true;
                }
                if (warpReadback is not null && flight.Phase == ProceduralFlightPhase.FinalApproach)
                {
                    await CaptureEditedApproachAsync(warpReadback, renderer, terrain, flight, camera, player.Heading,
                        digest, pad, token).ConfigureAwait(false);
                    return (player, true);
                }
                if (skySmoke && (transition is not null || !orbitSkyChecked && flight.Phase == ProceduralFlightPhase.Orbit))
                {
                    var checkpoint = transition ?? "orbit";
                    if (camera.Sky is not { } sky || !orbit.IsValid || sky != orbit.Sky ||
                        (checkpoint == "orbit" && sky.EyeMeters.Length() <= sky.AtmosphereRadiusMeters))
                        throw new InvalidOperationException($"Invalid sky at {checkpoint}.");
                    orbitSkyChecked |= checkpoint == "orbit";
                    Console.WriteLine(FormattableString.Invariant(
                        $"PACKAGE G {checkpoint} seed={Descriptor.Seed} flightTick={flight.Tick} present={sequence} radius={sky.EyeMeters.Length():F3}"));
                }
                BiomeMeasurements.Write("orbit", frameStarted);
                if (orbitReceipt != 0)
                    OrbitPbrMeasurements.WriteFrame("orbit", flight.Tick, sequence, 0, orbitSubmit, orbitReceipt, renderer);
                if (transition is not null)
                    BiomeMeasurements.Write(transition, transitionStarted);
                if (heldRoute is not null && HeldOrbitSite(nextHeldView, far, flight.Phase) is { } heldSite)
                {
                    var epoch = far ? orbitalEpoch : _published.View.RendererEpoch;
                    var heldFrame = SkyMeasurements.Submit(orbit);
                    var heldCamera = SkyMeasurements.Submit(nearCamera);
                    var generation = _published.Generation;
                    var nearView = far ? (VolumeViewIdentity?)null : _published.View;
                    var checkTextures = renderHost.BuildsOrbitalMaterials && renderHost.TerrainTexturesEnabled;
                    await CaptureHeldOrbitAsync(heldRoute, heldFrames, heldSite, flight, renderer, epoch,
                        far ? orbitalGroups : 0, far && orbitalHorizon, far && texturedOrbit, renderHost, far ? null : terrain, nearView, checkTextures,
                        far ? (next, started) => SubmitOrbitalFrame(renderer, heldFrame with { Sequence = next }, started, heldSite)
                            : (next, _) => renderer.TrySubmitVolumeCamera(generation, next, heldCamera), token).ConfigureAwait(false);
                    nextHeldView++;
                }
                if (far && returnTerrain is null && !recoveryAtHandoff)
                    returnTerrain = await PrepareFlightReturnAsync(terrain, renderHost, arrival, arrivalCenter, revision, texturedOrbit, returnCancellation.Token).ConfigureAwait(false);
                if (abortAtFar && far)
                    return (player, true);
                if (Recorder is { } recorder)
                {
                    if (transition is not null)
                        recorder.Change(transition);
                    await recorder.FrameAsync(renderer, flight, far, token).ConfigureAwait(false);
                }
                else if (!scripted)
                {
                    if (overlay is not null)
                        overlay.Performance = AppendAuroraStatus(renderer, null);
                    await Task.Delay(16, token).ConfigureAwait(false);
                }
            }
        }
        finally
        {
            EndFlightAudio();
            _flightRenderHost = null;
            _flightWeather = null;
            renderHost.ClearOrbitalAdmission();
            if (returnTerrain is { } pending)
            {
                await returnCancellation.CancelAsync().ConfigureAwait(false);
                await ((Task)pending.Generated).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                pending.Pressure?.Dispose();
                pending.Work.Dispose();
            }
            // Both CPU workers settle before the host retires terrain or the window.
            await ((Task)globeTask).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
        if (!flight.CompletedOrbit || !usedFar || far)
            throw new InvalidOperationException("Flight did not complete the near/far/near orbital route.");
        // The recorded flight ends here. The player of the world never left the start, so there is no landing to save.
        if (landingPlace is not null)
            return (player, false);
        var landing = new ProceduralLanding(flight.State.Position, revision, flight.Tick);
        var position = await PublishLandingAsync(terrain, player, landing, token).ConfigureAwait(false);
        _environmentTick = checked(_environmentTick + (ulong)flight.Tick);
        _powerSteps = checked(_powerSteps + (int)flight.Tick);
        _craftSteps = checked(_craftSteps + (int)flight.Tick);
        // Only a committed touchdown may declare the landing reference population.
        if (FullFrameReceipts.Current is not null && FullFrameReceipts.ReferenceSamplesFor("landing"))
            await MeasureSkyPhaseAsync(terrain, renderHost.Active,
                FlightCamera(terrain.View, position.Position, position.Heading, _environmentTick),
                "landing", false, _environmentTick, token).ConfigureAwait(false);
        diagnostics?.Write("touchdown", FormattableString.Invariant(
            $"tick={landing.FlightTick} revision={revision} overlay={digest}"));
        Notice($"Touchdown confirmed. {Keys.Name(GameKey.Save)} saves this landing.", HudTopic.Flight);
        if (scripted)
            BiomeQueryCounters.Current?.Write("flight-near", "orbit");
        route?.Write();
        heldRoute?.Write();
        if (scripted)
            FlightTrace("touchdown", flight, revision, digest);
        if (scripted && Connected)
            await GameHost.VerifyConnectedProfilesAsync(window, slot!, (await globeTask.ConfigureAwait(false)).Meshes, token).ConfigureAwait(false);
        return (position, false);
    }

    // Every camera frame near the ground adds a terrain event. Unread events fill the journal, which stops the terrain.
    // The far leg keeps its events for the timing of the return.
    private void PumpNearFlight(VolumeStreamingCoordinator terrain)
    {
        Props?.Pump();
        CaveProps?.Pump();
        Drain(terrain);
    }

    private sealed record FlightReturnTerrain(VolumeViewIdentity View, ulong Revision, VolumeStreamingSelection Selection,
        VolumeStreamingWork Work, Task<bool> Generated, R09Timing? Timing, R09Pressure? Pressure);

    private static string? HeldOrbitSite(int nextView, bool far, ProceduralFlightPhase phase) => (nextView, far, phase) switch
    {
        (0, true, ProceduralFlightPhase.Injection) => "far-ascent",
        (1, true, ProceduralFlightPhase.Brake) => "far-return",
        (2, false, ProceduralFlightPhase.FinalApproach) => "near-landing",
        _ => null,
    };

    private async Task CaptureHeldOrbitAsync(OrbitRouteMeasurements measurements, int frames, string site,
        ProceduralFlight flight, D3D12Renderer renderer, ulong epoch, int groups, bool horizon, bool textured,
        ProceduralRenderHost host, VolumeStreamingCoordinator? nearTerrain, VolumeViewIdentity? nearView, bool checkTextures, Func<ulong, long, RenderSubmissionResult> submit,
        CancellationToken token)
    {
        // Near camera submissions append to the existing 256-entry terrain journal.
        // Consume settled records between batches, outside the measured QPC windows.
        const int drainInterval = 128;
        var preexistingRecords = nearTerrain is null ? 0 : Drain(nearTerrain);
        var warmupRecords = 0;
        var measuredRecords = 0;
        var sequence = 0UL;
        var replacedBefore = renderer.Read().ReplacedFrames;
        // Renderer owners signal their Present acknowledgments. Polling would add
        // sleep-timer latency to each producer turn of the held workload.
        using var receiptDeadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        D3D12TextureDiagnostics? settledTextures = null;
        if (checkTextures)
        {
            // The first near landing frame may retain coarse mips. Give the
            // existing production retry loop a bounded confirmation Present at
            // this same camera and tick before entering the timed window.
            for (var warmup = 0; warmup < OrbitTerrainMaterials.MaximumPreparationFrames; warmup++)
            {
                token.ThrowIfCancellationRequested();
                var hostFrameBegin = FullFrameReceipts.Begin();
                var ready = host.MaterialsResident(renderer, nearView);
                var skippedBefore = renderer.Read().SkippedFrames;
                var before = renderer.ReadTextureDiagnostics();
                sequence = ++_sequence;
                host.RetryMaterials(renderer, sequence);
                RequireFrame(submit(sequence, hostFrameBegin));
                _ = await WaitHeldReceiptAsync("preparation", warmup + 1, skippedBefore).ConfigureAwait(false);

                var after = renderer.ReadTextureDiagnostics();
                var readyToMeasure = ready && AreStableTextures(before, after) && host.MaterialsResident(renderer, nearView);
                if (nearTerrain is not null && ((warmup + 1) % drainInterval == 0 || readyToMeasure))
                    warmupRecords += Drain(nearTerrain);
                if (readyToMeasure)
                {
                    if (nearTerrain is not null)
                        RequireHeldJournalHealth(nearTerrain, warmupRecords, warmup + 1);
                    settledTextures = after;
                    Console.WriteLine(FormattableString.Invariant(
                        $"ORBIT HOLD PREPARED {Environment.ProcessId} {site} {flight.Tick} {sequence} {epoch} {warmup + 1} {OrbitTerrainMaterials.MapCount} {after.ResidentAndPendingBytes} {after.UploadedBytes}"));
                    break;
                }
            }

            if (settledTextures is null)
                throw new InvalidOperationException($"The production texture maps did not settle at {site} before the stationary sample.");
        }

        for (var index = 0; index < frames; index++)
        {
            token.ThrowIfCancellationRequested();
            var hostFrameBegin = FullFrameReceipts.Begin();
            sequence = ++_sequence;
            var skippedBefore = renderer.Read().SkippedFrames;
            var submitted = Stopwatch.GetTimestamp();
            RequireFrame(submit(sequence, hostFrameBegin));
            var receipt = await WaitHeldReceiptAsync("measurement", index + 1, skippedBefore).ConfigureAwait(false);
            var observed = Stopwatch.GetTimestamp();
            measurements.Record(flight.Phase, flight.Tick, sequence, receipt.LastPresentedSequence, epoch,
                groups, horizon, textured, submitted, observed, site);
            if (nearTerrain is not null && ((index + 1) % drainInterval == 0 || index + 1 == frames))
            {
                measuredRecords += Drain(nearTerrain);
                RequireHeldJournalHealth(nearTerrain, measuredRecords, index + 1);
            }
        }

        if (settledTextures is { } settled &&
            (!host.MaterialsResident(renderer, nearView) || !AreStableTextures(settled, renderer.ReadTextureDiagnostics())))
            throw new InvalidOperationException($"The production texture maps changed while holding {site}.");

        if (nearTerrain is not null)
            Console.WriteLine(FormattableString.Invariant(
                $"ORBIT HOLD JOURNAL {Environment.ProcessId} {site} {flight.Tick} {sequence} {epoch} {preexistingRecords} {warmupRecords} {measuredRecords} active"));
        Console.WriteLine(FormattableString.Invariant(
            $"ORBIT HOLD COMPLETE {Environment.ProcessId} {site} {flight.Tick} {sequence - (ulong)frames + 1} {sequence} {epoch} {frames}"));

        void RequireHeldJournalHealth(VolumeStreamingCoordinator terrain, int records, int expected)
        {
            var stopped = terrain.Statistics.Stopped;
            if (stopped || records != expected)
                throw new InvalidOperationException(FormattableString.Invariant(
                    $"Stationary {site} sequence {sequence} terrain journal recorded {records} of {expected} exact held camera events, stopped={stopped}."));
        }

        async Task<RendererSnapshot> WaitHeldReceiptAsync(string stage, int sample, ulong skippedBefore)
        {
            receiptDeadline.CancelAfter(TimeSpan.FromSeconds(30));
            try
            {
                var receipt = RequireHealthyRenderer(
                    await renderer.WaitForPresentedAsync(sequence, receiptDeadline.Token).ConfigureAwait(false));
                if (receipt.Surface != RenderSurfaceState.Drawable || receipt.AppliedWidth != 1920 ||
                    receipt.AppliedHeight != 1080 || receipt.LastPresentedSequence != sequence ||
                    receipt.ReplacedFrames != replacedBefore || receipt.SkippedFrames != skippedBefore)
                    throw new InvalidOperationException($"The stationary {site} sample requires one exact drawable native 1920x1080 Present.");
                return receipt;
            }
            catch (Exception error) when (error is InvalidOperationException ||
                error is OperationCanceledException && !token.IsCancellationRequested)
            {
                var state = renderer.Read();
                var phase = window.Read().Phase;
                Console.WriteLine(FormattableString.Invariant(
                    $"ORBIT HOLD FAILED {Environment.ProcessId} {site} {flight.Tick} {sequence} {epoch} {stage} {sample} accepted={state.LastAcceptedSequence} presented={state.LastPresentedSequence} skippedBefore={skippedBefore} skipped={state.SkippedFrames} replacedBefore={replacedBefore} replaced={state.ReplacedFrames} surface={state.Surface} extent={state.AppliedWidth}x{state.AppliedHeight} window={phase} lifecycle={state.Lifecycle}"));
                if (error is OperationCanceledException)
                    throw new TimeoutException($"Timed out waiting for stationary {site} sequence {sequence} to receive a Present acknowledgment.", error);
                throw;
            }
            finally
            {
                receiptDeadline.CancelAfter(Timeout.InfiniteTimeSpan);
            }
        }

        static bool AreStableTextures(D3D12TextureDiagnostics before, D3D12TextureDiagnostics after) =>
            before is { StagingBytes: 0, ResidentAndPendingBytes: > 0, UploadedBytes: > 0 } && after.StagingBytes == 0 &&
            before.ResidentAndPendingBytes == after.ResidentAndPendingBytes && before.UploadedBytes == after.UploadedBytes;
    }

    private sealed record FlightReturnReadback(Wp11WarpReadback Readback, int Tick, string Digest, PlanetVector Pad);

    private RenderFrame GlobeFrame(ulong sequence, VolumeCamera camera, PlanetVector craft, PlanetVector heading,
        ulong tick, double fraction) => camera.Sky is not null || orbitDemo || (reference is not null && ReferenceSky.Enabled)
        ? ProceduralGlobe.Frame(sequence, camera.Sky is { } sky && volumeAurora is not null
            ? camera with { Sky = VolumeAuroraProfile.OverGlobe(sky, volumeAurora) } : camera)
        : LegacyGlobeFrame(sequence, craft, heading, FlightPresentationClock((tick, fraction), _previewTime));

    private RenderFrame LegacyGlobeFrame(ulong sequence, PlanetVector craft, PlanetVector heading,
        (ulong Tick, double Fraction) clock) =>
        ProceduralGlobe.LegacyFrame(sequence, craft, heading, Atmosphere(FlightEye(craft), clock.Tick, clock.Fraction));

    // Without a sky the camera carries no sun direction, so the light must use the same clock as the flight camera.
    private VolumeCamera ApplyFlightSunlight(VolumeCamera camera, ulong tick, double fraction)
    {
        var clock = FlightPresentationClock((tick, fraction), _previewTime);
        return ApplySunlight(camera, clock.Tick, clock.Fraction);
    }

    private async Task CaptureHandoffAsync(Wp11WarpReadback readback, string checkpoint, D3D12Renderer renderer,
        VolumeStreamingCoordinator terrain, PlanetWalkState player, ProceduralFlight flight, string digest, PlanetVector pad,
        RenderMeshPair? globe, CancellationToken token)
    {
        var hostFrameBegin = FullFrameReceipts.Begin();
        var sequence = ++_sequence;
        var tick = checked(_environmentTick + (ulong)flight.Tick);
        var camera = FlightCamera(terrain.View, flight.State.Position, player.Heading, tick);
        readback.Arm(checkpoint, sequence);
        if (globe is not null)
        {
            if (readback.MarkerOnly)
            {
                var forward = Vector3.Normalize(ProceduralGlobe.MarkerAimPoint(globe) - ProceduralGlobe.Float(camera.Position));
                var tangent = ProceduralGlobe.Float(player.Heading);
                var up = Vector3.Normalize(tangent - forward * Vector3.Dot(forward, tangent));
                camera = ApplySky(camera with { Forward = forward, Up = up }, tick, 0,
                    ReferenceDaylight.PreviewEnabled ? Atmosphere(camera.Position, tick) : null);
            }
            var frame = readback.MarkerOnly ? ProceduralGlobe.Frame(sequence, camera) :
                GlobeFrame(sequence, camera, flight.State.Position, player.Heading, tick, 0);
            RequireFrame(SubmitOrbitalFrame(renderer, frame, hostFrameBegin));
            await readback.CompleteAsync(renderer, terrain, _published,
                new(Descriptor.Seed, flight.Tick, tick, 0, digest, pad, null, frame.Scene!.Value, false, readback.MarkerOnly), globe, token)
                .ConfigureAwait(false);
        }
        else
        {
            camera = ApplySunlight(camera, tick, 0);
            RequireFrame(renderer.TrySubmitVolumeCamera(_published.Generation, sequence, camera));
            await CompleteNearReadbackAsync(readback, renderer, terrain, camera, flight.Tick, tick, 0, digest, pad, false, token)
                .ConfigureAwait(false);
        }
    }

    private async Task CaptureEditedApproachAsync(Wp11WarpReadback readback, D3D12Renderer renderer,
        VolumeStreamingCoordinator terrain, ProceduralFlight flight, VolumeCamera flightCamera, PlanetVector heading,
        string digest, PlanetVector pad, CancellationToken token)
    {
        // Keep the actual approach eye. The regular flight tilt can put the pad below the viewport.
        var tick = checked(_environmentTick + (ulong)flight.Tick);
        var forward = Vector3.Normalize(ProceduralGlobe.Float(Subtract(pad, flightCamera.Position)));
        var tangent = ProceduralGlobe.Float(heading);
        var up = Vector3.Normalize(tangent - forward * Vector3.Dot(forward, tangent));
        var camera = ApplySunlight(ApplySky(FlightCamera(terrain.View, flight.State.Position, heading, tick) with
        {
            Forward = forward,
            Up = up,
        }, tick, 0, ReferenceDaylight.PreviewEnabled ? Atmosphere(flightCamera.Position, tick) : null), tick, 0);
        var sequence = ++_sequence;
        readback.Arm("edited-final-approach", sequence);
        RequireFrame(renderer.TrySubmitVolumeCamera(_published.Generation, sequence, camera));
        await CompleteNearReadbackAsync(readback, renderer, terrain, camera, flight.Tick, tick, 0, digest, pad, true, token)
            .ConfigureAwait(false);
    }

    private Task CompleteNearReadbackAsync(Wp11WarpReadback readback, D3D12Renderer renderer,
        VolumeStreamingCoordinator terrain, VolumeCamera camera, int flightTick, ulong tick, double fraction,
        string digest, PlanetVector pad, bool aimedAtEdit, CancellationToken token)
    {
        var origin = camera.View.Frame;
        var view = Matrix4x4.CreateLookTo(origin.ToLocal(camera.Position), camera.Forward, camera.Up);
        var scene = new RenderScene(Matrix4x4.Identity, camera.Tint, view, camera.FieldOfView, camera.NearPlane, camera.FarPlane)
        {
            Fog = camera.Fog,
            Sunlight = camera.Sunlight,
        };
        return readback.CompleteAsync(renderer, terrain, _published,
            new(Descriptor.Seed, flightTick, tick, fraction, digest, pad, origin, scene, aimedAtEdit), null, token);
    }

    private async Task<FlightReturnTerrain> PrepareFlightReturnAsync(VolumeStreamingCoordinator terrain, ProceduralRenderHost renderHost,
        PlanetWalkState player, PlanetVector center, ulong revision, bool texturedOrbit, CancellationToken token, long? handoffStarted = null)
    {
        var started = handoffStarted ?? Stopwatch.GetTimestamp();
        var timing = StartR09(VolumeWorkClass.Recovery, started, recoveryAtHandoff: handoffStarted.HasValue);
        var previous = terrain.View;
        var frame = previous.Frame.TryRebase(player.Position, out var rebased) ? rebased : previous.Frame;
        var texturePressure = timing is null ? null : renderHost.TexturePressure;
        var farRenderer = texturePressure is null ? null : renderHost.Active;
        var farView = texturePressure?.FarView;
        if (texturePressure is not null && (farView is not { } oldFar || oldFar.World != terrain.WorldIdentity ||
            oldFar.TerrainRevision != revision || oldFar.View.RendererEpoch != checked(previous.RendererEpoch + 1)))
            throw new InvalidOperationException("R09 Recovery did not match the intervening Far Horizon owner and terrain revision.");
        // Both the ordinary textured orbit and the diagnostic fixed scene have their own intervening ownership epoch.
        var rendererEpoch = checked(previous.RendererEpoch + (texturedOrbit || farView.HasValue ? 2UL : 1UL));
        var view = terrain.ChangeView(frame, rendererEpoch);
        if (view.RendererEpoch <= previous.RendererEpoch || !terrain.Statistics.MovementHeld)
            throw new InvalidOperationException("Could not reserve the held return view.");
        var selection = SelectTerrain(center, player.Heading, supportCells: LandingFootprint.SupportCells);
        var (work, admission) = await AdmitTerrainAsync(terrain,
            new(VolumeWorkClass.Recovery, view, revision, revision, selection, null), started, token, timing).ConfigureAwait(false);
        if (admission != VolumeAdmission.Accepted || work is null)
            throw TerrainAdmissionFailure(admission);
        R09Pressure? pressure = null;
        try
        {
            pressure = timing is null ? null : await StartR09PressureAsync(token).ConfigureAwait(false);
            var generated = pressure is null ? ExecuteTerrainAsync(work, token, "return-terrain-build")
                : pressure.RunProtectedAsync(work, timing!, terrain, selection, revision, token,
                    recoveryPressure: texturePressure, farRenderer: farRenderer);
            // An old-owner queue wait cannot outlive this call: the next far frame or renderer Stop would use that queue.
            if (texturePressure is not null && (!await generated.ConfigureAwait(false) || timing?.RecoveryCopy is null))
                throw new InvalidOperationException("R09 Recovery did not settle its independent Far Horizon copy.");
            return new(view, revision, selection, work, generated, timing, pressure);
        }
        catch
        {
            pressure?.Dispose();
            work.Dispose();
            throw;
        }
    }

    /// <summary>One step of the player among terrain and placed blocks. Walking and the step after a landing share it,
    /// so that a place where the player can stand is also a place to return to.</summary>
    private VolumeMovementDraft? PlanWalkingStep(VolumeStreamingCoordinator terrain, PlanetWalkState state, double forward,
        double right, out VolumeQueryStatus status, double vertical = 0)
    {
        ObserveOutposts(state.Position);
        var obstacles = Obstacles(ReadInventory()?.Construction);
        if (cave is not null)
        {
            if (CaveProps?.FindSolid(state.Position) is not { } boulders)
                return PlanCaveMovement(terrain, state, forward, right, out status, obstacles?.Query);
            if (forward != 0 || right != 0)
                (forward, right) = boulders.Follow(state, ReferenceProps.FindSlope(terrain, state), forward, right);
            return PlanCaveMovement(terrain, state, forward, right, out status, boulders.With(obstacles?.Query));
        }
        var query = obstacles?.Query;
        if (Props?.FindSolid(terrain, _published, state.Position) is { } solid)
        {
            if (forward != 0 || right != 0)
                (forward, right) = solid.Follow(state, ReferenceProps.FindSlope(terrain, state), forward, right);
            query = solid.With(query);
        }
        if (PlanSwimmingStep(terrain, state, ref forward, ref right, vertical, query, out status, out var swims) is var stroke && swims)
            return stroke;
        return ReferenceWalking.TryPlanMovement(terrain, state, forward, right, out status,
            volumeAurora?.WalkingPolicy ?? VolumeWalkingPolicy.None, query);
    }

    private async Task<PlanetWalkState> PublishLandingAsync(VolumeStreamingCoordinator terrain, PlanetWalkState player,
        ProceduralLanding landing, CancellationToken token)
    {
        var begin = await BeginAsync(token).ConfigureAwait(false);
        terrain.BeginTick(begin);
        var state = ReadInventory() ?? throw new InvalidOperationException("The inventory root is unavailable on landing.");
        var draft = PlanWalkingStep(terrain, player, 0, 0, out var status);
        if (draft is null)
            throw new InvalidOperationException($"Ground return could not be admitted ({status}).");
        var candidates = await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false);
        if (!Connected)
            state = state with { Landing = landing };
        var prepared = terrain.TryPrepareMovement(draft, candidates, [], state)
            ?? throw new InvalidOperationException("Landing state could not be prepared.");
        if (Finish(candidates, prepared).Status != BarrierStatus.Committed)
            throw new InvalidOperationException("Landing state did not commit.");
        Drain(terrain);
        return draft.Result.State;
    }

    private string ConfirmRestoredLanding(VolumeStreamingCoordinator terrain, ProceduralLanding landed)
    {
        using var lease = terrain.TryRead();
        if (lease is null || lease.Info != _published || lease.Info.TerrainRevision != landed.Revision ||
            lease.EditLineage != Descriptor || !HasFineLandingCoverage(landed.Foot))
            throw new InvalidDataException("The saved touchdown lacks its committed terrain revision.");
        // The checkpoint records a grounded craft. Only the local contact needs rebuilding on Continue.
        var up = Unit(landed.Foot);
        var start = Add(landed.Foot, Scale(up, 2));
        var end = Add(landed.Foot, Scale(up, -1.5));
        var contact = SweepGear(lease, start, end);
        if (contact.Status != VolumeQueryStatus.Contact || Dot(contact.Normal, up) < 0.87 ||
            Length(Subtract(Add(start, Scale(Subtract(end, start), contact.Fraction)), landed.Foot)) > 0.08)
            throw new InvalidDataException("The saved touchdown could not be revalidated against rebuilt collision.");
        var bytes = new byte[lease.EditOverlayBytes];
        if (!lease.TryWriteEditOverlay(bytes, out var written) || written != bytes.Length ||
            slot?.Resume is not { } checkpoint || !bytes.AsSpan().SequenceEqual(checkpoint.Overlay))
            throw new InvalidDataException("The saved touchdown overlay differs from the rebuilt terrain.");
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    private TakeoffStatus CheckLaunchSurface(VolumeStreamingCoordinator terrain, PlanetVector foot)
    {
        if (terrain.Statistics.Stopped)
            return TakeoffStatus.TerrainClosed;
        using var lease = terrain.TryRead();
        return lease is null || lease.Info != _published || lease.Info.View != terrain.View
            ? TakeoffStatus.TerrainPending : LaunchSurface.Check(lease, Descriptor, foot);
    }

    // The exact ground costs about ten microseconds, and a world can have 65,536 edited cells. Neighbors share one look:
    // the ground falls by less than this many metres for each metre to the side. The walls of high mountains fall by up to 10.
    private double SteepestGround => reference?.HasHighMountains == true ? 16 : 4;

    private bool IsAboveClearance(PlanetVector vertex, ref PlanetVector known, ref double floor)
    {
        var height = Length(vertex) - Descriptor.RadiusMeters - LandingFootprint.OuterHeight + 8;
        if (height <= floor - SteepestGround * Length(Subtract(vertex, known)))
            return false;
        (known, floor) = (vertex, FlightFloor(vertex));
        return height > floor;
    }

    private bool TryFlightPad(VolumeStreamingCoordinator terrain, PlanetVector anchor, out PlanetVector pad,
        out string digest, out string blocked) => TryFlightPad(terrain, anchor, out pad, out digest, out blocked, out _);

    private bool TryFlightPad(VolumeStreamingCoordinator terrain, PlanetVector anchor, out PlanetVector pad,
        out string digest, out string blocked, out TakeoffStatus status)
    {
        status = terrain.Statistics.Stopped ? TakeoffStatus.TerrainClosed : TakeoffStatus.TerrainPending;
        pad = default;
        digest = "";
        blocked = "terrain is not presented";
        using var lease = terrain.TryRead();
        if (lease is null || lease.Info != _published || lease.EditLineage != Descriptor)
            return false;
        var overlayBytes = new byte[lease.EditOverlayBytes];
        if (!lease.TryWriteEditOverlay(overlayBytes, out var written) || written != overlayBytes.Length)
            return false;
        digest = Convert.ToHexStringLower(SHA256.HashData(overlayBytes));
        blocked = "terrain edits exceed the flight clearance envelope";
        status = TakeoffStatus.TerrainRaisedTooHigh;
        // The ground never counts below the reference radius, so everything up to here is clear without a look at it.
        var limit = Descriptor.RadiusMeters + LandingFootprint.OuterHeight - 8;
        var (known, floor) = (default(PlanetVector), double.NegativeInfinity);
        for (var offset = 8; offset < overlayBytes.Length; offset += 32)
        {
            var row = overlayBytes.AsSpan(offset, 24);
            var vertex = new PlanetVector(BinaryPrimitives.ReadInt64LittleEndian(row),
                BinaryPrimitives.ReadInt64LittleEndian(row[8..]), BinaryPrimitives.ReadInt64LittleEndian(row[16..]));
            if (Length(vertex) > limit && IsAboveClearance(vertex, ref known, ref floor))
                return false;
        }

        var outer = Scale(Unit(anchor), FlightBoundary(anchor) + 1);
        status = TakeoffStatus.NoLevelGround;
        if (!LandingFootprint.TryFindPad(lease, anchor, outer, out pad, out blocked))
            return false;
        blocked = "the landing footprint is under water";
        status = TakeoffStatus.InWater;
        if (cave is null && Length(pad) < Descriptor.RadiusMeters + planet.WaterLevel(pad) + .3)
            return false;
        blocked = "landing footprint lacks full collision detail";
        status = TakeoffStatus.TerrainPending;
        if (!HasFineLandingCoverage(pad))
            return false;
        blocked = "a constructed block intersects the landing footprint or flight corridor";
        status = TakeoffStatus.ConstructionInTheWay;
        if (!ConstructionGearClear(pad, outer))
            return false;
        var clear = LandingFootprint.SweepCorridor(lease, anchor, pad, outer);
        blocked = $"takeoff corridor {clear.Status}";
        status = clear.Status == VolumeQueryStatus.Clear ? TakeoffStatus.Ready : TakeoffStatus.CorridorObstructed;
        return clear.Status == VolumeQueryStatus.Clear;
    }

    private bool HasFineLandingCoverage(PlanetVector pad) =>
        _selection is { } selection && LandingFootprint.HasFineCoverage(Descriptor, selection, pad);

    private PlanetFlightState ResolveTouchdown(VolumeStreamingCoordinator terrain, PlanetFlightState previous,
        PlanetFlightState next, PlanetVector pad, ulong revision)
    {
        using var lease = terrain.TryRead();
        if (lease is null || lease.Info != _published || lease.Info.TerrainRevision != revision)
            throw new InvalidOperationException("Descent held for missing landing coverage.");
        if (!ConstructionGearClear(previous.Position, next.Position))
            throw new InvalidOperationException("Descent held by a constructed block.");
        var result = SweepGear(lease, previous.Position, next.Position);
        if (result.Status == VolumeQueryStatus.Clear)
            return next;
        var up = Unit(pad);
        var radial = Dot(next.Velocity, up);
        var lateral = Length(Subtract(next.Velocity, Scale(up, radial)));
        if (result.Status != VolumeQueryStatus.Contact || radial is < -1 or > 0 || lateral > 0.5 || Dot(result.Normal, up) < 0.87)
            throw new InvalidOperationException($"Landing step held ({result.Status}, sink {radial:F2} m/s).");
        var contact = Add(previous.Position, Scale(Subtract(next.Position, previous.Position), result.Fraction));
        if (Length(Subtract(contact, pad)) > 0.08)
            throw new InvalidOperationException("Touchdown missed the verified landing footprint.");
        return next with { Position = contact, Velocity = default, Grounded = true };
    }

    private static VolumeSweepResult SweepGear(VolumeStreamingLease lease, PlanetVector start, PlanetVector end) =>
        LandingFootprint.SweepGear(lease, start, end);

    private bool ConstructionGearClear(PlanetVector start, PlanetVector end)
    {
        ObserveOutposts(end);
        if (Obstacles(ReadInventory()?.Construction) is not { } obstacles)
            return true;
        var up = Unit(start);
        return obstacles.Sweep(LandingFootprint.GearBody(start, up), LandingFootprint.GearBody(end, up)).Status == VolumeQueryStatus.Clear;
    }

    private VolumeCamera FlightCamera(VolumeViewIdentity view, PlanetVector position, PlanetVector heading, ulong tick,
        double fraction = 0)
    {
        var actualClock = (Tick: tick, Fraction: fraction);
        var visualClock = FlightPresentationClock(actualClock, _previewTime);
        if (!ReferenceSky.Enabled && !RenderSkyEnabled)
        {
            var legacyUp = Vector3.Normalize(ProceduralGlobe.Float(position));
            var legacyForward = Vector3.Normalize(-legacyUp + ProceduralGlobe.Float(heading) * 0.35f);
            var legacyEye = FlightEye(position);
            return ApplyAtmosphere(new(view, legacyEye, legacyForward, legacyUp, 0.95f,
                0.08f, FlightViewFarPlane, Vector4.One, Sky), Atmosphere(legacyEye, visualClock.Tick, visualClock.Fraction));
        }
        var (forward, up) = ProceduralGlobe.ViewBasis(position, heading);
        var eye = FlightEye(position);
        var weather = Atmosphere(eye, visualClock.Tick, visualClock.Fraction);
        var camera = ApplySky(ApplyAtmosphere(new(view, eye, forward, up, ProceduralGlobe.FieldOfView,
            0.08f, FlightViewFarPlane, Vector4.One, Sky), weather), visualClock.Tick, visualClock.Fraction, weather, actualClock);
        return camera with { Water = VisibleWater(camera, actualClock) };
    }

    private async Task<SkyPixels[]> CaptureFlightSkyAsync(D3D12Renderer renderer, VolumeViewIdentity view,
        PlanetVector position, PlanetVector heading, ulong tick, bool far, CancellationToken token)
    {
        var camera = FlightCamera(view, position, heading, tick);
        var visualClock = FlightPresentationClock((tick, 0), _previewTime);
        var sky = camera.Sky ?? throw new InvalidOperationException("Missing sky for pixel fixture.");
        using var captureWindow = new SkyPixels.CaptureWindow();
        var radial = Vector3.Normalize(sky.EyeMeters);
        var tangent = Vector3.Normalize(Vector3.Cross(radial, Vector3.UnitZ));
        // Keep the accepted eye fixed. Controlled lighting separates stars and the solar disk from the horizon.
        var solar = Vector3.Normalize(radial + 0.18f * tangent);
        var views = new[]
        {
            camera with { Forward = tangent, Up = radial, Sky = sky with { Forward = tangent, Up = radial } },
            camera with { Forward = radial, Up = tangent, Sky = sky with
                { Forward = radial, Up = tangent, SunDirection = solar } },
            camera with { Forward = radial, Up = tangent, Sky = sky with
                { Forward = radial, Up = tangent, SunDirection = -radial, SunRadiance = 0 } },
        };
        // Controlled suns replace the derived lighting as well as the celestial gain.
        for (var index = 1; index < views.Length; index++)
            views[index] = views[index] with { Sky = PrepareFlightCaptureSky(views[index].Sky!.Value,
                camera.Position, Descriptor.Seed, visualClock, (tick, 0), _opticalWeather, volumeAurora, _testFog, orbitDemo) };
        var captures = new SkyPixels[views.Length];
        for (var index = 0; index < views.Length; index++)
        {
            var hostFrameBegin = FullFrameReceipts.Begin();
            var sequence = ++_sequence;
            var sample = views[index];
            RequireFrame(far ? SubmitOrbitalFrame(renderer, new RenderFrame(sequence, sample.ClearColor) { Sky = sample.Sky }, hostFrameBegin) :
                renderer.TrySubmitVolumeCamera(_published.Generation, sequence, sample));
            await WaitAsync(renderer, () => renderer.Read().LastPresentedSequence >= sequence, token).ConfigureAwait(false);
            await Task.Delay(100, token).ConfigureAwait(false);
            var surface = renderer.Read();
            captureWindow.RequireUnobstructed(surface.AppliedWidth, surface.AppliedHeight, upperTwoThirds: index == 0);
            captures[index] = SkyPixels.Capture(surface.AppliedWidth, surface.AppliedHeight,
                clientSurface: true, upperTwoThirds: index == 0);
        }
        return captures;
    }

    internal static (ulong Tick, double Fraction) FlightPresentationClock(
        (ulong Tick, double Fraction) actual, ulong? preview) => preview is { } tick ? (tick, 0) : actual;

    // Only the controlled capture views rebuild these existing game-owned recipes.
    // The final sun is already set; actual weather time remains separate from presentation.
    internal static RenderSky PrepareFlightCaptureSky(RenderSky sky, PlanetVector eye, ulong seed,
        (ulong Tick, double Fraction) visualClock, (ulong Tick, double Fraction) actualClock,
        ReferenceWeather? weather, VolumeAuroraOptions? options, bool? fogOverride, bool orbitDemo = false)
    {
        var candidate = sky with { Clouds = null, CloudLayers = null, CloudLighting = null, GroundFog = null };
        if (sky.Celestial.HasValue)
            candidate = candidate with { Celestial = ReferenceNightSky.CreateVisible(candidate,
                visualClock.Tick, visualClock.Fraction, orbitDemo) };
        if (weather is null || options is null) return candidate;
        if (options.PreviewClouds &&
            VolumeCloudProfile.TryNormalizePresentationClock(actualClock.Tick, actualClock.Fraction,
                out var cloudTick, out var cloudFraction) &&
            double.IsFinite(eye.X) && double.IsFinite(eye.Y) && double.IsFinite(eye.Z) &&
            Math.Abs(eye.X) <= 2d * sky.PlanetRadiusMeters && Math.Abs(eye.Y) <= 2d * sky.PlanetRadiusMeters &&
            Math.Abs(eye.Z) <= 2d * sky.PlanetRadiusMeters && (eye.X != 0 || eye.Y != 0 || eye.Z != 0) &&
            VolumeCloudProfile.TryApply(candidate, seed, cloudTick, cloudFraction,
                (float)ReferenceCloudWeather.EvaluateCloudiness(weather, eye, cloudTick, cloudFraction), weather.EvaluateCloudBiome(eye),
                options, out var clouds))
            candidate = clouds;
        if (options.PreviewGroundFog && VolumeGroundFogProfile.TryApply(candidate, eye,
                actualClock.Tick, actualClock.Fraction, weather, out var fog, fogOverride, orbitDemo))
            candidate = fog;
        return candidate;
    }

    private void VerifyFlightSky(SkyPixels[] before, SkyPixels[] after, string transition)
    {
        SkyPixels.Verify(before[0], after[0], Descriptor.Seed, transition, "horizon");
        SkyPixels.Verify(before[1], after[1], Descriptor.Seed, transition, "sun");
        SkyPixels.Verify(before[2], after[2], Descriptor.Seed, transition, "stars");
    }

    private static void FlightTrace(string phase, ProceduralFlight flight, ulong revision, string digest)
    {
        var p = flight.State.Position;
        var v = flight.State.Velocity;
        Console.WriteLine(FormattableString.Invariant(
            $"WP11 FLIGHT {phase} tick={flight.Tick} revision={revision} overlay={digest} p={p.X:R},{p.Y:R},{p.Z:R} v={v.X:R},{v.Y:R},{v.Z:R} drift={flight.OrbitDrift:R}"));
    }
}
