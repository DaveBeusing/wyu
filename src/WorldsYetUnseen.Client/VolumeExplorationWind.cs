using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    // The wind is read as often as the rain, and it closes the gap to a new value within about a second.
    private const ulong WindTicks = 15;
    private const float WindEase = 1f / WindTicks;
    private ReferenceWind? _windRules;
    private ulong _windTick;
    private float _windTarget, _windStrength, _windShelter = 1, _windOpen = 1, _windLevel;

    /// <summary>Runs once for each committed tick. So far only the sound needs it.</summary>
    private void ObserveWind(VolumeStreamingCoordinator terrain, PlanetVector foot)
    {
        if (_audio is null || _opticalWeather is null) return;
        _windRules ??= new(reference!);
        // After a flight the weather has moved on without anyone listening.
        var first = _environmentTick - _windTick > 1;
        _windTick = _environmentTick;
        // Weather and roof take turns, which halves the longest tick.
        if (first || _tick % WindTicks == 0)
            _windTarget = _windRules.Evaluate(foot, _environmentTick,
                (float)ReferenceCloudWeather.EvaluateCloudiness(_opticalWeather, foot, _environmentTick, 0)).Strength;
        if (first || _tick % WindTicks == WindTicks / 2)
            _windShelter = WindShelter(terrain, foot) ?? _windShelter;
        _windStrength = first ? _windTarget : _windStrength + (_windTarget - _windStrength) * WindEase;
        _windOpen = first ? _windShelter : _windOpen + (_windShelter - _windOpen) * WindEase;
        _windLevel = IsUnderWater(foot) ? 0 : _windStrength * _windOpen * ReferenceWind.Gust(foot, _windRules.Travel(_environmentTick));
    }

    /// <summary>1 in the open, less under a low roof and nothing deep below the ground. Null while the place is not loaded.</summary>
    private float? WindShelter(VolumeStreamingCoordinator terrain, PlanetVector foot)
    {
        using var lease = terrain.TryRead();
        if (lease is null) return null;
        var up = Unit(foot);
        // The look ends above the knees, so the ground below the player is no roof.
        return new RainProbe(lease, Obstacles(ReadInventory()?.Construction))
            .Probe(Add(foot, Scale(up, RainShelter.ProbeAbove)), Add(foot, Scale(up, .6)), out var distance) switch
        {
            RainColumn.Open => 1,
            RainColumn.Covered => .4f * Math.Clamp(1 - (float)(RainShelter.ProbeAbove - distance - 3) / 12, 0, 1),
            _ => null,
        };
    }
}
