using System.Collections.Immutable;
using System.Numerics;
using Groundwork.Rendering;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    private readonly BaseLamps _lamps = new();
    private (ConstructionState Construction, PowerState Power, PlanetVector Origin)? _lampSource;
    private ImmutableArray<RenderLamp> _lampLight = [];

    /// <summary>The lit lamps of the base around a render origin. It allocates only when a lamp, the supply or the origin changes.</summary>
    private ImmutableArray<RenderLamp> VisibleLamps(PlanetVector origin)
    {
        if (ReadInventory() is not { } world)
            return [];
        if (_lampSource is { } source && ReferenceEquals(source.Construction, world.Construction) && ReferenceEquals(source.Power, world.Power) &&
            source.Origin == origin)
            return _lampLight;
        var lit = _lamps.Update(world.Construction, world.Power);
        var light = ImmutableArray.CreateBuilder<RenderLamp>(lit.Length);
        foreach (ref readonly var lamp in lit)
            light.Add(Describe(lamp, origin));
        _lampLight = light.MoveToImmutable();
        _lampSource = (world.Construction, world.Power, origin);
        return _lampLight;
    }

    internal static RenderLamp Describe(in LampLight lamp, PlanetVector origin)
    {
        var rule = lamp.Rule;
        var around = rule.OuterDegrees >= 180;
        return new(ProceduralGlobe.Float(Subtract(lamp.Position, origin)), rule.Color * lamp.Level, rule.RangeMeters)
        {
            // The rules count from the middle of the cone, the engine across all of it.
            ConeDegrees = around ? 0 : 2 * rule.OuterDegrees,
            InnerConeDegrees = around ? 0 : 2 * rule.InnerDegrees,
            Direction = around ? default : Vector3.Normalize(ProceduralGlobe.Float(lamp.Direction)),
            Id = lamp.Id,
            CastsShadow = true,
            ShadowStartMeters = LampRule.BodyMeters,
        };
    }
}
