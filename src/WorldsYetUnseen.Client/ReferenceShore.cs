using System.Numerics;
using Groundwork.Rendering;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

/// <summary>Natural ground around the camera, so that the waves of the sea spray where they break on beaches and rocks. A new
/// map takes some milliseconds, so it comes from the background and the last one stays until then. What players dig does not count.</summary>
internal sealed class ReferenceShore
{
    // The engine sprays up to 55 m away, also from a place shortly before the next map.
    internal const int Width = 64;
    internal const float SpacingMeters = 2;
    private const double RefreshMeters = 7;
    // Higher cameras see no spray.
    private const double MaximumEyeMeters = 60;

    private (ReferencePlanet Planet, PlanetVector Place, RenderShore Map)? _known;
    private (ReferencePlanet Planet, PlanetVector Place, Task<RenderShore> Map)? _next;

    /// <summary>The map for this camera, or the last one while a new one is made. Null far above the sea and before the first map.</summary>
    internal RenderShore? Around(ReferencePlanet planet, PlanetVector eye)
    {
        if (_next is { Map.IsCompleted: true } done)
        {
            _next = null;
            _known = (done.Planet, done.Place, done.Map.GetAwaiter().GetResult());
        }
        if (Length(eye) - planet.Descriptor.RadiusMeters > MaximumEyeMeters)
            return null;
        var place = Scale(Unit(eye), planet.Descriptor.RadiusMeters);
        var map = _known is { } known && known.Planet == planet ? known.Map : null;
        if (_next is null && (map is null || Length(Subtract(place, _known!.Value.Place)) > RefreshMeters))
            _next = (planet, place, Task.Run(() => Create(planet, place)));
        return map;
    }

    private static RenderShore Create(ReferencePlanet planet, PlanetVector place)
    {
        var (center, east, heights) = Sample(planet, place);
        return new(center, east, Width, SpacingMeters, heights);
    }

    /// <summary>Heights of the ground over the sea, row after row, around a place at the height of the sea.</summary>
    internal static (PropPoint Center, Vector3 East, float[] Heights) Sample(ReferencePlanet planet, PlanetVector place)
    {
        PropPoint center = new(place.X, place.Y, place.Z);
        var up = ProceduralGlobe.Float(Unit(place));
        var east = Vector3.Normalize(Vector3.Cross(MathF.Abs(up.Y) < .9f ? Vector3.UnitY : Vector3.UnitX, up));
        var heights = new float[Width * Width];
        for (var row = 0; row < Width; row++)
        for (var column = 0; column < Width; column++)
        {
            var point = RenderShore.Place(center, east, Width, SpacingMeters, column, row);
            heights[row * Width + column] = (float)planet.GroundHeight(new(point.X, point.Y, point.Z));
        }
        return (center, east, heights);
    }
}
