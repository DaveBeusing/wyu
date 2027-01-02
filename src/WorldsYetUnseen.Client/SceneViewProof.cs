using System.Numerics;
using Groundwork.Rendering;
using Groundwork.Rendering.Optics;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

/// <summary>Checks without a GPU that every scene view shows the weather, light and aurora its text promises.</summary>
internal static class SceneViewProof
{
    internal static void Run()
    {
        Require(SceneView.All.Select(view => view.Name).Distinct(StringComparer.Ordinal).Count() == SceneView.All.Length, "View names repeat.");
        Require(SceneView.Find("unknown") is null && SceneView.Usage.Contains("banner", StringComparison.Ordinal), "Unknown names need the list.");
        foreach (var view in SceneView.All)
        {
            if (view.World == VolumeWorldSlot.WorldProfile.Cave)
            {
                Require(view is { Seed: CavePlanet.Seed, ClockStands: true, Options: [], Spot: null }, $"{view.Name} asks for effects that caves do not have.");
                continue;
            }
            var options = VolumeAuroraOptions.Parse(view.Arguments[1..]);
            options.RequireHostMode(true);
            Require(options.ContinueSlot is null && !options.PreviewNight && !options.SkyView, $"{view.Name} changes its own clock or camera.");
            Require(float.Abs(view.Yaw) <= MathF.PI && float.Abs(view.Pitch) < 1.5f, $"{view.Name} has an invalid camera.");
        }

        var dawn = Sample("valley-dawn").GroundFog!.Value.Density;
        Require(dawn >= .85f && Sample("valley-noon").GroundFog!.Value.Density <= .5f && Sample("dry-dawn").GroundFog!.Value.Density <= .25f,
            "The mist views lost their contrast.");
        // Weights are ordered cumulus, stratus, cirrus, cumulonimbus.
        Require(Sample("clouds-fair").Clouds!.Value.FormationWeights!.Value.X > .75f &&
            Sample("clouds-overcast").Clouds!.Value.FormationWeights!.Value.Y > .75f &&
            Sample("clouds-storm").Clouds!.Value.FormationWeights!.Value.W > .75f, "A cloud view shows another formation.");

        var (valley, ridges) = (SceneView.Find("open-valley")!, SceneView.Find("ridge-layers")!);
        Require(valley.Seed == ridges.Seed && valley.Tick == ridges.Tick && valley.Options.SequenceEqual(ridges.Options) &&
            VolumeAuroraOptions.Parse(valley.Arguments[1..]).PreviewDistantTerrain, "The ridge views must share one world, time and distant terrain.");
        foreach (var name in new[] { "open-valley", "valley-morning" })
        {
            var (plain, shadowed) = (SceneView.Find(name)!, SceneView.Find(name + "-shadows")!);
            Require(shadowed with { Name = plain.Name, Shows = plain.Shows, Options = plain.Options } == plain &&
                VolumeAuroraOptions.Parse(shadowed.Arguments[1..]) == VolumeAuroraOptions.Parse(plain.Arguments[1..]) with { PreviewPropShadows = true },
                $"The shadow view may differ from {name} only by the shadows.");
        }
        Require(Elevation(Sample("valley-morning")) is > .35f and < .55f && Sample("valley-morning").GroundFog!.Value.Density <= .3f,
            "The shadows need a higher sun and little mist.");
        foreach (var name in new[] { "open-valley", "ridge-layers" })
            Require(Elevation(Sample(name)) is > .1f and < .3f && Sample(name).GroundFog!.Value.Density <= .3f,
                $"{name} needs a low sun and little mist over the valley: {Sample(name).GroundFog!.Value.Density}.");

        var (fair, rain, storm) = (Layers("layers-fair"), Layers("layers-rain"), Layers("layers-storm"));
        Require(fair.Low is { Coverage: > .1f and < .5f, Convection: > .75f } && fair.High.Coverage > .1f, $"No fair weather: {fair}.");
        Require(rain.Low is { Coverage: 1, OpticalDepth: > 20 }, $"No closed rain deck: {rain}.");
        Require(storm.Low is { Anvil: > .75f, ThicknessMeters: > 45 }, $"No thunderstorm: {storm}.");

        var (shower, downpour) = (HeaviestRain("rain-shower"), HeaviestRain("rain-storm"));
        Require(shower is > .5f and < .75f && downpour > .9f, $"The rain views show another rain: {shower} and {downpour}.");

        Require(SameCamera("valley-dawn", "valley-noon") && SameCamera("sky-noon", "sky-dusk") && SameCamera("sky-noon", "sky-night"),
            "Views that compare times must share seed, camera and options.");
        var (noon, dusk, night) = (Sample("sky-noon"), Sample("sky-dusk"), Sample("sky-night"));
        Require(Elevation(noon) > .9f && Elevation(dusk) is > -.2f and < -.1f && Elevation(night) < -.9f, "The sky views have the wrong sun.");
        Require(noon.Celestial!.Value.StarRadiance == 0 && dusk.Celestial!.Value.StarRadiance is > 0 and < .5f &&
            night.Celestial!.Value.StarRadiance == 1, "Stars must appear from noon through dusk to night.");
        Require(noon.Aurora!.Value.Activity == 0 && night.Aurora!.Value.Activity == 0, "Aurora covers the star comparison.");

        var clear = Sample("aurora-warning");
        var overcast = Sample("aurora-warning-overcast");
        Require(Phase("aurora-warning") == AuroraVisualPhase.FirstWarningNight && Phase("aurora-warning-overcast") == AuroraVisualPhase.FirstWarningNight &&
            clear.Aurora!.Value.Activity > .3f && clear.Aurora!.Value.Activity == overcast.Aurora!.Value.Activity,
            "Clouds must not weaken the scheduled warning itself.");
        Require(clear.Clouds!.Value.Coverage < .05f && overcast.Clouds!.Value.Coverage > .5f, "The warning views need a clear and a covered sky.");
        FixedViews();
        Console.WriteLine($"PASS: {SceneView.All.Length} repeatable scene views, their options, weather, light and aurora phase.");
    }

