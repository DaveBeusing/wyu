using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

/// <summary>A repeatable start: seed, start place, clock, camera and preview options. Each start creates a fresh
/// test world in its own save root, so earlier walks, edits and saves cannot change the view.</summary>
internal sealed record SceneView(string Name, string Shows, ulong Seed, ulong Tick, float Yaw, float Pitch, params string[] Options)
{
    private SceneView(string name, string shows, ReferenceViewpoint place, params string[] options)
        : this(name, shows, place.Seed, place.Tick, place.Yaw, place.Pitch, options) => Place = (place.X, place.Z);

    private SceneView(string name, string shows, SummitSeaViewpoint spot, params string[] options)
        : this(name, shows, ReferenceViewpoints.SummitSeaSeed, spot.Tick, 0, spot.Pitch, options) =>
        (World, Spot, ClockStands) = (VolumeWorldSlot.WorldProfile.SummitSea, spot, true);

    internal VolumeWorldSlot.WorldProfile World { get; private init; } = VolumeWorldSlot.WorldProfile.Reference;
    /// <summary>A verified place on Summit Sea, where yaw zero is the heading of the viewpoint.</summary>
    internal SummitSeaViewpoint? Spot { get; }
    /// <summary>Sun, weather, clouds, rain and waves keep the tick of the view, so that two builds draw the same scene.</summary>
    internal bool ClockStands { get; private init; }
    /// <summary>Whether the world starts with <see cref="ViewpointBase"/>.</summary>
    internal bool HasBase { get; private init; }
    /// <summary>Takes off at once and holds the flight at this step with this camera. Null stays on the ground.</summary>
    internal OrbitView? Orbit { get; private init; }

    /// <summary>A verified start place. Without one the view starts where a new world starts.</summary>
    internal (int X, int Z)? Place { get; }

    internal IEnumerable<PlanetVector> Starts(ReferencePlanet planet) => Spot is { } spot
        ? planet.FindViewpoint(spot) is { } found ? [found.Foot] : []
        : Place is not { } place ? planet.FindSpawnCandidates()
        : planet.FindStart(place.X, place.Z) is { } start ? [start] : [];

    /// <summary>The direction of yaw zero.</summary>
    internal PlanetVector StartHeading(ReferencePlanet planet, PlanetVector foot) =>
        Spot is { } spot && planet.FindViewpoint(spot) is { } found ? found.Heading : planet.StartHeading(foot);

    /// <summary>The base that stands in this view at the start, or nothing.</summary>
    internal (ConstructionState Construction, PowerState Power) Build(ReferencePlanet? planet) =>
        HasBase && planet?.FindViewpoint(ReferenceViewpoints.BaseGround) is { } ground
            ? ViewpointBase.Build(ground.Foot) : (ConstructionState.Empty, PowerState.Empty);

    private const ulong Day = 36_000, Noon = 9_000, Midnight = 27_000;
    // Yaw zero looks along +X. The sun rises at +Z and sets at -Z on the face where walking begins.
    private const float Sunrise = MathF.PI / 2, Sunset = -MathF.PI / 2;
    private static readonly string[] Weather = ["--preview-clouds", "--preview-ground-fog"];
    private static readonly string[] Scene = [.. Weather, "--preview-tree-cutouts", "--preview-prop-mips"];
    private static readonly string[] Ridges = [.. Scene, "--preview-distant-terrain"];
    private static readonly string[] Layers = [.. Weather, "--preview-cloud-layers"];
    private static readonly string[] Rain = [.. Layers, "--preview-rain"];
    // What the settings menu offers, all of it switched on.
    private static readonly string[] Full = [.. Layers, "--preview-distant-terrain", "--preview-prop-shadows"];
    private static readonly string[] FullRain = [.. Full, "--preview-rain"];
    // In orbit for six seconds, over the day side.
    private const int HeldFlightTick = 3_000;
    private static readonly string[] Quiet = ["--preview-activity", "0"];

