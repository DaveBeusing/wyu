using System.Numerics;
using Groundwork.Voxels;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Gameplay.Tests;

/// <summary>Portable checks of the fixed viewpoints on Summit Sea: each one is a start that published collision confirms, and the
/// generated land still has what the image checks look at.</summary>
internal static class SummitSeaViewpointTests
{
    private static readonly PlanetVector East = new(1, 0, 0);
    private static readonly ReferencePlanet Planet =
        new(new Guid("5bd0f0f3-26d6-4c36-8ca6-6f0c6a3c3f22"), ReferenceViewpoints.SummitSeaSeed, ReferenceWorld.SummitSea);
    private static readonly (string Name, SummitSeaViewpoint View)[] Places =
    [
        ("gorge", ReferenceViewpoints.Gorge), ("forest floor", ReferenceViewpoints.ForestFloor), ("lake", ReferenceViewpoints.Lake),
        ("coast", ReferenceViewpoints.Coast), ("snow", ReferenceViewpoints.SnowNight), ("base", ReferenceViewpoints.BaseNight),
    ];

    internal static void ViewpointsAreConfirmedStarts()
    {
        foreach (var (name, view) in Places)
        {
            var (foot, heading) = Find(view);
            Check(Math.Abs(Length(heading) - 1) < 1e-9 && Math.Abs(Dot(heading, Unit(foot))) < 1e-9, $"The {name} looks up or down.");
            Publish(foot, terrain =>
            {
                Check(Planet.TryConfirmSpawn(terrain, foot, out var spawn, viewpoint: true), $"The {name} is no safe start.");
                Check(Length(Subtract(spawn.Foot, foot)) < 1, $"The {name} starts {Length(Subtract(spawn.Foot, foot)):F1} m beside its ground.");
                Check(!Planet.TryConfirmSpawn(terrain, Scale(foot, 1 + 2 / Length(foot)), out _, viewpoint: true), $"The {name} accepts a place in the air.");
                // A game still begins only in a mild climate and away from the water.
                if (name is "snow" or "coast")
                    Check(!Planet.TryConfirmSpawn(terrain, foot, out _), $"A new game may begin at the {name}.");
            });
        }
        Check(new ReferencePlanet(Guid.NewGuid(), 1).FindViewpoint(ReferenceViewpoints.Lake) is null, "Far Horizon has no viewpoint of Summit Sea.");
    }

    internal static void ViewpointsShowTheirLandscape()
    {
        var gorge = ReferenceViewpoints.Gorge;
        var (left, right, ahead) = (Steepest(gorge, Math.PI / 2), Steepest(gorge, -Math.PI / 2), Steepest(gorge, 0));
        Check(left > .7 && right > .7 && ahead < .2, $"The gorge lost its walls: {left:F2} and {right:F2}, {ahead:F2} ahead.");

        var lake = ReferenceViewpoints.Lake;
        Check(Planet.WaterLevel(Find(lake).Foot) > 5 && IsOpenWater(lake, 25, 40, 60) && Steepest(lake, 0, 150, 600) > .2,
            "The lake or the slope behind it is gone.");

        var coast = ReferenceViewpoints.Coast;
        var shore = Enumerable.Range(1, 60).First(meters => IsWater(coast, 0, meters));
        Check(Height(coast) is > 1 and < 3 && shore < 40 && IsOpenWater(coast, 100, 200, 500, 900),
            $"The coast stands {Height(coast):F1} m high and {shore} m from the water.");

        var snow = Find(ReferenceViewpoints.SnowNight).Foot;
        Check(ReferenceSnowfall.Covers(Planet, snow) && Planet.Climate!.Evaluate(snow).Snow > .9 && Steepest(ReferenceViewpoints.SnowNight, 0, 60, 500) > .25,
            "The snow or the ridge is gone.");
        Console.WriteLine($"Summit Sea viewpoints: gorge walls {left:F2} and {right:F2}, water {shore} m from the coast.");
    }

    internal static void LightAndWeatherFitTheViewpoints()
    {
        foreach (var (name, view, low, high) in new[]
        {
            ("gorge", ReferenceViewpoints.Gorge, .6, 1d), ("forest floor", ReferenceViewpoints.ForestFloor, .8, 1),
            ("lake", ReferenceViewpoints.Lake, .15, .3), ("coast", ReferenceViewpoints.Coast, .4, .6),
            ("snow", ReferenceViewpoints.SnowNight, -1, -.3), ("base", ReferenceViewpoints.BaseNight, -1, -.3),
        })
        {
            var foot = Find(view).Foot;
            var sun = Dot(Unit(foot), ToVector(ReferenceWeather.SunDirection(view.Tick)));
            var weather = new ReferenceWeather(Planet);
            var rain = ReferenceRain.Strength(weather, Planet.Descriptor, foot, view.Tick, 0);
            Check(sun >= low && sun <= high, $"The sun of the {name} stands at {sun:F2}.");
            if (name == "snow")
                Check(rain > .5 && ReferenceSnowfall.Share(Planet, foot, view.Tick, rain) > .99, $"It does not snow: {rain:F2}.");
            else
                Check(rain == 0 && ReferenceCloudWeather.EvaluateCloudiness(weather, foot, view.Tick, 0) is > .28 and < .48, $"The {name} has no fair weather.");
        }
    }

