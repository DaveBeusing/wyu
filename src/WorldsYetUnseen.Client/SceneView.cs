using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

/// <summary>A repeatable start: seed, start place, clock, camera and preview options. Each start creates a fresh
/// test world in its own save root, so earlier walks, edits and saves cannot change the view.</summary>
internal sealed record SceneView(string Name, string Shows, ulong Seed, ulong Tick, float Yaw, float Pitch, params string[] Options)
{
    private SceneView(string name, string shows, ReferenceViewpoint place, params string[] options)
        : this(name, shows, place.Seed, place.Tick, place.Yaw, place.Pitch, options) => Place = (place.X, place.Z);

    internal VolumeWorldSlot.WorldProfile World { get; init; } = VolumeWorldSlot.WorldProfile.Reference;
    /// <summary>A place on the ground where a recorded flight lands. Null returns to the pad, like every flight of a player.</summary>
    internal PlanetVector? Landing { get; init; }

    /// <summary>A verified start place. Without one the view starts where a new world starts.</summary>
    internal (int X, int Z)? Place { get; }

    /// <summary>Flies once from the start place and records it.</summary>
    internal FlightRecorder? Recorder { get; init; }

    internal IEnumerable<PlanetVector> Starts(ReferencePlanet planet) => Place is not { } place ? planet.FindSpawnCandidates()
        : planet.FindStart(place.X, place.Z) is { } start ? [start] : [];

    private const ulong Day = 36_000, Noon = 9_000, Midnight = 27_000;
    // Yaw zero looks along +X. The sun rises at +Z and sets at -Z on the face where walking begins.
    private const float Sunrise = MathF.PI / 2, Sunset = -MathF.PI / 2;
    private static readonly string[] Weather = ["--preview-clouds", "--preview-ground-fog"];
    private static readonly string[] Scene = [.. Weather, "--preview-tree-cutouts", "--preview-prop-mips"];
    private static readonly string[] Ridges = [.. Scene, "--preview-distant-terrain"];
    private static readonly string[] Layers = [.. Weather, "--preview-cloud-layers"];
    private static readonly string[] Rain = [.. Layers, "--preview-rain"];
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
    ];

    internal static SceneView? Find(string name) => Array.Find(All, view => view.Name == name);

    internal static string Usage => "Usage: WorldsYetUnseen.Client --scene-view <name>\n" +
        string.Join('\n', All.Select(view => $"  {view.Name,-24} {view.Shows}"));

    internal string[] Arguments => ["--volume-aurora", "--free-test-world", .. Options];

    internal static string SaveRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WorldsYetUnseen", "SceneViews", "v2");
}

internal sealed partial class VolumeExploration
{
    private SceneView? _sceneView;

    // Called once before terrain and camera startup, on a world without a checkpoint.
    internal void ApplySceneView(SceneView view)
    {
        if (reference is null || slot?.Checkpoint is not null || Descriptor.Seed != view.Seed)
            throw new InvalidOperationException("A scene view needs its own new Far Horizon world.");
        _sceneView = view;
        (_environmentTick, _yaw, _pitch) = (view.Tick, view.Yaw, view.Pitch);
    }
}
