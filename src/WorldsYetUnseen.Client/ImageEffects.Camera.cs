using System.Numerics;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;

namespace WorldsYetUnseen.Client;

internal readonly partial record struct ImageEffects
{
    // Share of its light that soil gives back. Snow and sand give more, but one value serves every place.
    private static readonly Vector3 SoilReflectance = new(0.20f, 0.18f, 0.12f);
    private static readonly RenderAmbientOcclusion Shade = new(RadiusMeters: 1.5f, Strength: 1);
    private const float Glow = 0.06f;

    /// <summary>Adds the effects that one camera selects. They build on the sunlight or the lamp and do nothing without it.</summary>
    /// <param name="radiusMeters">Radius of the planet, for the walls of its mountains.</param>
    /// <param name="seconds">Running time of the world, for the eye that gets used to the light.</param>
    internal VolumeCamera Apply(VolumeCamera camera, bool cave, float radiusMeters = 0, double seconds = 0)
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
            TerrainCliffRadiusMeters = Cliffs && !cave && camera.TerrainGrain && radiusMeters is >= 1 and <= VolumeCamera.MaximumCliffRadiusMeters
                ? radiusMeters : 0,
            BouncedLight = BouncedLight ? new(Strength: 1) : null,
            Image = Exposure ? new() { AutoExposure = new(seconds), Glow = Glow, Dither = true } : null,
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
        Require(Parse("ambientShade,plantLight,plantShadows,cloudShadows,caveLight,seaWaves,groundTextures,steadyDetail,softDetail,stoneBark,wetGround,seabedLight") ==
            High with { PlantShadows = true, WetGround = true, SeabedLight = true },
            "High quality must hold every effect that has a name, except shadows on plants, wet ground and sunlight on the seabed.");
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
        Require(Parse("autoExposure,bouncedLight,rockWalls,hiddenProps,leafOutlines") is { } trials &&
            trials.AtOpening == new ImageEffects(BouncedLight: true, HiddenProps: true, Leaves: true) &&
            trials.Apply(day, false, 4000, 2) is { Image: { AutoExposure.Seconds: 2, Dither: true }, BouncedLight: not null, TerrainCliffRadiusMeters: 4000 } &&
            trials.Apply(day, true, 4000, 2) is { Image: not null, BouncedLight: not null, TerrainCliffRadiusMeters: 0 } &&
            trials.Apply(day, false, 1e6f) is { TerrainCliffRadiusMeters: 0 } && trials.Apply(dark, false, 4000) == dark, "An effect of the start option reached the wrong view.");
        var sea = day with { Water = default(RenderWater) };
        Require(High.Apply(sea, false) is { Water: { Sunlight: { } onIce }, Sunlight: { } onLand } && onIce == onLand, "Ice and land got different light.");

        static void Require(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }
    }
}
