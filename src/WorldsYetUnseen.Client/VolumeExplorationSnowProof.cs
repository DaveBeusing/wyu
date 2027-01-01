using System.Numerics;
using Groundwork.Core;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;
using static WorldsYetUnseen.Client.LooseBodyProofHost;

namespace WorldsYetUnseen.Client;

internal static partial class GameHost
{
    internal static void VerifySnowfall()
    {
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        Console.WriteLine("PASS: " + RunEditProofWorld(world => VolumeExploration.VerifySnowfallAsync(world, cancel.Token)));
        foreach (var material in new[] { CavePlanet.Ore, CavePlanet.Coal })
            Console.WriteLine("PASS: " + RunEditProofWorld(world => VolumeExploration.VerifySnowGroundDepositAsync(world, material, cancel.Token)));
    }
}

internal sealed partial class VolumeExploration
{
    /// <summary>One shower on cold and one on warm ground of Summit Sea, in the picture and in the sound.</summary>
    internal static async Task<string> VerifySnowfallAsync(WorldSafetyPorts world, CancellationToken token)
    {
        var planet = new ReferencePlanet(new Guid("87ac32eb-b206-4aa9-8a58-c066e950e678"), 42, ReferenceWorld.SummitSea);
        using var exploration = new VolumeExploration(world, planet, null!, null, null, null, null, freeTestWorld: true,
            volumeAurora: new(FreeTestWorld: true, PreviewClouds: true, PreviewCloudLayers: true, PreviewRain: true));
        using var terrain = exploration.CreateTerrain(restore: false);
        using var audio = exploration._audio = new GameplayAudioRuntime(openDevice: false);
        audio.SetLevels(1, 1, 1, false);
        exploration.VerifySnowGroundWaterExclusion();

        var (cold, snowTick) = Shower(frozen: true);
        _ = await exploration.PublishScanTerrainAsync(terrain, cold, token).ConfigureAwait(false);
        var authority = world.Publication.Committed.Read();
        var terrainView = terrain.View;
        var snow = Watch(cold, snowTick);
        var quiet = exploration._rainLevel;
        Check(snow is { Snow: 1, Strength: > .6f, GroundSnow: 1 } && quiet == 0 && audio.StatisticsProof().StartedVoices == 0,
            $"The cold shower is no silent snow: {snow?.Snow}, sound {quiet}.");
        Check(ReferenceSnowfall.Covers(planet, cold), "The cold ground has no snow for the steps.");
        for (ulong tick = 0; tick < 36_000; tick += 3_000)
        {
            var (flake, _, ground) = Lights(cold, tick);
            Check(flake.X >= ground.X && flake.Y >= ground.Y && flake.Z >= ground.Z,
                $"Flakes look dark in front of the white ground at tick {tick} ({flake}, ground {ground}).");
        }

        Check(ConstructionAnchor.TryCreate(cold, out var anchor), "The snow fixture has no construction frame.");
        anchor = anchor with { Id = 1 };
        var roof = new ConstructionBlock(2, 1, 0, 1, 0, ConstructionBlockType.StoneCube, 0);
        exploration._rainBuildings = new(new(1, 3, [anchor], [roof]));
        Check(SnowPicture() is { GroundSnow: 0, Snow: 1 }, "A low construction roof admitted terrain whitening.");
        exploration._rainBuildings = new(new(2, 3, [anchor], [roof with { X = 200 }]));
        Check(SnowPicture() is { GroundSnow: 1 }, "A distant building suppressed outdoor whitening.");
        exploration._rainBuildings = null;
        Check(SnowPicture() is { GroundSnow: 1 }, "Removing local construction did not restore whitening.");
        var afterWeather = world.Publication.Committed.Read();
        Check(ReferenceEquals(authority.Root, afterWeather.Root) && authority.Stamp == afterWeather.Stamp && terrain.View == terrainView,
            "Snowfall presentation changed the committed world or terrain view.");

        // The air warms up. The flakes turn to drops within seconds, not from one step to the next.
        var (warm, rainTick) = Shower(frozen: false);
        var before = exploration._rainSnow;
        exploration._rainSnowTarget = 0;
        var step = exploration._tick;
        exploration._tick = 1;
        exploration._environmentTick++;
        exploration.ObserveRain(terrain, cold);
        Check(exploration._rainSnow is > .9f and < 1 && before == 1, $"The snow turns to rain within one step ({exploration._rainSnow}).");
        exploration._tick = step;

        exploration._rainStrength = null;
        exploration._environmentTick = rainTick;
        exploration.ObserveRain(terrain, warm);
        Check(exploration is { _rainSnow: 0, _rainFall: > .6f } && !ReferenceSnowfall.Covers(planet, warm), "The warm shower is no rain.");
        var (wet, air, _) = Lights(warm, rainTick);
        Check(wet == air, "The light of the snow changed the rain.");
        exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
        return FormattableString.Invariant(
            $"snowfall on Summit Sea at {planet.Climate!.Evaluate(cold).Temperature:0.0} °C, silent, strength {snow!.Value.Strength:0.00}. Rain at {planet.Climate.Evaluate(warm).Temperature:0.0} °C.");

        Groundwork.Rendering.RenderRain? Watch(PlanetVector foot, ulong tick)
        {
            exploration._environmentTick = tick;
            for (var pass = 0; pass < 90; pass++)
                exploration.ObserveRain(terrain, foot);
            var camera = exploration.Camera(terrain.View, foot, planet.StartHeading(foot), (tick, 0));
            Check(new Groundwork.Rendering.RenderFrame(1, Sky)
                { Scene = new(Matrix4x4.Identity, Vector4.One, Matrix4x4.Identity, 1, .1f, 100) { Rain = camera.Rain } }.IsValid, "The renderer refuses the snow.");
            return camera.Rain;
        }

        Groundwork.Rendering.RenderRain? SnowPicture() =>
            exploration.Camera(terrain.View, cold, planet.StartHeading(cold), (snowTick, 0)).Rain;

        // The light of the picture, of the air around it and of level white ground.
        (Vector3 Drop, Vector3 Air, Vector3 Ground) Lights(PlanetVector foot, ulong tick)
        {
            var camera = exploration.Camera(terrain.View, foot, planet.StartHeading(foot), (tick, 0));
            var sun = camera.Sunlight!.Value;
            var up = Vector3.Normalize(ProceduralGlobe.Float(camera.Position));
            return (camera.Rain!.Value.Light, DropLight(camera.Sky!.Value.CloudLighting!.Value),
                new Vector3(.82f, .88f, .94f) * (sun.Ambient + Math.Max(0, Vector3.Dot(up, sun.Direction)) * sun.Direct));
        }

        (PlanetVector Foot, ulong Tick) Shower(bool frozen)
        {
            Span<PlanetLake> nearby = stackalloc PlanetLake[1];
            for (var index = 0; index < 4_000; index++)
            {
                var x = 1 - (2 * index + 1) / 4_000d;
                var (sine, cosine) = Math.SinCos(index * 2.399963229728653);
                var side = Math.Sqrt(1 - x * x);
                var direction = new PlanetVector(x, side * cosine, side * sine);
                var foot = Scale(direction, planet.Descriptor.RadiusMeters + planet.GroundHeight(Scale(direction, planet.Descriptor.RadiusMeters)) + .1);
                if (Length(foot) < planet.Descriptor.RadiusMeters + 6 || ReferenceSnowfall.Covers(planet, foot) != frozen)
                    continue;
                // This case asserts full outdoor whitening; shore/lake exclusion has its own regression fixture.
                if (frozen && planet.FindLakes(foot, WindowLakeMeters + Groundwork.Rendering.RenderRainGround.Width, nearby) != 0)
                    continue;
                for (var tick = ReferenceWeather.InitialTick; tick < 36_000; tick += 300)
                    if (ReferenceRain.Strength(exploration._opticalWeather!, exploration.Descriptor, foot, tick, 0) is var strength and > .6f &&
                        ReferenceSnowfall.Share(planet, foot, tick, strength) == (frozen ? 1 : 0))
                        return (foot, tick);
            }
            throw new InvalidOperationException("The planet has no such shower.");
        }
    }
}
