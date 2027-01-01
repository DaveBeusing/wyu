using System.Numerics;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Client;

/// <summary>Light of the cave worlds: a fixed sun above the ground and the player's head lamp below it.
/// The engine has one directional light. It is the sun first and, once the sun has faded, the lamp.</summary>
internal static class CaveLight
{
    // Depth below the uncarved ground in metres. The sun ends where the lamp begins.
    internal const double SunFade = CaveSky.Start;
    internal const double LampStart = 3;
    internal const double LampFull = 4;
    // Below this depth no opening shows the sky, so a gap at the edge of the loaded terrain stays dark.
    internal const double SkyFade = 8;
    internal const double SkyEnd = CaveSky.End;
    internal const float LampReach = 48;
    private const float LampNear = 5;
    // A lamp that fades loses half of its light here. It starts brighter, so walls a few metres away keep theirs.
    internal const float FadeRange = 12;
    private const float FadeGain = 1.6f;
    private const float MaximumHaze = 0.97f;
    private const float SunHeight = 0.8f;
    private static readonly Vector3 SunDirect = new(1.30f, 1.20f, 1.02f);
    private static readonly Vector3 SunAmbient = new(0.52f, 0.57f, 0.66f);
    private static readonly Vector3 LampDirect = new(1.30f, 1.19f, 1.00f);
    private static readonly Vector3 LampAmbient = new(0.30f, 0.33f, 0.39f);
    // Between sun and lamp no direction lights the walls, so the ambient light carries most of what they give a wall at a common
    // angle. More would turn walls in the shade and along the view too bright there.
    private static readonly Vector3 BetweenAmbient = new(0.375f, 0.35f, 0.306f);
    private static readonly Vector3 Darkness = new(0.004f, 0.005f, 0.008f);

    /// <param name="lampFades">The lamp shines from the eye and loses light with the distance.</param>
    internal static VolumeCamera Apply(VolumeCamera camera, double depth, bool lampFades = false)
    {
        var up = Vector3.Normalize(ProceduralGlobe.Float(camera.Position));
        var sun = 1 - Fade(depth, SunFade, LampStart);
        var lamp = Fade(depth, LampStart, LampFull);
        var inside = Fade(depth, SunFade, LampFull);
        return camera with
        {
            Sunlight = new(lamp > 0 ? -Vector3.Normalize(camera.Forward) : SunDirection(up),
                lamp > 0 ? lamp * (lampFades ? FadeGain : 1) * LampDirect : sun * SunDirect,
                Vector3.Lerp(SunAmbient, LampAmbient, inside) + (1 - Math.Max(sun, lamp)) * BetweenAmbient)
            {
                EyeRangeMeters = lampFades && lamp > 0 ? FadeRange : 0,
            },
            // The lamp sits at the eye, so nothing the player sees lies in its shadow.
            TerrainShadows = sun > 0,
            // Stones and buildings follow the same light as the rock, or they would glow in front of a dark wall.
            PropSunlight = true,
            TerrainGrain = ReferenceSunlight.Grain,
            ClearColor = Vector4.Lerp(camera.ClearColor, new(Darkness, 1), Fade(depth, SkyFade, SkyEnd)),
            Fog = inside > 0 ? new(Darkness, LampNear, LampReach, inside * MaximumHaze) : null,
        };
    }

    /// <summary>The same height everywhere. These worlds have no time of day.</summary>
    private static Vector3 SunDirection(Vector3 up)
    {
        var side = Vector3.Cross(up, MathF.Abs(up.Z) < 0.9f ? Vector3.UnitZ : Vector3.UnitX);
        return Vector3.Normalize(up * SunHeight + Vector3.Normalize(side) * MathF.Sqrt(1 - SunHeight * SunHeight));
    }

    private static float Fade(double value, double start, double end)
    {
        var t = (float)Math.Clamp((value - start) / (end - start), 0, 1);
        return t * t * (3 - 2 * t);
    }

