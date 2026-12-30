using System.Globalization;

namespace WorldsYetUnseen.Gameplay;

/// <summary>Dense fog of the test actions, and a short text about the weather and the clock that are shown now.</summary>
public static class ReferenceWeatherStatus
{
    /// <summary>Terrain around the walker ends about 64 m away. Fog must close before that to be visible at all.</summary>
    public const float DenseFogEnd = 60;
    private const float DenseFogStart = 2;
    private const float DenseFogOpacity = .96f;
    private const ulong DayTicks = 36_000;
    private const ulong SixOClock = 6 * 60;

    /// <summary>Applies the fog choice of the test actions: dense, none, or the regional weather for null.
    /// Dense fog fades above 32 m and ends at 72 m, like regional fog.</summary>
    public static ReferenceAtmosphere Apply(ReferenceAtmosphere weather, bool? fog, double altitude) => fog switch
    {
        true => weather with
        {
            FogOpacity = DenseFogOpacity * (float)Math.Clamp((72 - altitude) / 40, 0, 1),
            FogStart = DenseFogStart,
            FogEnd = DenseFogEnd,
        },
        false => weather with { FogOpacity = 0 },
        null => weather,
    };

    /// <summary>Share of the fog colour at a view depth, with the same linear ramp as the terrain shader.</summary>
    public static float FogAmount(ReferenceAtmosphere atmosphere, float depth) =>
        atmosphere.FogOpacity * Math.Clamp((depth - atmosphere.FogStart) / (atmosphere.FogEnd - atmosphere.FogStart), 0, 1);

    /// <summary>For example "Dense fog (test) · fog 96% at 60 m · clock 12:00".</summary>
    public static string Describe(ReferenceAtmosphere atmosphere, bool? fog, ulong clockTick)
    {
        var name = fog switch { true => "Dense fog (test)", false => "Clear (test)", null => "Regional weather" };
        var share = FogAmount(atmosphere, DenseFogEnd);
        // The clock starts at sunrise on the face where new worlds begin.
        var minutes = (clockTick % DayTicks * (24 * 60) / DayTicks + SixOClock) % (24 * 60);
        return string.Create(CultureInfo.InvariantCulture,
            $"{name} · fog {share * 100:0}% at {DenseFogEnd:0} m · clock {minutes / 60:00}:{minutes % 60:00}");
    }
}
