using Groundwork.Voxels;
using WorldsYetUnseen.Client;

namespace WorldsYetUnseen.Gameplay.Tests;

/// <summary>The scanner range is measured from the feet to the middle of each cell.</summary>
internal static class OreScannerTests
{
    private static readonly PlanetDescriptor Planet =
        new CavePlanet(new("5d0f6d0a-0c7c-4a53-9a0e-5a1f6f7a4c11"), CavePlanet.Seed).Field.Descriptor;
    private static readonly PlanetVector Foot = new(4094.5, 33.5, -34.5);
    private static readonly LatticeCoordinate Center = new(4094, 33, -35);

    internal static void ScannerFindsTheNearestOreInRange()
    {
        Check(OreScanner.Scan(Planet, Foot, _ => false) == default, "A place without ore has a result.");
        var near = Center with { Z = Center.Z - 2 };
        var far = Center with { X = Center.X + 4 };
        var scan = OreScanner.Scan(Planet, Foot, cell => cell == near || cell == far);
        Check(scan == new OreScan(2, new(4094.5, 33.5, -36.5)), $"The nearest ore is wrong: {scan}.");
        Check(OreScanner.Scan(Planet, Foot, cell => cell == Center).Nearest == Foot, "Ore at the feet was missed.");
    }

    internal static void ScannerStopsAtItsReach()
    {
        foreach (var (edge, beyond) in new[]
                 {
                     (Center with { X = Center.X + 5 }, Center with { X = Center.X + 6 }),
                     (Center with { Y = Center.Y - 5 }, Center with { Y = Center.Y - 6 }),
                     (Center with { Z = Center.Z + 5 }, Center with { Z = Center.Z + 6 }),
                     (Center with { X = Center.X - 3, Z = Center.Z - 4 }, Center with { X = Center.X - 4, Z = Center.Z - 4 }),
                 })
        {
            Check(OreScanner.Scan(Planet, Foot, cell => cell == edge).Cells == 1, $"Ore at exactly 5 m was missed: {edge}.");
            Check(OreScanner.Scan(Planet, Foot, cell => cell == beyond) == default, $"Ore beyond 5 m was shown: {beyond}.");
        }

        // 515 whole cells have their middle within 5 cells of another middle.
        var asked = new HashSet<LatticeCoordinate>();
        Check(OreScanner.Scan(Planet, Foot, asked.Add).Cells == 515 && asked.Count == 515, $"The range has {asked.Count} cells.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