    private static void FixedViews()
    {
        Require(SceneView.Fixed.Select(view => view.Name).SequenceEqual(["cave-mouth", "gorge", "forest-floor", "lake", "coast", "snow-night", "base-night",
            "orbit", "orbit-horizon"]), "The list of fixed viewpoints changed. Later image checks compare them by name.");
        foreach (var name in new[] { "gorge", "forest-floor", "lake", "coast", "base-night" })
            Require(VolumeCloudProfile.ValidSky(Sample(name)) && Layers(name).Low.Coverage < .6f, $"{name} lost its fair weather.");
        Require(Elevation(Sample("lake")) is > .15f and < .3f && Elevation(Sample("forest-floor")) > .8f &&
            Elevation(Sample("base-night")) < -.3f && Elevation(Sample("snow-night")) < -.3f, "A fixed viewpoint has the wrong sun.");
        Require(VolumeAuroraOptions.Parse(SceneView.Find("snow-night")!.Arguments[1..]).PreviewRain, "It must snow at the snowy viewpoint.");

        var forest = SceneView.Find("forest-floor")!;
        var planet = Planet(forest);
        var foot = forest.Starts(planet).Single();
        var heading = forest.StartHeading(planet, foot);
        var props = new ReferenceProps(planet);
        var (trunks, rocks, farTrees, farRocks) = (0, 0, 0, 0);
        foreach (var (plant, place) in props.FindGenerated(foot, 30))
        {
            var offset = FlightVector.Subtract(place, foot);
            var distance = FlightVector.Length(offset);
            Require(distance > 1 || !ReferencePlants.IsTree(plant) && plant != ReferencePlant.Boulder, "The forest viewpoint stands in a trunk or a rock.");
            if (FlightVector.Dot(offset, heading) < .7 * distance)
                continue;
            var (tree, rock) = (ReferencePlants.IsTree(plant) ? 1 : 0, plant == ReferencePlant.Boulder ? 1 : 0);
            if (distance < 3) (trunks, rocks) = (trunks + tree, rocks + rock);
            if (distance > 20) (farTrees, farRocks) = (farTrees + tree, farRocks + rock);
        }
        Require(trunks > 0 && rocks > 0 && farTrees >= 8 && farRocks > 0,
            $"The forest viewpoint shows {trunks} trunks and {rocks} rocks within 3 m, {farTrees} and {farRocks} beyond 20 m.");

        var (orbit, horizon) = (SceneView.Find("orbit")!, SceneView.Find("orbit-horizon")!);
        Require(orbit.Tick == horizon.Tick && orbit.Orbit is { } held && horizon.Orbit is { } slanted && held.FlightTick == slanted.FlightTick,
            "Both orbit views must hold the same craft.");
        planet = Planet(orbit);
        var pad = orbit.Starts(planet).First();
        var flight = new ProceduralFlight(planet.Descriptor.RadiusMeters, pad, orbit.StartHeading(planet, pad), planet.OrbitMeters);
        while (flight.Tick < orbit.Orbit!.Value.FlightTick)
            flight.Accept(flight.Propose());
        var up = Vector3.Normalize(ProceduralGlobe.Float(flight.State.Position));
        var sun = Vector3.Dot(up, ReferenceWeather.SunDirection(orbit.Tick + (ulong)flight.Tick));
        // The horizon lies below the level line by this angle, and must be inside half of the vertical view.
        var dip = Math.Acos(planet.Descriptor.RadiusMeters / FlightVector.Length(flight.State.Position));
        var (below, above) = (Math.Atan(1 / orbit.Orbit.Value.Tilt) - dip, Math.Atan(1 / horizon.Orbit!.Value.Tilt) - dip);
        Require(flight.Phase == ProceduralFlightPhase.Orbit && sun > .3f, $"The held craft is in {flight.Phase} with the sun at {sun}.");
        Require(below is > .2 and < ProceduralGlobe.FieldOfView / 2 && Math.Abs(above) < .1, $"The horizon is {below:F2} and {above:F2} away from the middle of the orbit views.");
    }

