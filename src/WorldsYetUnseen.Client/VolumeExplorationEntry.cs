using System.Numerics;
using Groundwork.Rendering;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    /// <summary>The frame with the glow of a craft that brakes from its orbit.</summary>
    private RenderFrame WithEntryGlow(RenderFrame frame, ProceduralFlight flight) =>
        frame.Scene is { } scene && EntryPlume(flight, Descriptor.RadiusMeters) is { } plume
            ? frame with { Scene = scene with { Plumes = plume } } : frame;

    /// <summary>Hot gas that streams from an arc below the bow past the cabin, or null without a glow.</summary>
    internal static RenderPlumes? EntryPlume(ProceduralFlight flight, double radius)
    {
        // From the eyes of the pilot, who looks down at the ground ahead. The arc lies below the middle of the picture, so the way ahead
        // stays free.
        const int side = 3;
        const float ahead = 20, below = 14, wide = 12;
        // A flight passes twelve steps between two images. At that pace the gas would flicker.
        const double pace = 1d / 12;
        var (place, velocity) = (flight.State.Position, flight.State.Velocity);
        var glow = CraftEntry.Glow(place, velocity, flight.Thrust, radius, PlanetSurfaceWalker.GravityStrength);
        if (glow.Strength == 0)
            return null;
        var up = ProceduralGlobe.Float(Unit(place));
        var course = ProceduralGlobe.Float(Unit(Subtract(velocity, Scale(Unit(place), Dot(velocity, Unit(place))))));
        var right = Vector3.Cross(course, up);
        Span<RenderPlume> streams = stackalloc RenderPlume[2 * side + 1];
        for (var index = 0; index < streams.Length; index++)
        {
            var aside = (index - side) / (float)side;
            var bend = aside * aside;
            // Thin air outside lets the streams widen until they join to one layer.
            streams[index] = new(course * (ahead - 7.2f * bend) - up * (below - 2.5f * bend) + right * (wide * aside),
                Vector3.Normalize(right * (.35f * aside) - course), 5, 1, .08f)
            {
                TemperatureKelvin = glow.TemperatureKelvin - 250 * bend,
                Brightness = 3,
                Thickness = .7f * glow.Strength,
            };
        }
        return new(streams, flight.Tick * PlanetSurfaceWalker.StepSeconds * pace);
    }

    /// <summary>A whole flight glows only while it brakes, and the glow comes and goes softly.</summary>
    internal static void VerifyEntryGlow()
    {
        foreach (var radius in new double[] { ReferencePlanet.RadiusMeters, 2 * ReferencePlanet.RadiusMeters })
        {
            var flight = new ProceduralFlight(radius, new(0, radius + 12, 0), new(1, 0, 0));
            var (last, most, frames) = (0f, 0f, 0);
            while (flight.Phase != ProceduralFlightPhase.FinalApproach)
            {
                var phase = flight.Phase;
                // As many steps as between two images.
                for (var step = 0; step < 12 && flight.Phase == phase; step++)
                    flight.Accept(flight.Propose());
                var plume = EntryPlume(flight, radius);
                var strength = plume is null ? 0 : plume.Plumes[0].Thickness / .7f;
                if (strength > 0 && phase != ProceduralFlightPhase.Brake || Math.Abs(strength - last) > .15f)
                    throw new InvalidOperationException(FormattableString.Invariant($"The glow of {phase} at tick {flight.Tick} went from {last} to {strength}."));
                (last, most, frames) = (strength, Math.Max(most, strength), frames + (strength > 0 ? 1 : 0));
            }
            if (last != 0 || most is < .9f || frames < 60)
                throw new InvalidOperationException(FormattableString.Invariant($"An entry on a planet of {radius} m glows at most {most} in {frames} images."));
            Console.WriteLine(FormattableString.Invariant($"PASS: entry on a planet of {radius:F0} m glows in {frames} images, at most {most:F2}."));
        }
    }
}
