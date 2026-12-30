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
        Catalogue = Environment.GetEnvironmentVariable("WYU_NIGHT_SKY_CATALOGUE") switch
        {
            "1" => RenderCelestialCatalogue.BrightStarsJ2000V1,
            // Adds nebulae and galaxies. It stays opt-in until its GPU time is measured on hardware.
            "3" => RenderCelestialCatalogue.BrightStarsJ2000V3,
            _ => RenderCelestialCatalogue.BrightStarsJ2000V2,
        };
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

    /// <summary>Direction to the galactic plane at the given elevation, on the side that is closer to the galactic
    /// centre. A plane that stays lower yields its highest point.</summary>
    internal static Vector3 GalacticPlaneView(Vector3 up, ulong tick, float elevation)
    {
        var rotation = Create(tick, 0).CelestialToPlanet;
        var pole = Vector3.Normalize(Vector3.Transform(new(-0.8676661f, 0.4559838f, 0.1980764f), rotation));
        var centre = Vector3.Transform(new(-0.0548756f, -0.4838350f, 0.8734371f), rotation);
        var rising = up - pole * Vector3.Dot(pole, up);
        var height = rising.Length();
        // The horizon can coincide with the plane. Every direction then has elevation zero.
        if (height < 1e-4f) return Vector3.Normalize(centre - up * Vector3.Dot(up, centre));
        var highest = rising / height;
        var level = Vector3.Cross(pole, highest);
        if (Vector3.Dot(level, centre) < 0) level = -level;
        var share = MathF.Min(MathF.Sin(elevation) / height, 1);
        return Vector3.Normalize(share * highest + MathF.Sqrt(1 - share * share) * level);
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
