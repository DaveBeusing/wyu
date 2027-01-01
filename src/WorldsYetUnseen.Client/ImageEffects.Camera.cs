using System.Numerics;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;

namespace WorldsYetUnseen.Client;

internal readonly partial record struct ImageEffects
{
    // Share of its light that soil gives back. Snow and sand give more, but one value serves every place.
    private static readonly Vector3 SoilReflectance = new(0.20f, 0.18f, 0.12f);
    private static readonly RenderAmbientOcclusion Shade = new(RadiusMeters: 1.5f, Strength: 1);

    /// <summary>Folds change the shape of the clouds and not their place, size or weather.</summary>
    internal RenderSky Apply(RenderSky sky) =>
        CloudDetail && sky.CloudLayers is { } layers ? sky with { CloudLayers = layers with { Detail = 1 } } : sky;

    /// <summary>Adds the effects that one camera selects. They build on the sunlight or the lamp and do nothing without it.</summary>
    internal VolumeCamera Apply(VolumeCamera camera, bool cave)
    {
        if (camera.Sunlight is not { } light)
            return camera;
        // In a cave the one light is the lamp, which no cloud can shade.
        if (CloudShadows && !cave && camera.Sky is { } sky)
            light = CloudySkylight.Apply(light, sky);
        return camera with
        {
            AmbientOcclusion = AmbientShade ? Shade : null,
            // Below the ground no daylight comes back from the floor.
            PropGroundReflectance = PlantLight && !cave && camera.PropSunlight ? SoilReflectance : null,
            PropReceiveShadows = PlantShadows && camera is { PropSunlight: true, TerrainShadows: true },
            CloudShadows = CloudShadows && !cave ? new(Strength: 1) : null,
            PropSurfaces = Surfaces && camera.PropSunlight,
            TerrainRock = CaveLight && cave && camera.TerrainGrain,
            Sunlight = light,
            // Ice takes its light from here. In flight the water is there before the effects.
            Water = camera.Water is { } water ? water with { Sunlight = light } : null,
        };
    }

    internal static void Verify()
    {
        CloudySkylight.Verify();
        Require(Parse(null) is null && Parse("") is null && Parse("off") == default(ImageEffects) && Parse("high") == High &&
            Parse("seaWaves, ambientShade") == new ImageEffects(AmbientShade: true, SeaWaves: true), "The start option selects other effects.");
        Require(Parse("ambientShade,plantLight,plantShadows,cloudShadows,caveLight,seaWaves,groundTextures,steadyDetail,softDetail,stoneBark,wetGround,seabedLight,cloudDetail") ==
            High with { PlantShadows = true, WetGround = true, SeabedLight = true, CloudDetail = true },
            "High quality must hold every effect that has a name, except shadows on plants, wet ground, sunlight on the seabed and detailed clouds.");
        try
        {
            _ = Parse("seawaves");
            throw new InvalidOperationException("The start option accepted an unknown effect.");
        }
        catch (InvalidOperationException error) when (error.Message.StartsWith(Option, StringComparison.Ordinal)) { }

        var all = High with { PlantShadows = true, SeabedLight = true };
        var dark = new VolumeCamera(default, new(0, 4100, 0), Vector3.UnitX, Vector3.UnitY, 1, 0.08f, 100, Vector4.One, Vector4.One);
        var day = dark with { Sunlight = new(Vector3.UnitY, new(0.6f), new(0.3f)), TerrainShadows = true, PropSunlight = true, TerrainGrain = true };
        var night = day with { TerrainShadows = false };
        Require(all.Apply(dark, false) == dark && default(ImageEffects).Apply(day, false) == day && default(ImageEffects).Apply(day, true) == day,
            "Without light or without a choice the picture must stay as it was.");
        Require(all.Apply(day, false) is { AmbientOcclusion: not null, PropGroundReflectance: not null, PropReceiveShadows: true, CloudShadows: not null, PropSurfaces: true, TerrainRock: false } &&
            all.Apply(day, true) is { CloudShadows: null, PropGroundReflectance: null, PropSurfaces: true, TerrainRock: true } && all.Apply(night, false) is { PropReceiveShadows: false },
            "An effect reached the wrong light.");
        var layered = default(RenderSky) with { CloudLayers = new(7, Vector3.UnitX, default, default, default) };
        var detailed = new ImageEffects(CloudDetail: true);
        Require(detailed.Apply(layered).CloudLayers == layered.CloudLayers!.Value with { Detail = 1 } && High.Apply(layered) == layered &&
            detailed.Apply(default(RenderSky)) == default(RenderSky), "Only the chosen effect may shape clouds, and only clouds in layers.");
        var sea = day with { Water = default(RenderWater) };
        Require(High.Apply(sea, false) is { Water: { Sunlight: { } onIce }, Sunlight: { } onLand } && onIce == onLand, "Ice and land got different light.");

        static void Require(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }
    }
}