    private static ReferencePlanet Planet(SceneView view) => new(new Guid("9d4db206-c923-47d3-b9e3-1c341c244f02"), view.Seed,
        view.World == VolumeWorldSlot.WorldProfile.SummitSea ? ReferenceWorld.SummitSea : ReferenceWorld.FarHorizon);

    private static RenderSky Sample(string name)
    {
        var view = SceneView.Find(name)!;
        var options = VolumeAuroraOptions.Parse(view.Arguments[1..]);
        var (weather, eye) = Start(view);
        var sky = ReferenceSky.Create(eye, Vector3.UnitX, Vector3.UnitY, 1, view.Seed, view.Tick, 0, 0) with { Celestial = null };
        sky = VolumeAuroraProfile.Apply(VolumeAuroraProfile.SelectBackground(sky, view.Tick, 0), view.Seed, view.Tick, 0, options);
        return VolumeExploration.PrepareFlightCaptureSky(sky, eye, view.Seed, (view.Tick, 0), (view.Tick, 0), weather, options, null);
    }

    private static (ReferenceWeather Weather, PlanetVector Eye) Start(SceneView view)
    {
        var planet = Planet(view);
        var foot = view.Starts(planet).First();
        return (new(planet), new(foot.X, foot.Y + 1.65, foot.Z));
    }

    private static CloudLayers Layers(string name)
    {
        var sky = Sample(name);
        Require(VolumeCloudProfile.ValidSky(sky) && sky.Clouds is null && sky.CloudLighting is not null &&
            sky.Optical is { VolumeSky: true, VolumeForeground: true, ClearDepthIsSky: true }, $"{name} does not ask for foreground cloud layers.");
        return sky.CloudLayers!.Value;
    }

    /// <summary>The strongest rain in the first 20 seconds of a view that already starts in the rain.</summary>
    private static float HeaviestRain(string name)
    {
        var view = SceneView.Find(name)!;
        Require(VolumeAuroraOptions.Parse(view.Arguments[1..]).PreviewRain, $"{name} asks for no rain.");
        var (weather, eye) = Start(view);
        var descriptor = new ReferencePlanet(Guid.NewGuid(), view.Seed).Descriptor;
        var strengths = Enumerable.Range(0, 80).Select(quarter => ReferenceRain.Strength(weather, descriptor, eye, view.Tick + (ulong)quarter * 15, 0)).ToArray();
        Require(strengths[0] > .25f, $"{name} starts dry ({strengths[0]}).");
        return strengths.Max();
    }

    private static AuroraVisualPhase Phase(string name)
    {
        var view = SceneView.Find(name)!;
        return AuroraSchedule.Evaluate(view.Seed, view.Tick, 0, -1).Phase;
    }

    private static bool SameCamera(string first, string second)
    {
        var (a, b) = (SceneView.Find(first)!, SceneView.Find(second)!);
        return a.Seed == b.Seed && a.Yaw == b.Yaw && a.Pitch == b.Pitch && a.Options.SequenceEqual(b.Options);
    }

    private static float Elevation(RenderSky sky) => Vector3.Dot(Vector3.Normalize(sky.EyeMeters), sky.SunDirection);

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}

internal sealed partial class ReferenceProps
{
    /// <summary>Plants and rocks that the generated ground places around a point, without a published mesh.</summary>
    internal IEnumerable<(ReferencePlant Plant, PlanetVector Foot)> FindGenerated(PlanetVector center, double meters)
    {
        foreach (var key in Coverage(center))
            for (uint ordinal = 0; ordinal < Candidates; ordinal++)
            {
                if (!TryCandidate(key, ordinal, out var hash, out var surface))
                    continue;
                var up = FlightVector.Unit(surface);
                var elevation = ExpectedElevation(surface);
                var foot = FlightVector.Scale(up, planet.Descriptor.RadiusMeters + elevation);
                if (FlightVector.Length(FlightVector.Subtract(foot, center)) > meters)
                    continue;
                var plant = ReferencePlants.Choose(planet.Climate!.Evaluate(foot), _groves, up, elevation - planet.Climate.WaterLevel(up), ordinal, hash, out _);
                if (plant != ReferencePlant.None)
                    yield return (plant, foot);
            }
    }
}
