using System.Numerics;
using Groundwork.Rendering;
using Groundwork.Rendering.Celestial;

namespace WorldsYetUnseen.Client;

/// <summary>Earth-reference J2000 presentation for the fictional planet, not target-system astrometry.</summary>
internal static class ReferenceNightSky
{
    internal const string ProfileId = "wyu.reference-night-sky.v3";
    internal static readonly bool Enabled;

    /// <summary>The detailed Milky Way and star field. The original catalogue sky stays selectable for comparisons.</summary>
    internal static readonly RenderCelestialCatalogue Catalogue;

    static ReferenceNightSky()
    {
        Enabled = Environment.GetEnvironmentVariable("WYU_NIGHT_SKY") == "1";
        Catalogue = Environment.GetEnvironmentVariable("WYU_NIGHT_SKY_CATALOGUE") == "1"
            ? RenderCelestialCatalogue.BrightStarsJ2000V1 : RenderCelestialCatalogue.BrightStarsJ2000V2;
    }

    internal static int WriteCredits()
    {
        using var source = typeof(Groundwork.Rendering.D3D12.D3D12Renderer).Assembly
            .GetManifestResourceStream("Celestial.NOTICE.md")
            ?? throw new InvalidDataException("The pinned renderer lacks celestial attribution.");
        using var reader = new StreamReader(source);
        Console.WriteLine(reader.ReadToEnd());
        return 0;
    }

    // Always derive visibility from authored full-night radiance, never an already
    // attenuated profile. The actual canonical eye supplies horizon-up; camera
    // roll, scene exposure and rebase origin do not enter the celestial policy.
    internal static RenderCelestialSky CreateVisible(RenderSky sky, ulong tick, double fraction, bool orbitDemo = false)
    {
        var night = Create(tick, fraction, orbitDemo);
        var elevation = Vector3.Dot(Vector3.Normalize(sky.EyeMeters), sky.SunDirection);
        return CelestialTwilight.Astronomical.TryApply(night, elevation, out var visible)
            ? visible : night with { StarRadiance = 0, BackgroundRadiance = 0 };
    }

    internal static RenderCelestialSky Create(ulong tick, double fraction, bool orbitDemo = false)
    {
        if (!double.IsFinite(fraction) || fraction is < 0 or > 1)
            throw new ArgumentOutOfRangeException(nameof(fraction));
        // Same 36,000-tick presentation day as the reference sun. Modulo before conversion
        // preserves the phase at large ticks. No renderer frame or random seed drives it.
        var dayTick = ((tick % 36_000) + fraction) % 36_000;
        var phase = (float)((dayTick - (orbitDemo ? WorldsYetUnseen.Gameplay.ReferenceWeather.InitialTick : 0))
            * (Math.Tau / 36_000));
        // Authored fictional tilt: celestial north is 23 degrees from the preset's spin axis.
        var fixedOrientation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI / 2 + 23f * (MathF.PI / 180));
        var orientation = orbitDemo
            ? Quaternion.CreateFromAxisAngle(OrbitDemoPreset.SolarAxis, phase) *
                OrbitDemoPreset.SolarAxisAlignment * fixedOrientation
            : Quaternion.CreateFromAxisAngle(Vector3.UnitX, -phase) * fixedOrientation;
        return new(Quaternion.Normalize(orientation), 1f, 1f, Catalogue);
    }
}