    internal static readonly SceneView[] All =
    [
        new("banner", "Open lowland towards the low evening sun, with trees, clouds and fog", 478, 17_000, Sunset, .02f, Scene),
        new("detail", "Plants and ground at close range", 478, 12_000, Sunset, -.5f, Scene),
        new("relief", "Strongest nearby relief behind lower ground, morning light", 43, 3_000, -2.75f, -.05f, Scene),
        // One world: the two places are 110 m apart.
        new("open-valley", "Open valley with several ridges behind it, low morning sun on the right", ReferenceViewpoints.OpenValley, Ridges),
        new("open-valley-shadows", "The same place and camera with shadows of trees and rocks", ReferenceViewpoints.OpenValley, [.. Ridges, "--preview-prop-shadows"]),
        // At 900 the sun is so low that the shadows are faint. Here it stands higher, and the crowns shade the near ground.
        new("valley-morning", "The place and camera of open-valley, later in the morning", ReferenceViewpoints.OpenValley with { Tick = 2_200 }, Ridges),
        new("valley-morning-shadows", "The same with shadows of trees and rocks", ReferenceViewpoints.OpenValley with { Tick = 2_200 }, [.. Ridges, "--preview-prop-shadows"]),
        new("ridge-layers", "Ridges behind each other up to the horizon, a walk away from open-valley", ReferenceViewpoints.RidgeLayers, Ridges),
        new("valley-dawn", "Moist lowland at sunrise, dense mist", 33, Day, Sunrise, .05f, Scene),
        new("valley-noon", "The same place and camera at noon", 33, Noon, Sunrise, .05f, Scene),
        new("dry-dawn", "Dry steppe at sunrise, little mist", 30, Day, Sunrise, .05f, Scene),
        new("clouds-fair", "Separate cumulus clouds", 486, Day + 12_000, 0, .45f, Weather),
        new("clouds-overcast", "Closed stratus deck", 351, Noon, 0, .45f, Weather),
        new("clouds-storm", "Cumulonimbus with a dark base", 704, Noon, 0, .45f, Weather),
        // The same places and cameras with the layers of real genera. A flight from here passes through them.
        new("layers-fair", "Separate cumulus below thin cirrus", 486, Day + 12_000, 0, .45f, Layers),
        new("layers-rain", "Closed nimbostratus deck", 351, Noon, 0, .45f, Layers),
        new("layers-storm", "Cumulonimbus with anvils", 704, Noon, 0, .45f, Layers),
        // A shower passes within half a minute. Rain is visible at once and heaviest after some seconds.
        new("rain-shower", "Ordinary rain by day", 351, 2 * Day + 8_280, 0, .05f, Rain),
        new("rain-storm", "Heavy rain of the thunderstorm in layers-storm", 704, Noon, 0, .05f, Rain),
        // Without clouds and aurora, only the time of day differs between these three.
        new("sky-noon", "Sky at noon", 42, Noon, 2.92f, .6f, Quiet),
        new("sky-dusk", "The same camera at dusk, sun 8 degrees below the horizon", 42, 18_800, 2.92f, .6f, Quiet),
        new("sky-night", "The same camera at midnight, stars and Milky Way", 42, Midnight, 2.92f, .6f, Quiet),
        new("aurora-warning", "First warning night under a clear sky", 162, 28 * Day + Midnight, 0, .8f, Weather),
        new("aurora-warning-overcast", "First warning night above a closed cloud deck", 180, 28 * Day + Midnight, 0, .8f, Weather),
        // The fixed viewpoints of all later image checks. Place, clock, weather and camera stand still.
        new("cave-mouth", "Mouth of Ember Caves at close range", CavePlanet.Seed, Noon, 0, -.3f)
            { World = VolumeWorldSlot.WorldProfile.Cave, ClockStands = true },
        new("gorge", "Gorge with rock walls on both sides", ReferenceViewpoints.Gorge, Full),
        new("forest-floor", "Dense forest at high sun, a trunk and a rock within 3 m and more up to 30 m away", ReferenceViewpoints.ForestFloor, Full),
        new("lake", "Mountain lake below a slope, low evening sun", ReferenceViewpoints.Lake, Full),
        new("coast", "Flat beach in the sun, open sea up to the horizon", ReferenceViewpoints.Coast, Full),
        new("snow-night", "Snowy ground below a ridge at night while it snows", ReferenceViewpoints.SnowNight, FullRain),
        new("base-night", "Supplied base at night", ReferenceViewpoints.BaseNight, Full) { HasBase = true },
        new("orbit", "Summit Sea from orbit by day, with the camera of the flight", ReferenceViewpoints.SummitSeaSeed, Day + 5_000, 0, 0, Full)
            { World = VolumeWorldSlot.WorldProfile.SummitSea, ClockStands = true, Orbit = new(HeldFlightTick, ProceduralGlobe.FlightTilt) },
        new("orbit-horizon", "The same place in orbit, looking over the horizon", ReferenceViewpoints.SummitSeaSeed, Day + 5_000, 0, 0, Full)
            { World = VolumeWorldSlot.WorldProfile.SummitSea, ClockStands = true, Orbit = new(HeldFlightTick, 3.5f) },
    ];

    /// <summary>The views with a standing clock.</summary>
    internal static IEnumerable<SceneView> Fixed => All.Where(static view => view.ClockStands);

    internal static SceneView? Find(string name) => Array.Find(All, view => view.Name == name);

    internal static string Usage => "Usage: WorldsYetUnseen.Client --scene-view <name>\n" +
        string.Join('\n', All.Select(view => $"  {view.Name,-24} {view.Shows}"));

    internal string[] Arguments => ["--volume-aurora", "--free-test-world", .. Options];

    internal static string SaveRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WorldsYetUnseen", "SceneViews", "v2");
}

/// <param name="FlightTick">Step of the flight at which craft and weather stop.</param>
/// <param name="Tilt">Forward part of the look for each part downwards, see <see cref="ProceduralGlobe.ViewBasis"/>.</param>
internal readonly record struct OrbitView(int FlightTick, float Tilt);

internal sealed partial class VolumeExploration
{
    private SceneView? _sceneView;
    private bool _sceneTakeoff;

    private bool ClockStands => cave is not null || _sceneView?.ClockStands == true;

    /// <summary>Whether a scene view in orbit takes off now. It does so once.</summary>
    private bool TakeSceneTakeoff()
    {
        var takeoff = _sceneTakeoff;
        _sceneTakeoff = false;
        return takeoff;
    }

    private bool HoldsFlight(ProceduralFlight flight) => _sceneView?.Orbit is { } orbit && flight.Tick >= orbit.FlightTick;

    // Called once before terrain and camera startup, on a world without a checkpoint.
    internal void ApplySceneView(SceneView view)
    {
        if (reference is null && (cave is null || view.World != VolumeWorldSlot.WorldProfile.Cave) ||
            slot?.Checkpoint is not null || Descriptor.Seed != view.Seed)
            throw new InvalidOperationException("A scene view needs its own new world.");
        _sceneView = view;
        _sceneTakeoff = view.Orbit is not null;
        (_environmentTick, _yaw, _pitch) = (view.Tick, view.Yaw, view.Pitch);
    }
}
