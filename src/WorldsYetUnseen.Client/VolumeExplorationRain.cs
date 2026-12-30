using Groundwork.Core;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

/// <summary>Reads resident collision and the committed blocks. It never requests terrain.</summary>
internal readonly struct RainProbe(VolumeStreamingLease terrain, ConstructionCollision? buildings) : IRainProbe
{
    public RainColumn Probe(PlanetVector top, PlanetVector bottom, out double distance)
    {
        distance = 0;
        Span<VolumeRayHit> hits = stackalloc VolumeRayHit[16];
        // The limit counts every triangle of the window, also those that the hierarchy skips. A fine window has up to 75,000.
        var ray = terrain.Raycast(top, bottom, hits, VolumeQueryLimits.Default);
        var range = Length(Subtract(bottom, top));
        var down = Scale(Subtract(bottom, top), 1 / range);
        var covered = ray.Status == VolumeQueryStatus.Contact && ray.Count > 0;
        if (!covered && ray.Status != VolumeQueryStatus.Clear)
            return RainColumn.Unknown;
        // The ray leaves the rock first, so it started inside.
        if (covered && Dot(hits[0].Normal, down) > 0)
            return RainColumn.Covered;
        if (covered)
            distance = hits[0].Distance;
        else if (terrain.Sweep(new(top, top, .001), default).Status is var start && start != VolumeQueryStatus.Clear)
            return start == VolumeQueryStatus.InitialOverlap ? RainColumn.Covered : RainColumn.Unknown;
        if (buildings?.Raycast(top, down, covered ? distance : range) is { } block)
        {
            covered = true;
            distance = block.Distance;
        }
        return covered ? RainColumn.Covered : RainColumn.Open;
    }
}

internal sealed partial class VolumeExploration
{
    internal const int RainColumnsPerTick = 16;
    private const ulong RainWeatherTicks = 15;
    // Full volume takes three quarters of a second, so stepping under a roof does not cut the sound.
    private const float RainLevelStep = 1 / 45f;
    private RainShelter? _rainShelter;
    private ConstructionState? _rainBuildings;
    private ulong _rainRevision, _rainVersion;
    private float _rainLevel;
    private float? _rainStrength;

    private bool RainEnabled => volumeAurora?.PreviewRain == true && _opticalWeather is not null;

    private void ObserveRainAudio(VolumeStreamingCoordinator terrain, PlanetVector foot)
    {
        if (!RainEnabled || _audio is not { } audio) return;
        if (_rainStrength is null || _tick % RainWeatherTicks == 0)
            _rainStrength = ReferenceRain.Strength(_opticalWeather!, Descriptor, foot, _environmentTick, 0);
        var target = _rainStrength is > 0 and var strength ? strength * ReadRainExposure(terrain, foot) : 0;
        _rainLevel += Math.Clamp(target - _rainLevel, -RainLevelStep, RainLevelStep);
        audio.Rain(_rainLevel);
    }

    private float ReadRainExposure(VolumeStreamingCoordinator terrain, PlanetVector foot)
    {
        var shelter = _rainShelter ??= new();
        using var lease = terrain.TryRead();
        if (lease is not null)
        {
            var buildings = ReadInventory()?.Construction is { Blocks.IsEmpty: false } built ? built : null;
            if (_rainRevision != lease.Info.TerrainRevision || !ReferenceEquals(_rainBuildings, buildings))
                (_rainRevision, _rainBuildings, _rainVersion) = (lease.Info.TerrainRevision, buildings, _rainVersion + 1);
            var probe = new RainProbe(lease, buildings is null ? null : Collision(buildings));
            shelter.Update(foot, _rainVersion, RainColumnsPerTick, ref probe);
        }
        return shelter.Exposure(foot);
    }
}