    internal static void BaseStandsInFrontOfItsViewpoint()
    {
        var ground = Find(ReferenceViewpoints.BaseGround).Foot;
        var (construction, power) = ViewpointBase.Build(ground);
        Check(construction.IsValid() && power.IsValid(), "The base is no valid construction.");
        Check(power.Devices.All(device => construction.TryGetBlock(device.Id, out var block) &&
            ConstructionBlocks.TryGet(block.Type, out var definition) && definition.Device == device.Kind) &&
            power.Devices.Length == construction.Blocks.Count(block => ConstructionBlocks.TryGet(block.Type, out var definition) && definition.Device is not null),
            "Blocks and devices of the base differ.");
        var frame = construction.Anchors[0].Frame;
        for (var x = -3; x <= 4; x++)
        for (var z = -2; z <= 2; z++)
        {
            var place = frame.ToWorld(new(x, 0, z));
            var gap = Length(place) - Planet.Descriptor.RadiusMeters - Planet.GroundHeight(place);
            Check(gap is > -.3 and < .1, $"The base stands {gap:F2} m above the ground at {x}, {z}.");
        }

        var (foot, heading) = Find(ReferenceViewpoints.BaseNight);
        var boxes = construction.BuildBoxes();
        Check(boxes.All(box => Length(Subtract(box.Center, foot)) > 3), "The viewpoint stands in the base.");
        // 88 degrees, the width of a 16:9 window.
        var shown = boxes.Count(box => Math.Acos(Dot(Unit(Subtract(box.Center, foot)), heading)) < 44 * Math.PI / 180);
        Check(shown > boxes.Length * .95, $"Only {shown} of {boxes.Length} blocks are in view.");
    }

    internal static void FrameTimesUseTheEndOfTheLastGame()
    {
        const string head = "seconds;gpu_ms;sequence;status;cpu_ms;dropped=0";
        // 100 frames per second: six slow seconds, then four with 1 to 100 ms. The last frame has no time stamp.
        string[] game = [head, .. Enumerable.Range(0, 1000).Select(static frame =>
            FormattableString.Invariant($"{frame / 100d};{(frame < 600 ? 500 : frame % 100 + 1)};{frame};Complete;1")), "9.995;-1;1000;Replaced;1"];
        var expected = new PlayCheck.FrameTimes(400, 50, 95, 100);
        Check(PlayCheck.FrameTimes.Read(game) == expected, $"Wrong frame times: {PlayCheck.FrameTimes.Read(game)}.");
        // An interrupted run may leave a table of an earlier game in the same file.
        Check(PlayCheck.FrameTimes.Read([head, "99;7;1;Complete;1", .. game]) == expected, "An earlier game changed the frame times.");
        Check(PlayCheck.FrameTimes.Read([]) == default && PlayCheck.FrameTimes.Read([head]) == default, "An empty table has frame times.");
    }

    private static (PlanetVector Foot, PlanetVector Heading) Find(SummitSeaViewpoint view) =>
        Planet.FindViewpoint(view) ?? throw new InvalidOperationException("Summit Sea has no viewpoints.");

    private static double Height(SummitSeaViewpoint view) => Length(Find(view).Foot) - Planet.Descriptor.RadiusMeters;

    private static PlanetVector Look(SummitSeaViewpoint view, double turn, double meters)
    {
        var (foot, heading) = Find(view with { Heading = view.Heading + turn });
        return Add(foot, Scale(heading, meters));
    }

    /// <summary>The steepest line of sight to the ground in one direction.</summary>
    private static double Steepest(SummitSeaViewpoint view, double turn, int from = 15, int to = 50) =>
        Enumerable.Range(0, 8).Max(part =>
        {
            var meters = from + part * (to - from) / 7d;
            return (Planet.DistantHeight(Look(view, turn, meters)) - Height(view)) / meters;
        });

    private static bool IsOpenWater(SummitSeaViewpoint view, params int[] distances) => distances.All(meters => IsWater(view, 0, meters));

    private static bool IsWater(SummitSeaViewpoint view, double turn, double meters)
    {
        var place = Look(view, turn, meters);
        return Planet.GroundHeight(place) < Planet.WaterLevel(place);
    }

    private static PlanetVector ToVector(Vector3 value) => new(value.X, value.Y, value.Z);

    private static void Publish(PlanetVector center, Action<VolumeStreamingCoordinator> verify) =>
        ConnectedPlanetTests.PublishAsync(Planet.Field, VolumeStreamingSelection.Select(Planet.Descriptor, center, East, width: 4).WithFineMeshes(),
            verify).GetAwaiter().GetResult();

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
