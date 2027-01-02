using System.Collections.Immutable;
using System.Numerics;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Gameplay;

/// <param name="Watts">Use while the lamp is on.</param>
/// <param name="Color">Linear light in one metre distance at full power, in the scale of the sunlight.</param>
/// <param name="RangeMeters">The light ends here.</param>
/// <param name="InnerDegrees">Full light up to this angle from the direction of the lamp.</param>
/// <param name="OuterDegrees">No light beyond this angle. 180 shines all around.</param>
/// <param name="Source">Place of the light in the block before it is turned, in metres from its middle.</param>
public sealed record LampRule(int Watts, Vector3 Color, float RangeMeters, float InnerDegrees, float OuterDegrees, PlanetVector Source)
{
    /// <summary>The head of a lamp ends nearer to its light than this, in every orientation, so it must not cast a shadow.</summary>
    public const float BodyMeters = 0.22f;
}

/// <summary>Starting values of both lamps. Only their building costs stand elsewhere, in <see cref="ConstructionBlocks"/>.</summary>
public static class LampRules
{
    private static readonly Vector3 WarmWhite = new(1, 0.78f, 0.52f);

    /// <summary>Shines away from the surface that it hangs on.</summary>
    public static LampRule Wall { get; } = new(100, WarmWhite * 2, 10, 45, 65, new(0, 0, 0.1));

    /// <summary>Shines all around from its head.</summary>
    public static LampRule Floor { get; } = new(200, WarmWhite * 3, 12, 180, 180, new(0, 0.75, 0));

    /// <summary>The values of a lamp, or null for every other device.</summary>
    public static LampRule? Of(PowerDeviceKind kind) => kind switch
    {
        PowerDeviceKind.WallLamp => Wall,
        PowerDeviceKind.FloorLamp => Floor,
        _ => null
    };
}

/// <summary>A lamp that gives light.</summary>
/// <param name="Id">Block of the lamp.</param>
/// <param name="Position">Place of the light on the planet in metres.</param>
/// <param name="Direction">Middle of the light cone, of length one.</param>
/// <param name="Level">Part of the full light, above 0 and up to 1.</param>
public readonly record struct LampLight(uint Id, PlanetVector Position, PlanetVector Direction, float Level, LampRule Rule);

/// <summary>
/// The light of all lamps of a world. It only follows the state: a lamp is as bright as the share of its use that the
/// network supplies. An unchanged world costs nothing, and a supply that moves on costs one reading.
/// </summary>
public sealed class BaseLamps
{
    private ConstructionState? _construction;
    private PowerState? _power;
    private LampLight[] _lamps = [];
    private LampLight[] _lit = [];
    private int _count;

    /// <summary>Lamps with light, always in the order of their IDs. The span is valid until the next call.</summary>
    public ReadOnlySpan<LampLight> Update(ConstructionState construction, PowerState power)
    {
        ArgumentNullException.ThrowIfNull(construction);
        ArgumentNullException.ThrowIfNull(power);
        var moved = !ReferenceEquals(_construction, construction);
        if (!moved && ReferenceEquals(_power, power))
            return _lit.AsSpan(0, _count);
        if (moved)
        {
            _lamps = [.. Place(construction)];
            _lit = new LampLight[_lamps.Length];
        }
        (_construction, _power) = (construction, power);
        _count = 0;
        if (_lamps.Length == 0)
            return [];
        var flows = PowerGrid.Read(power).Devices;
        foreach (var lamp in _lamps)
        {
            if (power.DeviceIndex(lamp.Id) is >= 0 and var index && LevelOf(power.Devices[index], flows[index]) is > 0 and var level)
                _lit[_count++] = lamp with { Level = level };
        }
        return _lit.AsSpan(0, _count);
    }

    /// <summary>Part of the full light from 0 to 1.</summary>
    public static float LevelOf(in PowerDevice device, in PowerFlow flow) =>
        LampRules.Of(device.Kind) is { } rule ? -flow.Watts / (float)rule.Watts : 0;

    private static IEnumerable<LampLight> Place(ConstructionState construction)
    {
        foreach (var block in construction.Blocks)
        {
            if (!ConstructionBlocks.TryGet(block.Type, out var definition) || definition.Device is not { } kind || LampRules.Of(kind) is not { } rule ||
                !construction.TryGetAnchor(block.AnchorId, out var anchor))
                continue;
            var box = block.Box(anchor);
            yield return new(block.Id, ConstructionMath.Add(box.Center, Turn(rule.Source)), Turn(new(0, 0, 1)), 0, rule);

            // The axes of the box are those of the grid. Like its model, a lamp that does not hang always stands upright.
            PlanetVector Turn(PlanetVector value)
            {
                var (x, y, z) = definition.Hangs ? ConstructionOrientation.Transform(block.Orientation, value) : value;
                return ConstructionMath.Add(ConstructionMath.Scale(box.XAxis, x), ConstructionMath.Add(ConstructionMath.Scale(box.YAxis, y), ConstructionMath.Scale(box.ZAxis, z)));
            }
        }
    }
}
