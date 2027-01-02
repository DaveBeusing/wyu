using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    // Covers the farthest visible ground in more than 90 % of the surveyed directions.
    private const double DistantTerrainRangeMeters = 400;
    // Flights near the ground see farther. The hills must reach the horizon up to the change to the globe,
    // or the horizon jumps there.
    private const double FlightDistantTerrainRangeMeters = 800;
    // Summit Sea has a farther horizon and higher mountains. This is the largest range of the engine.
    private const double SummitFlightDistantTerrainRangeMeters = PlanetDistantTerrain.MaximumRangeCells;
    // High mountains show from several kilometres away, so the ground continues to the horizon. Together with the sheet and
    // the near window it fits the memory of one terrain generation.
    private const int SheetTriangles = 45_000, HorizonTriangles = 160_000;
    // Behind the farthest ground that can rise over the horizon.
    private const float HorizonFarPlane = 24_000;
    // The support radius of a load without a flight.
    private const int WalkSupportCells = 8;
    private DistantGround? _distantTerrain;
    private ReferenceBiomes? _distantBiomes;
    // Keeps the far ground between windows.
    private PlanetHorizon? _horizon;
    private DistantTerrainAhead? _distantAhead;

    /// <summary>The generated ground around a window, and the same ground with the color and the height of its forests. Lakes need the first,
    /// pictures show the second.</summary>
    private sealed record DistantGround(PlanetDistantTerrain Ground, PlanetDistantTerrain Drawn);

    private sealed record DistantTerrainAhead(LatticeBrick Minimum, int Width, double RangeMeters, Task<DistantGround> Build);

    private bool DrawsDistantTerrain => volumeAurora?.PreviewDistantTerrain == true && reference is not null;

    // The composite shows haze only where a depth lies surely in front of the far plane. With a near plane of 8 cm it is
    // no longer sure near the far plane: at 920 m, hills beyond 580 m stayed without haze. Three times the farthest hills
    // is enough on both worlds.
    private float DistantTerrainFarPlane => reference?.HasHighMountains == true ? HorizonFarPlane : 3 * (float)FlightDistantTerrainRange(reference);
    private float NearViewFarPlane => DrawsDistantTerrain ? DistantTerrainFarPlane : 150;
    private float FlightViewFarPlane => DrawsDistantTerrain ? DistantTerrainFarPlane : 210;

    private double DistantTerrainRange(int supportCells) => supportCells >= LandingFootprint.SupportCells
        ? FlightDistantTerrainRange(reference) : DistantTerrainRangeMeters;

    internal static double FlightDistantTerrainRange(ReferencePlanet? planet) => planet?.HasSea == true
        ? SummitFlightDistantTerrainRangeMeters : FlightDistantTerrainRangeMeters;

    /// <summary>Builds the drawn hills around a terrain window beside its terrain work, or reuses them for the same window.</summary>
    private Task<DistantGround>? PrepareDistantTerrain(VolumeStreamingSelection selection, int supportCells,
        CancellationToken token)
    {
        if (!DrawsDistantTerrain)
            return null;
        _ = Props?.PrepareDistant(selection, token);
        var range = DistantTerrainRange(supportCells);
        return _distantTerrain is { } current && current.Ground.RangeMeters >= range &&
            current.Ground.Surrounds(Descriptor, selection.Minimum, selection.Width)
            ? Task.FromResult(current)
            : BuildDistantTerrain(selection, range, token);
    }

    /// <summary>Builds the hills of the next terrain window and their trees and rocks while the player walks. It keeps at most one window.</summary>
    private void PrepareDistantAhead(VolumeStreamingSelection selection, CancellationToken token)
    {
        if (MeasureR09 || !DrawsDistantTerrain)
            return;
        Props?.PrepareDistantAhead(selection, token);
        if (_distantTerrain?.Ground.Surrounds(Descriptor, selection.Minimum, selection.Width) == true)
            return;
        var range = DistantTerrainRange(WalkSupportCells);
        _distantAhead = new(selection.Minimum, selection.Width, range, BuildDistantTerrain(selection, range, token));
    }

    // A load that comes before the hills are finished waits for the rest of the same build.
    private Task<DistantGround> BuildDistantTerrain(VolumeStreamingSelection selection, double range, CancellationToken token) =>
        _distantAhead is { Build: { IsFaulted: false, IsCanceled: false } build } ahead && ahead.RangeMeters >= range &&
        ahead.Minimum == selection.Minimum && ahead.Width == selection.Width
            ? build
            : Task.Run(() => Dress(BuildDistantTerrain(reference, Field, ref _horizon, selection, range, token), token), token);

    internal static PlanetDistantTerrain BuildDistantTerrain(ReferencePlanet? planet, IPlanetBrickSource field, ref PlanetHorizon? horizon,
        VolumeStreamingSelection selection, double range, CancellationToken token)
    {
        if (planet?.HasHighMountains != true)
            return PlanetDistantTerrain.Build(field, selection, range, token);
        if (Volatile.Read(ref horizon) is not { } patches)
            patches = Interlocked.CompareExchange(ref horizon, patches = new(field, hasSea: true), null) ?? patches;
        return PlanetDistantTerrain.Build(patches, selection, range, SheetTriangles, HorizonTriangles, token);
    }

    // Single trees end 400 m from the window. Behind them the ground takes the color and the height of their crowns.
    private DistantGround Dress(PlanetDistantTerrain ground, CancellationToken token)
    {
        if (reference?.Climate is null)
            return new(ground, ground);
        _distantBiomes ??= new(reference);
        return new(ground, WithForests(ground, _distantBiomes, Props is { } props ? props.StaysClear : null, token));
    }

    /// <param name="treeless">Places where nothing grows. It may run on several threads.</param>
    internal static PlanetDistantTerrain WithForests(PlanetDistantTerrain ground, ReferenceBiomes biomes, Func<PlanetVector, bool>? treeless,
        CancellationToken token) => ground.WithSurface((in PlanetDistantPlace place) =>
    {
        var (color, rise) = biomes.DistantSurface(place.PositionMeters, place.Normal, place.Material,
            treeless?.Invoke(place.PositionMeters) == true ? 0 : place.DistanceMeters, place.CellMeters);
        // Only frames with fine structure read its strength from the top byte, as on near ground.
        return new(ReferenceSunlight.Grain ? color : 0xff000000u | color, rise);
    }, token);

    private async Task<MeshReplacementSubmissionResult> StageNearTerrainAsync(D3D12Renderer renderer, ulong generation,
        PlanetVector position, Task<DistantGround>? distantTerrain)
    {
        NorthGroundFogFootprint? fog = volumeAurora?.PreviewGroundFog == true &&
            VolumeGroundFogProfile.TryFootprint(position, Descriptor.RadiusMeters, out var footprint) ? footprint : null;
        if (distantTerrain is not null)
        {
            _distantTerrain = await distantTerrain.ConfigureAwait(false);
            if (Props is { } props)
                await props.DistantReady.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            return renderer.TryStageVolumeTerrain(generation, fog, _distantTerrain.Drawn, out _);
        }
        return fog is { } prepared ? renderer.TryStageVolumeTerrain(generation, prepared) : renderer.TryStageVolumeTerrain(generation);
    }
}
