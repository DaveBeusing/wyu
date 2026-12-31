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

        var (cold, snowTick) = Shower(frozen: true);
        _ = await exploration.PublishScanTerrainAsync(terrain, cold, token).ConfigureAwait(false);
        var snow = Watch(cold, snowTick);
        var quiet = exploration._rainLevel;
        Check(snow is { Snow: 1, Strength: > .6f } && quiet == 0 && audio.StatisticsProof().StartedVoices == 0,
            $"The cold shower is no silent snow: {snow?.Snow}, sound {quiet}.");
        Check(ReferenceSnowfall.Covers(planet, cold), "The cold ground has no snow for the steps.");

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

        (PlanetVector Foot, ulong Tick) Shower(bool frozen)
        {
            for (var index = 0; index < 4_000; index++)
            {
                var x = 1 - (2 * index + 1) / 4_000d;
                var (sine, cosine) = Math.SinCos(index * 2.399963229728653);
                var side = Math.Sqrt(1 - x * x);
                var direction = new PlanetVector(x, side * cosine, side * sine);
                var foot = Scale(direction, planet.Descriptor.RadiusMeters + planet.GroundHeight(Scale(direction, planet.Descriptor.RadiusMeters)) + .1);
                if (Length(foot) < planet.Descriptor.RadiusMeters + 6 || ReferenceSnowfall.Covers(planet, foot) != frozen)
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
