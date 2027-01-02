using System.Globalization;
using Groundwork.Core;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;
using static WorldsYetUnseen.Client.LocalEditReusePreviewProof;

namespace WorldsYetUnseen.Client;

internal static partial class GameHost
{
    internal static void VerifyFlightRecording()
    {
        var root = Path.Combine(Path.GetTempPath(), $"wyu-flight-recording-{Guid.NewGuid():N}");
        try
        {
            Check(FlightRecorder.Parse(["--flight-recording", "noon", "relative"]) is null &&
                FlightRecorder.Parse(["--flight-recording", "unknown", root]) is null &&
                FlightRecorder.Parse(["--flight-recording", "noon", Path.GetTempPath()]) is null, "A wrong recording command was accepted.");
            foreach (var route in FlightRecorder.Routes)
                RunEditProofWorld(async world => { await VolumeExploration.VerifyRecordedRouteAsync(world, route, Path.Combine(root, route.Name)).ConfigureAwait(false); return true; });
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
        Console.WriteLine($"PASS: {FlightRecorder.Routes.Length} recorded routes start on a landing pad, cross the night side, touch down on real ground and write every step. No renderer.");
    }
}

internal sealed partial class VolumeExploration
{
    /// <summary>Flies a route with the frame steps of the game and records made-up pictures.</summary>
    internal static async Task VerifyRecordedRouteAsync(WorldSafetyPorts world, SceneView route, string directory)
    {
        var planet = new ReferencePlanet(new Guid("9b0b8cfe-00e1-42e7-b651-709edf108998"), route.Seed,
            route.World == VolumeWorldSlot.WorldProfile.SummitSea ? ReferenceWorld.SummitSea : ReferenceWorld.FarHorizon);
        using var exploration = new VolumeExploration(world, planet, null!, null, null, null, null);
        using var terrain = exploration.CreateTerrain(restore: false);
        // The game starts at the first place whose ground is level, which is not always the first candidate.
        var foot = planet.PredictSpawn()!.Value;
        var state = new PlanetWalkState(foot, route.Landing is { } course ? LevelHeading(course, Unit(foot)) : planet.StartHeading(foot), default);
        var center = LandingFootprint.CoverageCenter(planet.Descriptor, foot, exploration.FlightFloor(foot));
        await exploration.PublishScanTerrainAsync(terrain, center, default, supportCells: LandingFootprint.SupportCells).ConfigureAwait(false);
        exploration._selection = exploration.SelectTerrain(center, East, supportCells: LandingFootprint.SupportCells);
        Check(planet.TryConfirmSpawn(terrain, foot, out var site), $"Route {route.Name} starts at a place that the game refuses.");
        state = state with { Position = site.Foot };
        var (pad, blocked) = (default(PlanetVector), "");
        var anchor = LandingFootprint.Anchors(state).FirstOrDefault(anchor => exploration.TryFlightPad(terrain, anchor, out pad, out _, out blocked));
        Check(anchor != default,
            $"Route {route.Name} cannot take off: {blocked}.");
        // As in the game, no step was taken before the flight. Only a recording may start like this.
        Check(!exploration.HasFlightPlayer, $"Route {route.Name} starts with a player, so the next check is empty.");

        var flight = new ProceduralFlight(planet.Descriptor.RadiusMeters, pad, state.Heading, planet.OrbitMeters, route.Landing);
        var (far, usedFar, lowestSun, cloudStep) = (false, false, 1f, 0d);
        var weather = new ReferenceWeather(planet);
        var cirrus = Cirrus();
        float Sun() => (float)Dot(Unit(flight.State.Position), ToPlanet(ReferenceWeather.SunDirection(route.Tick + (ulong)flight.Tick)));
        var takeoffSun = Sun();
        var picture = new SkyPixels(16, 12, [.. Enumerable.Range(0, 16 * 12 * 4).Select(static index => (byte)(index / 4 / 64 * 100))]);
        using (var recorder = FlightRecorder.Parse(["--flight-recording", route.Name, directory])!.Recorder!)
        {
            exploration._sceneView = route with { Recorder = recorder };
            Check(exploration.HasFlightPlayer, $"Route {route.Name} is refused before the first step.");
            while (flight.Phase != ProceduralFlightPhase.Landed)
            {
                for (var step = 0; step < 12 && flight.Phase != ProceduralFlightPhase.Landed; step++)
                {
                    var next = flight.Propose();
                    flight.Accept(flight.Phase == ProceduralFlightPhase.FinalApproach
                        ? exploration.ResolveTouchdown(terrain, flight.State, next, pad, exploration._published.TerrainRevision) : next);
                    if (far != Length(flight.State.Position) > exploration.FlightBoundary(flight.State.Position) && far == usedFar)
                    {
                        recorder.Add(flight.Tick, flight.Phase, far, flight.Height, 1, picture);
                        recorder.Change(far ? "to-ground" : "to-orbit");
                        (far, usedFar) = (!far, true);
                        if (!far && route.Landing is { } place)
                        {
                            // The ground of the other place replaces that of the start, as in the game.
                            center = LandingFootprint.CoverageCenter(planet.Descriptor, place, exploration.FlightFloor(place));
                            exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults, default).ConfigureAwait(false));
                            await exploration.PublishScanTerrainAsync(terrain, center, default, supportCells: LandingFootprint.SupportCells).ConfigureAwait(false);
                            exploration._selection = exploration.SelectTerrain(center, East, supportCells: LandingFootprint.SupportCells);
                            Check(exploration.TryFlightPad(terrain, place, out pad, out _, out blocked), $"Route {route.Name} cannot land: {blocked}.");
                            Check(Length(Subtract(pad, place)) < ArrivalTolerance, $"The pad of route {route.Name} lies {Length(Subtract(pad, place)):F2} m away.");
                        }
                        break;
                    }
                }
                lowestSun = Math.Min(lowestSun, Sun());
                var shown = Cirrus();
                cloudStep = Math.Max(cloudStep, Math.Abs(shown - cirrus));
                cirrus = shown;
                recorder.Add(flight.Tick, flight.Phase, far, flight.Height, 1.5, picture);
            }
            recorder.Complete(flight.Tick);
        }
        Check(lowestSun < -.5f, $"Route {route.Name} misses the night side ({lowestSun}).");
        Check(route.Landing is not null ? takeoffSun > .2f && Sun() > .2f :
            route.Name == "noon" ? takeoffSun > .9f : takeoffSun is > 0 and < .3f && Sun() > .1f, $"Route {route.Name} starts or ends in another light.");
        var distance = Math.Acos(Math.Clamp(Dot(Unit(anchor), Unit(flight.State.Position)), -1, 1)) * planet.Descriptor.RadiusMeters;
        Check(flight.CompletedOrbit && flight.State.Grounded && (route.Landing is null ? distance < .1 : distance > 5_000),
            $"Route {route.Name} lands {distance:F1} m from its pad.");
        // The pattern of the clouds depends on the share of cirrus. A large step would show other clouds in the next picture.
        Check(cloudStep < .006, $"The clouds of route {route.Name} change by {cloudStep:F4} in one picture.");
        if (route.Landing is null)
        {
            exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults, default).ConfigureAwait(false));
            var landed = await exploration.PublishLandingAsync(terrain, state, new(flight.State.Position, exploration._published.TerrainRevision, flight.Tick), default).ConfigureAwait(false);
            Check(exploration._ports.Committed.Read().Root is VolumeWorldRoot { Player: { } player } && player == landed,
                $"Route {route.Name} does not store its landing.");
        }

        var lines = File.ReadAllLines(Path.Combine(directory, FlightRecorder.FramesFile));
        Check(lines[0] == FlightRecorder.Header && lines.All(static line => line.Count(static letter => letter == ',') == 15), "The frames have another layout.");
        Check(lines.Count(static line => line.Contains(",to-", StringComparison.Ordinal)) == 2 &&
            lines[1].EndsWith(",0.000,0.000,0.000,100.000,100.000,100.000,200.000,200.000,200.000", StringComparison.Ordinal), "The frames miss a change or a color.");
        foreach (var file in new[] { "to-orbit-before.bmp", "to-orbit-after.bmp", "to-ground-before.bmp", "to-ground-after.bmp", FlightRecorder.SummaryFile })
            Check(File.Exists(Path.Combine(directory, file)), $"The recording misses {file}.");
        Check(new FileInfo(Directory.EnumerateFiles(directory, "tick-*.bmp").First()).Length == 54 + 4 * 3 * 4, "A small picture has another size.");
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Route {route.Name}: {lines.Length - 1} frames, {flight.Tick} steps, sun {takeoffSun:F2} at takeoff, {lowestSun:F2} at its lowest, {Sun():F2} at landing, {distance:F0} m from the pad, clouds {cloudStep:F5} a picture."));

        float Cirrus()
        {
            var (eye, tick) = (flight.State.Position, route.Tick + (ulong)flight.Tick);
            Check(ReferenceCloudWeather.TryEvaluate(planet.Descriptor.Seed, (float)planet.Descriptor.RadiusMeters, tick, 0,
                flight.Weather.Cloudiness(weather, eye, tick, 0), flight.Weather.Biome(weather, eye), out var clouds), "The flight has no clouds.");
            return clouds.Cirrus.Weight;
        }

        static PlanetVector ToPlanet(System.Numerics.Vector3 value) => new(value.X, value.Y, value.Z);
    }
}
