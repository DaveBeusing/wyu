using System.Numerics;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    // Twelve steps of the flight pass between two images, so the sound closes the gap to a new thrust in a few of them.
    private const float EngineEase = .15f;
    private EngineMix _engineSound;

    /// <summary>Runs once for each image of a flight.</summary>
    private void ObserveFlightAudio(ProceduralFlight flight, PlanetVector heading)
    {
        if (_audio is not { } audio) return;
        var place = flight.State.Position;
        var target = CraftExhaust.Sound(flight.Throttle, CraftExhaust.AirPressure(Length(place) - Descriptor.RadiusMeters,
            reference?.AirScale ?? Descriptor.RadiusMeters / ReferencePlanet.RadiusMeters, OrbitMeters));
        _engineSound = new(Ease(_engineSound.Rumble, target.Rumble), Ease(_engineSound.Roar, target.Roar));
        audio.ObserveListener(new(place, heading, default));
        audio.Cabin();
        audio.Engine(_engineSound);

        static float Ease(float now, float target) => Math.Abs(target - now) < .001f ? target : now + (target - now) * EngineEase;
    }

    private void EndFlightAudio()
    {
        _engineSound = default;
        _audio?.Engine(default);
        SuspendAudio();
    }
}
