using System.Numerics;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;
using static WorldsYetUnseen.Client.LocalEditReusePreviewProof;

namespace WorldsYetUnseen.Client;

// Follows the view through every step of a flight. There is no renderer.
internal static partial class GameHost
{
    internal static void VerifyFlightView()
    {
        // High mountains have a higher orbit than the low ones on the same radius.
        foreach (var world in new[] { ReferenceWorld.FarHorizon, ReferenceWorld.SummitSea, ReferenceWorld.AlpineSummitSea })
        {
            var planet = new ReferencePlanet(Guid.NewGuid(), 42, world);
            var radius = planet.Descriptor.RadiusMeters;
            var up = Unit(new(.48, .8, .36));
            var (largest, farthest) = (0d, 0d);
            foreach (var course in new PlanetVector[] { new(1, 0, 0), new(0, 0, -1), new(-.3, .2, 1) })
            {
                var heading = Unit(Subtract(course, Scale(up, Dot(up, course))));
                var flight = new ProceduralFlight(radius, Scale(up, radius), heading, planet.OrbitMeters);
                var previous = View(heading);
                while (flight.Phase != ProceduralFlightPhase.FinalApproach)
                {
                    flight.Accept(flight.Propose());
                    var view = View(flight.Heading);
                    largest = Math.Max(largest, Degrees(previous, view));
                    previous = view;
                    // Half the planet around the pad keeps the view that the takeoff heading gives.
                    if (Dot(Unit(flight.State.Position), up) > .2)
                        farthest = Math.Max(farthest, Degrees(View(heading), view));
                }

                Vector3 View(PlanetVector direction) => ProceduralGlobe.ViewBasis(flight.State.Position, direction).Forward;
            }
            Check(largest < .1, $"The view turns by {largest:F2} degrees in one step of a flight.");
            Check(farthest < .1, $"The view near the pad differs by {farthest:F2} degrees from the heading of the takeoff.");
            Console.WriteLine(FormattableString.Invariant(
                $"PASS: the view of a flight over {world} turns by at most {largest:F3} degrees a step and stays the same near the pad. No renderer."));
        }

        static double Degrees(Vector3 first, Vector3 second) =>
            2 * Math.Asin(Math.Min(1, Vector3.Distance(first, second) / 2)) * 180 / Math.PI;
    }
}
