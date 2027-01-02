using System.Numerics;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;
using Groundwork.Rendering.Optics;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

/// <summary>Reads resident collision and the committed blocks. It never requests terrain.</summary>
internal readonly struct RainProbe(VolumeStreamingLease terrain, ConstructionCollision? buildings) : IRainProbe
{
    // The window reaches 48 to 80 metres above the player. A ray that starts outside costs next to nothing.
    private const double LowerStartMeters = 12;

    public RainColumn Probe(PlanetVector top, PlanetVector bottom, out double distance)
    {
        distance = 0;
        Span<VolumeRayHit> hits = stackalloc VolumeRayHit[32];
        var range = Length(Subtract(bottom, top));
        var down = Scale(Subtract(bottom, top), 1 / range);
        // The limit counts every triangle of the window, also those that the hierarchy skips. A fine window has up to 75,000.
        var ray = terrain.Raycast(top, bottom, hits, VolumeQueryLimits.Default);
        // Start at the highest place that is loaded.
        var start = top;
        while (ray.Status == VolumeQueryStatus.CoverageUnavailable && distance + LowerStartMeters <= range - RainShelter.ProbeBelow)
        {
            distance += LowerStartMeters;
            start = Add(top, Scale(down, distance));
            ray = terrain.Raycast(start, bottom, hits, VolumeQueryLimits.Default);
        }
        var covered = ray.Status == VolumeQueryStatus.Contact && ray.Count > 0;
        if (!covered && ray.Status != VolumeQueryStatus.Clear)
            return RainColumn.Unknown;
        // The ray leaves the rock first, so it started inside.
        if (covered && Dot(hits[0].Normal, down) > 0)
            return RainColumn.Covered;
        if (covered)
            distance += hits[0].Distance;
        else if (terrain.Sweep(new(start, start, .001), default).Status is var inside && inside != VolumeQueryStatus.Clear)
            return inside == VolumeQueryStatus.InitialOverlap ? RainColumn.Covered : RainColumn.Unknown;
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
    // The weather is read four times a second. This closes the gap to the new value within about a second.
    private const float RainEase = 1f / RainWeatherTicks;
    private const float RainSettled = .001f;
    private RainShelter? _rainShelter;
    private ConstructionCollision? _rainBuildings;
    private RenderRainGround? _rainGround;
    private RenderRainGround? _snowGroundMap;
    private ConstructionCollision? _snowGroundBuildings;
    private bool _snowGroundClear;
    private bool _snowGroundWaterClear;
    private bool _snowGroundDepositsClear;
    private VolumePublicationInfo _snowGroundDepositView;
    private ulong _rainRevision, _rainVersion, _rainGroundRevision, _rainTick;
    // One strength for the picture and the sound. The level also counts what keeps the rain off.
    private float _rainFall, _rainLevel;
    // Frozen part of what falls, from 0 to 1. It follows the air and moves as slowly as the strength.
    private float _rainSnow, _rainSnowTarget;
    private float? _rainStrength;
    // Rain wets the ground. WYU_WET_GROUND=off before the start leaves it dry.
    private bool _wetGround = Environment.GetEnvironmentVariable("WYU_WET_GROUND") != "off";
    // Null while the picture shows no wet ground. The next look then reads the weather of the last minutes.
    private float? _groundWet;
    // Share of wet ground that the picture shows, and where it moves to. See OpenGround.
    private float _groundOpen, _groundOpenTarget;
    private ulong _groundOpenRevision, _groundLook;
    private PlanetVector _rainFoot;
    private const float GroundOpenStep = 1 / 120f;
    // The map of a new place fills within this time, and the share follows it at once.
    private const ulong GroundLookTicks = 45;
    // No craft goes this far in one tick, so the player was put somewhere else.
    private const double RainJumpMeters = 32;

    // The weather clock moves by one with each observed tick. After a flight it has moved on without anyone looking.
    private bool RainIsCurrent => _environmentTick - _rainTick <= 1;

    private bool RainEnabled => volumeAurora?.PreviewRain == true && _opticalWeather is not null;

    /// <summary>Runs once for each committed tick, with or without a sound device.</summary>
    private void ObserveRain(VolumeStreamingCoordinator terrain, PlanetVector foot)
    {
        if (!RainEnabled) return;
        if (!RainIsCurrent) (_rainStrength, _rainLevel, _groundWet) = (null, 0, null);
        _rainTick = _environmentTick;
        var first = _rainStrength is null;
        // The ground of another place had other weather.
        var jumped = Length(Subtract(foot, _rainFoot)) > RainJumpMeters;
        _rainFoot = foot;
        if (jumped) _groundWet = null;
        if (first || jumped || _tick % RainWeatherTicks == 0)
        {
            _rainStrength = ReferenceRain.Strength(_opticalWeather!, Descriptor, foot, _environmentTick, 0);
            _rainSnowTarget = (float)ReferenceSnowfall.Share(reference!, foot, _environmentTick, _rainStrength.Value);
            if (_groundWet is null) _groundLook = _environmentTick;
            _groundWet = !_wetGround ? null :
                _groundWet is { } wet ? ReferenceWetGround.Step(wet, _rainStrength.Value * (1 - _rainSnowTarget), RainWeatherTicks) :
                ReferenceWetGround.Evaluate(_opticalWeather!, reference!, foot, _environmentTick);
        }
        var gap = _rainStrength!.Value - _rainFall;
        _rainFall = first || Math.Abs(gap) < RainSettled ? _rainStrength.Value : _rainFall + gap * RainEase;
        var change = _rainSnowTarget - _rainSnow;
        _rainSnow = first || Math.Abs(change) < RainSettled ? _rainSnowTarget : _rainSnow + change * RainEase;
        if (_rainFall > 0 || _groundWet > 0 || _thunder?.Pending == true) UpdateRainShelter(terrain, foot);
        if (_groundWet is not null) FollowOpenGround(foot);
        if (_audio is null) return;
        // Snow falls without a sound.
        var target = _rainFall > 0 ? _rainFall * (1 - _rainSnow) * _rainShelter!.Exposure(foot) : 0;
        if (IsUnderWater(foot)) target = 0;
        _rainLevel += Math.Clamp(target - _rainLevel, -RainLevelStep, RainLevelStep);
    }

    private void UpdateRainShelter(VolumeStreamingCoordinator terrain, PlanetVector foot)
    {
        var shelter = _rainShelter ??= new();
        using var lease = terrain.TryRead();
        if (lease is null)
        {
            _snowGroundDepositsClear = false;
            _snowGroundDepositView = default;
            return;
        }
        if (reference?.Climate is not null && _snowGroundDepositView != lease.Info)
        {
            _snowGroundDepositView = lease.Info;
            _snowGroundDepositsClear = SnowGroundKeepsDepositsBare(lease);
        }
        var buildings = Obstacles(ReadInventory()?.Construction);
        if (_rainRevision != lease.Info.TerrainRevision || !ReferenceEquals(_rainBuildings, buildings))
            (_rainRevision, _rainBuildings, _rainVersion) = (lease.Info.TerrainRevision, buildings, _rainVersion + 1);
        var probe = new RainProbe(lease, buildings);
        shelter.Update(foot, _rainVersion, RainColumnsPerTick, ref probe);
    }

    /// <summary>The rain that the player hears, as drops around the camera. Null keeps the picture as it was.</summary>
    private RenderRain? VisibleRain(in VolumeCamera camera, (ulong Tick, double Fraction) clock)
    {
        var wet = _groundWet ?? 0;
        // Drops need the clouds that they fall from. Wet ground stays after them.
        if (!RainEnabled || !RainIsCurrent || _rainFall <= 0 && wet <= 0 || _rainShelter is not { } shelter || camera.Sky?.CloudLighting is not { } light ||
            WaterDepth(camera.Position) > 0 || shelter.Locate(camera.Position) is not { } eye)
            return null;
        const double limit = RenderRain.MaximumEyeMeters;
        var seconds = (clock.Tick + clock.Fraction) / 60;
        if (Math.Abs(eye.East) > limit || Math.Abs(eye.North) > limit || Math.Abs(eye.Up) > limit || seconds > RenderRain.MaximumSeconds)
            return null;
        if (_rainGround is null || _rainGroundRevision != shelter.Revision)
        {
            Span<float> tops = stackalloc float[RainShelter.Columns];
            var (x, y) = shelter.ReadTops(tops);
            (_rainGround, _rainGroundRevision) = (new(x, y, tops), shelter.Revision);
            _snowGroundWaterClear = reference?.Climate is not null && SnowGroundWaterClear(camera.Position, eye, shelter, x, y, tops);
        }
        return new(_rainFall, ToVector3(shelter.East), ToVector3(shelter.Up), new((float)eye.East, (float)eye.North, (float)eye.Up),
            seconds, Vector3.Lerp(DropLight(light), FlakeLight(camera, DropLight(light)), _rainSnow), _rainGround)
        {
            Snow = _rainSnow,
            GroundSnow = reference?.Climate is not null && _snowGroundWaterClear && _snowGroundDepositsClear &&
                _snowGroundDepositView == _published && SnowGroundClear(camera.Position, eye, shelter) ? 1 : 0,
            // Falling snow covers the puddles.
            GroundWet = wet * (1 - _rainSnow) * _groundOpen,
        };

        static Vector3 ToVector3(PlanetVector value) => new((float)value.X, (float)value.Y, (float)value.Z);
    }

    private void FollowOpenGround(PlanetVector foot)
    {
        if (_rainShelter is not { } shelter || shelter.Locate(foot) is not { } place) return;
        if (_groundOpenRevision != shelter.Revision)
        {
            _groundOpenRevision = shelter.Revision;
            Span<float> tops = stackalloc float[RainShelter.Columns];
            shelter.ReadTops(tops);
            _groundOpenTarget = OpenGround(tops, (float)place.Up + 1);
        }
        _groundOpen = _environmentTick - _groundLook < GroundLookTicks ? _groundOpenTarget :
            _groundOpen + Math.Clamp(_groundOpenTarget - _groundOpen, -GroundOpenStep, GroundOpenStep);
    }

    // The renderer takes all ground beyond the map for open. In a cave every column of the map has a roof, so nothing there is wet.
    // The first open columns at the mouth of a cave turn the land outside wet, over two seconds.
    private static float OpenGround(ReadOnlySpan<float> tops, float height)
    {
        var open = 0;
        foreach (var top in tops)
            if (top <= height + 1)
                open++;
        return Math.Min(1, open / (float)RainShelter.Width);
    }

    private static bool SnowGroundKeepsDepositsBare(VolumeStreamingLease lease)
    {
        // Inspect only existing mesh data, once per publication. No generator/streaming query is needed.
        foreach (var mesh in lease.Meshes)
            foreach (var triangle in mesh.Triangles)
                if (ReferencePlanet.IsDeposit(triangle.A.Material) || ReferencePlanet.IsDeposit(triangle.B.Material) ||
                    ReferencePlanet.IsDeposit(triangle.C.Material))
                    return false;
        return true;
    }

    private bool SnowGroundWaterClear(PlanetVector position, (double East, double North, double Up) eye,
        RainShelter shelter, int minimumX, int minimumY, ReadOnlySpan<float> tops)
    {
        var up = shelter.Up;
        var originHeight = Dot(position, up) - eye.Up - Descriptor.RadiusMeters;
        // The shader can reach 0.75 m below the centimetre-encoded top. Projection on up is a radial lower bound.
        foreach (var top in tops)
            if (float.IsFinite(top) && originHeight + top <= .8)
                return false;
        var north = CraftPose.Cross(up, shelter.East);
        var center = Add(position, Add(Scale(shelter.East, minimumX + RenderRainGround.Width / 2d - eye.East),
            Add(Scale(north, minimumY + RenderRainGround.Width / 2d - eye.North), Scale(up, -eye.Up))));
        Span<PlanetLake> lake = stackalloc PlanetLake[1];
        // Covers the map diagonal and projection back to the sphere after shelter-anchor drift and height changes.
        return planet.FindLakes(center, WindowLakeMeters, lake) == 0;
    }

    // The metre-wide height samples cannot distinguish a low roof from the ground below it.
    // Conservatively keep this local map unchanged while construction intersects its columns.
    private bool SnowGroundClear(PlanetVector position, (double East, double North, double Up) eye, RainShelter shelter)
    {
        if (ReferenceEquals(_snowGroundMap, _rainGround) && ReferenceEquals(_snowGroundBuildings, _rainBuildings))
            return _snowGroundClear;
        _snowGroundMap = _rainGround;
        _snowGroundBuildings = _rainBuildings;
        if (_rainBuildings is null)
            return _snowGroundClear = true;
        var east = shelter.East;
        var up = shelter.Up;
        var north = CraftPose.Cross(up, east);
        var center = Add(position, Add(Scale(east, _rainGround!.MinimumX + RenderRainGround.Width / 2d - eye.East),
            Add(Scale(north, _rainGround.MinimumY + RenderRainGround.Width / 2d - eye.North), Scale(up, -eye.Up))));
        const double margin = .5;
        var half = RenderRainGround.Width / 2d + margin;
        var columns = new ConstructionBox(center, east, north, up, new(half, half, RenderRainGround.MaximumHeightMeters + margin));
        return _snowGroundClear = !_rainBuildings.Intersects(columns);
    }

    /// <summary>A drop gathers the light of the sky and the clouds around it. A quarter of the sunlight that enters the
    /// clouds is close to the brightness of a rain deck from below, by day and at night.</summary>
    internal static Vector3 DropLight(CloudIllumination light) => (.25f * light.SunRadiance + light.SkyRadiance) / (4 * MathF.PI);

    /// <summary>A flake is as white as fresh snow, so it takes at least the light that level ground takes. The ground gets
    /// more light at night than the clouds do. With the light of a drop, flakes would look black in front of it.</summary>
    internal static Vector3 FlakeLight(in VolumeCamera camera, Vector3 drop)
    {
        var up = Vector3.Normalize(ProceduralGlobe.Float(camera.Position));
        var ground = camera.Sunlight is { } sun
            ? sun.Ambient + Math.Max(0, Vector3.Dot(up, sun.Direction)) * sun.Direct
            : new(camera.Tint.X, camera.Tint.Y, camera.Tint.Z);
        return Vector3.Max(drop, ground);
    }
}
