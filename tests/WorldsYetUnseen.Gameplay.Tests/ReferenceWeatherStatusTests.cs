using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay.Tests;

internal static class ReferenceWeatherStatusTests
{
    private static readonly PlanetVector Ground = new(0, ReferencePlanet.RadiusMeters, 0);

    internal static void DenseFogHidesTheTerrainEdge()
    {
        foreach (var seed in new ulong[] { 42, 478, 20261111 })
        foreach (var tick in new ulong[] { 0, 9_000, 27_000 })
        {
            var regional = Weather(seed).Evaluate(Ground, tick);
            var dense = ReferenceWeatherStatus.Apply(regional, true, 0, 0);
            Check(ReferenceWeatherStatus.FogAmount(dense, 64) >= .95f, "Dense fog leaves the terrain edge visible.");
            Check(ReferenceWeatherStatus.FogAmount(dense, 20) is > .2f and < .5f, "Dense fog hides the ground nearby or does not show there.");
            Check(dense.Tint == regional.Tint && dense.Sky == regional.Sky, "Dense fog changed the light.");
            Check(ReferenceWeatherStatus.FogAmount(ReferenceWeatherStatus.Apply(regional, false, 0, 0), 1000) == 0, "Clear weather keeps fog.");
            Check(ReferenceWeatherStatus.Apply(regional, null, 0, 0) == regional, "Regional weather was changed.");
        }

        // The eye is 1.65 m above the ground. High ground must not thin out the fog, and the handoff stays clear.
        var weather = Weather(42).Evaluate(Ground, 9_000);
        foreach (var ground in new double[] { -20, 10, 32, 44, 50, 60, 62 })
        {
            Check(ReferenceWeatherStatus.FogAmount(ReferenceWeatherStatus.Apply(weather, true, ground + 1.65, ground), 64) >= .95f,
                $"Dense fog is thin on ground at {ground} m.");
            var last = 1f;
            for (var altitude = ground; altitude <= 80; altitude++)
            {
                var opacity = ReferenceWeatherStatus.Apply(weather, true, altitude, ground).FogOpacity;
                Check(opacity <= last, "Dense fog grows with altitude.");
                Check(altitude < 72 || opacity == 0, "Dense fog reaches the orbital handoff.");
                last = opacity;
            }
        }
    }

    /// <summary>The start of this world lies at about 44 m.</summary>
    internal static void DenseFogStaysThickAtHighStarts()
    {
        var planet = new ReferencePlanet(new("aa0567e4-de48-416b-a55d-e21caf4fef6a"), 20261111);
        var foot = planet.FindSpawnCandidates().First();
        var radius = Math.Sqrt(foot.X * foot.X + foot.Y * foot.Y + foot.Z * foot.Z);
        var ground = planet.Field.SampleLandform(planet.Descriptor.SampleAt(foot).Vertex).Elevation / (double)PlanetDensityField.UnitsPerCell;
        var altitude = radius - ReferencePlanet.RadiusMeters;
        Check(altitude > 40 && Math.Abs(ground - altitude) < 2, $"The start lies at {altitude:F1} m, the ground at {ground:F1} m.");
        var dense = ReferenceWeatherStatus.Apply(new ReferenceWeather(planet).Evaluate(foot, 9_000), true, altitude + 1.65, ground);
        Check(ReferenceWeatherStatus.FogAmount(dense, 64) >= .95f, "Dense fog is thin at a high start.");
    }

    internal static void StatusNamesTheActiveChoice()
    {
        var regional = Weather(42).Evaluate(Ground, 9_000);
        string Text(bool? fog, ulong tick) =>
            ReferenceWeatherStatus.Describe(ReferenceWeatherStatus.Apply(regional, fog, 0, 0), fog, tick);
        Equal(Text(true, 9_000), "Dense fog (test) · fog 96% at 60 m · clock 12:00");
        Equal(Text(false, 27_000), "Clear (test) · fog 0% at 60 m · clock 00:00");
        Equal(Text(false, 36_000), "Clear (test) · fog 0% at 60 m · clock 06:00");
        Equal(Text(false, 35_999), "Clear (test) · fog 0% at 60 m · clock 05:59");
        Check(Text(null, 9_000).StartsWith("Regional weather · fog ", StringComparison.Ordinal), "Regional weather is not named.");
    }

    private static ReferenceWeather Weather(ulong seed) => new(new(new("aa0567e4-de48-416b-a55d-e21caf4fef6a"), seed));

    private static void Equal(string actual, string expected) => Check(actual == expected, $"Unexpected status: {actual}");

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
