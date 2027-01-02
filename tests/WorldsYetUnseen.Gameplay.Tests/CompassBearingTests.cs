using System.Globalization;
using Groundwork.Voxels;
using WorldsYetUnseen.Client;
using WorldsYetUnseen.Interface;

namespace WorldsYetUnseen.Gameplay.Tests;

/// <summary>The compass calculates its own angles, because it follows the camera of each frame. They must match the text of the
/// game and the sky of the planet.</summary>
internal static class CompassBearingTests
{
    internal static void CompassAgreesWithTheBearingInWords()
    {
        var random = new Random(489);
        for (var round = 0; round < 2_000; round++)
        {
            var foot = FlightVector.Scale(FlightVector.Unit(Next()), 4_000 + 100 * random.NextDouble());
            var target = FlightVector.Add(foot, FlightVector.Scale(Next(), 600));
            var view = Next();
            var expected = PlanetBearing.Measure(foot, target, () => view)!.Value;
            var marker = new CompassBearing(Point(foot), Point(view)).Measure("Target", Point(target));
            var words = string.Create(CultureInfo.InvariantCulture, $"Bearing {marker.Degrees:+0;-0;0}° ");
            Check(expected.Direction!.StartsWith(words, StringComparison.Ordinal) && marker.Meters == expected.Distance && marker.Altitude == expected.Altitude,
                $"{marker} is not {expected}");
        }

        PlanetVector Next() => new(random.NextDouble() * 2 - 1, random.NextDouble() * 2 - 1, random.NextDouble() * 2 - 1);
    }

    internal static void TheSunRisesInTheEast()
    {
        // The first and the last light at a place on the equator and at one halfway to each pole.
        foreach (var place in new PlanetVector[] { new(0, 0, 4_000), new(2_800, 0, 2_800), new(-2_800, 2_800, 0) })
        {
            var up = FlightVector.Unit(place);
            double Height(ulong tick) => ReferenceWeather.SunDirection(tick % 36_000) is var sun ? up.X * sun.X + up.Y * sun.Y + up.Z * sun.Z : 0;
            for (ulong tick = 0; tick < 36_000; tick += 10)
            {
                if (Height(tick) < 0 == Height(tick + 10) < 0)
                    continue;
                var sun = ReferenceWeather.SunDirection(tick);
                var heading = new CompassBearing(Point(place), new(sun.X, sun.Y, sun.Z)).Heading!.Value;
                var expected = Height(tick) < 0 ? 90 : 270;
                Check(Math.Abs(heading - expected) < 1, $"The sun crosses the horizon at {heading}, not at {expected}");
            }
        }
    }

    private static GlobePoint Point(PlanetVector vector) => new(vector.X, vector.Y, vector.Z);

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
