using System.Numerics;

namespace WorldsYetUnseen.Client;

/// <summary>Sunlight and skylight on the ground for a height of the sun, as linear RGB gains.
/// The sun passes through the air of <see cref="ReferenceSky"/>, so ground and sky turn warm together.</summary>
internal static class SunlightColor
{
    private const int Steps = 16;
    private const float NoonSun = 1.3f;
    private const float NightSky = 0.18f, NoonSky = 0.38f, LowSunSky = 0.06f;
    // Each has a luminance of one, so the gains above are the brightness.
    private static readonly Vector3 DayTint = Unit(new(0.80f, 0.98f, 1.30f));
    private static readonly Vector3 NightTint = Unit(new(0.78f, 0.96f, 1.45f));
    private static readonly Vector3 LowSunTint = Unit(new(1.08f, 0.96f, 1.02f));
    private static readonly Vector3 Zenith = Transmission(1);

    /// <param name="elevation">Sine of the height of the sun above the horizon.</param>
    internal static (Vector3 Direct, Vector3 Ambient) Evaluate(float elevation)
    {
        elevation = Math.Clamp(elevation, -1, 1);
        // The disk rises through the horizon. Shadows are off at exactly zero.
        var direct = elevation <= 0 ? Vector3.Zero
            : NoonSun * Smooth(0, 0.12f, elevation) * Transmission(elevation) / Luminance(Zenith);
        var day = Smooth(-0.15f, 0.20f, elevation);
        // Around sunset the bright horizon lights the ground more than the weak sun does.
        var low = Smooth(-0.20f, 0, elevation) * (1 - Smooth(0.02f, 0.35f, elevation));
        var tint = Vector3.Lerp(Vector3.Lerp(NightTint, DayTint, day), LowSunTint, 0.6f * low);
        return (direct, (NightSky + (NoonSky - NightSky) * day + LowSunSky * low) * tint);
    }

    // Share of the sunlight that reaches the ground. The air has the same depth on every planet size.
    private static Vector3 Transmission(float elevation)
    {
        const float radius = ReferenceSky.ReferenceRadius, top = radius + ReferenceSky.AirMeters;
        var along = radius * elevation;
        var length = MathF.Sqrt(along * along + top * top - radius * radius) - along;
        var (rayleigh, aerosol) = (0f, 0f);
        for (var step = 0; step < Steps; step++)
        {
            // Squared steps, because most of the air lies close to the ground.
            var (from, to) = ((float)step / Steps, (step + 1f) / Steps);
            var (start, end) = (from * from * length, to * to * length);
            var way = (start + end) / 2;
            var height = MathF.Sqrt(radius * radius + 2 * along * way + way * way) - radius;
            rayleigh += MathF.Exp(-height / ReferenceSky.RayleighMeters) * (end - start);
            aerosol += MathF.Exp(-height / ReferenceSky.AerosolMeters) * (end - start);
        }
        var depth = rayleigh * ReferenceSky.RayleighLoss + new Vector3(aerosol * ReferenceSky.AerosolLoss);
        return new(MathF.Exp(-depth.X), MathF.Exp(-depth.Y), MathF.Exp(-depth.Z));
    }

    internal static float Luminance(Vector3 color) => Vector3.Dot(color, new(0.2126f, 0.7152f, 0.0722f));

    private static Vector3 Unit(Vector3 color) => color / Luminance(color);

    private static float Smooth(float start, float end, float value)
    {
        var t = Math.Clamp((value - start) / (end - start), 0, 1);
        return t * t * (3 - 2 * t);
    }

    internal static void Verify()
    {
        var (noon, shade) = Evaluate(1);
        Require(noon.X > noon.Y && noon.Y > noon.Z && noon.Z > 0.8f * noon.X, "The sun at noon must be almost white.");
        Require(shade.Z > 1.3f * shade.X && Luminance(noon) is > 2.5f * NoonSky and < 4 * NoonSky, "Shade by day must be blue and clearly darker than sunlight.");
        var evening = Evaluate(0.1f).Direct;
        Require(evening.X > 2 * evening.Z && evening.X < noon.X, "A low sun must be warm and weaker than at noon.");
        Require(Evaluate(0).Direct == Vector3.Zero && Evaluate(-1).Direct == Vector3.Zero, "No sunlight may come from below the horizon.");
        Require(MathF.Abs(Luminance(Evaluate(-1).Ambient) - NightSky) < 1e-5f, "The night changed its brightness.");
        var before = Evaluate(-1);
        for (var step = 1; step <= 4000; step++)
        {
            var after = Evaluate(-1 + step / 2000f);
            Require(Vector3.Distance(before.Direct, after.Direct) < 0.01f && Vector3.Distance(before.Ambient, after.Ambient) < 0.005f,
                "The daylight jumped between two heights of the sun.");
            before = after;
        }

        static void Require(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }
    }
}