    internal static void Verify()
    {
        foreach (var fades in new[] { false, true })
        foreach (var up in new[] { Vector3.UnitX, -Vector3.UnitY, Vector3.UnitZ, Vector3.Normalize(new(1, -2, 3)) })
        {
            var forward = Vector3.Normalize(Vector3.Cross(up, new(0.3f, 0.5f, -0.7f)));
            var camera = new VolumeCamera(default, new(4100d * up.X, 4100d * up.Y, 4100d * up.Z), forward, up, 1, 0.08f, 100,
                Vector4.One, new(0.18f, 0.28f, 0.42f, 1));
            var before = Apply(camera, -20, fades);
            Require(before is { TerrainShadows: true, Fog: null } && before.ClearColor == camera.ClearColor &&
                Vector3.Dot(before.Sunlight!.Value.Direction, up) > 0.7f, "The surface of a cave world needs sun, shadows and a clear view.");
            // The way between sun and lamp is the same with both lamps, so the steady one measures it.
            var (sunLight, lampLight) = (before.Sunlight!.Value, Apply(camera, 40).Sunlight!.Value);
            for (var step = 1; step <= 1200; step++)
            {
                var after = Apply(camera, -20 + step * 0.05, fades);
                var (old, now) = (before.Sunlight!.Value, after.Sunlight!.Value);
                // The light may only turn round while it is dark, or every wall would change at once.
                Require(old.Direction == now.Direction || old.Direct.X < 0.1f && now.Direct.X < 0.1f, "The sun turned into the lamp while it shone.");
                Require(Vector3.Distance(old.Direct, now.Direct) < 0.25f && Vector3.Distance(old.Ambient, now.Ambient) < 0.1f &&
                    Vector4.Distance(before.ClearColor, after.ClearColor) < 0.05f &&
                    Math.Abs((before.Fog?.MaxOpacity ?? 0) - (after.Fog?.MaxOpacity ?? 0)) < 0.05f, "The light of the cave jumped between two steps.");
                Require(Wall(now) > 0.75f * Wall(lampLight) && Wall(now) < 1.1f * Wall(sunLight), "A wall got darker or brighter between sun and lamp.");
                Require(Shade(after) < 1.4f * Shade(Apply(camera, -20, fades)), "A wall in the shade got too bright between sun and lamp.");
                before = after;
            }
            var lamp = before.Sunlight!.Value;
            Require(!before.TerrainShadows && Vector3.Distance(lamp.Direction, -forward) < 1e-5f && lamp.Direct.X > 3 * lamp.Ambient.X && before.Fog is not null,
                "Deep in a cave the lamp must follow the view and outshine the ambient light.");
            Require(lamp.EyeRangeMeters == (fades ? FadeRange : 0) && sunLight.EyeRangeMeters == 0, "Only the lamp may fade with the distance, and only by choice.");
            Require(MathF.Abs(Wall(lamp) / Wall(lampLight) - 1) < 0.15f, "A wall at a common distance must keep its light when the lamp fades.");
            Require(before.PropSunlight, "Cave stones must follow the lamp like the walls.");
            Require(before.TerrainGrain == ReferenceSunlight.Grain, "Cave walls must keep their fine structure in the light of the lamp.");
        }

        // The light of a wall at a common angle and distance.
        static float Wall(RenderSunlight light)
        {
            const float distance = 7;
            var range = light.EyeRangeMeters * light.EyeRangeMeters;
            return light.Ambient.Y + 0.5f * light.Direct.Y * (range > 0 ? range / (range + distance * distance) : 1);
        }

        // The light of a wall in the shade of the sun that runs along the view at 80 degrees.
        static float Shade(VolumeCamera camera) =>
            camera.Sunlight!.Value.Ambient.Y + (camera.TerrainShadows ? 0 : 0.17f * camera.Sunlight.Value.Direct.Y);

        static void Require(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }
    }
}
