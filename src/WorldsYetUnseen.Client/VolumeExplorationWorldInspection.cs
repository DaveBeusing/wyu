using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    private WorldInspectionSnapshot? _lastInspection;
    private WorldInspectionAssets InspectionAssets => Props is { } props
        ? WorldInspectionAssetCatalog.Read(props.RenderAssets) : WorldInspectionAssets.Unavailable;

    private string InspectWorldAim(VolumeStreamingCoordinator terrain, PlanetWalkState state)
    {
        var camera = Camera(_published.View, state.Position, state.Heading);
        var end = new PlanetVector(camera.Position.X + camera.Forward.X * 10,
            camera.Position.Y + camera.Forward.Y * 10, camera.Position.Z + camera.Forward.Z * 10);
        return CaptureInspection(terrain, end, camera.Position, end);
    }

    private string InspectWorldAt(VolumeStreamingCoordinator terrain, PlanetVector point) => CaptureInspection(terrain, point);

    private string CaptureInspection(VolumeStreamingCoordinator terrain, PlanetVector point,
        PlanetVector? rayStart = null, PlanetVector? rayEnd = null)
    {
        var biome = WorldInspection.ValidPoint(Descriptor, point) && cave is null
            ? new ReferenceBiomes(planet).Evaluate(point).Dominant.ToString() : null;
        var snapshot = WorldInspection.ReadCurrent(terrain, _ports, Descriptor, PlanetName, point, biome,
            _published, InspectionAssets, rayStart, rayEnd);
        if (snapshot.State != WorldInspectionState.InvalidPoint) _lastInspection = snapshot;
        return WorldInspection.Describe(snapshot);
    }

    private string ExportInspectionFixture(string route)
    {
        if (!WorldInspection.ValidRoute(route)) return "inspect export <route>\nRoute: 1–24 a-z, 0-9, hyphen";
        if (_lastInspection is not { } snapshot) return "Inspect a point before exporting.\ninspect / inspect at <x> <y> <z>";
        if (ConsolePresetDirectory is not { } directory) return "Fixture directory unavailable.";
        try
        {
            var result = WorldInspectionExport.Write(directory, snapshot, route);
            return $"Snapshot saved in Reports.\nRoute {route} · SHA-256\n{result.Sha256[..32]}\n{result.Sha256[32..]}";
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        {
            return "Fixture export unavailable.\nExisting files were retained.";
        }
    }
}
