using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

internal static class VolumeAuroraLandingSelectionProof
{
    internal static void Verify(ReferencePlanet planet)
    {
        var descriptor = planet.Descriptor;
        // Sanitized saved-landing coordinates; no world identity or save data.
        var player = new PlanetVector(49.75, 4126.5, 48.25);
        var foot = new PlanetVector(54.75, 4126.5, 48.25);
        var selected = Check(player, foot);
        Require(selected.Minimum == new LatticeBrick(0, 127, 0),
            "Saved-landing planning did not prefer the nearest brick centre.");
        foreach (var phase in new[] { -64.500001, -64.5, -48.500001, -48.5, -16.500001,
                     -16.5, 15.499999, 15.5, 15.500001, 47.5, 79.5 })
        {
            var actual = new PlanetVector(phase, -phase, phase / 2);
            Check(actual, new(actual.X + 5, actual.Y + .01, actual.Z));
        }

        // The midpoint fits the preference, but an endpoint's twelve-cell
        // halo crosses the x=0 face although the endpoint is inside the raw
        // preferred window. Retain the original rather than claiming a fit.
        var separatedPlayer = new PlanetVector(11, 4096, 0);
        var separatedFoot = new PlanetVector(99, 4096, 0);
        var preferredBoundary = VolumeStreamingSelection.Select(descriptor,
            new PlanetVector(71, 4112, 16), new(1, 0, 0), width: 4, supportCells: 12);
        var endpointVertex = descriptor.SampleAt(separatedPlayer).Vertex;
        Require(endpointVertex.X - preferredBoundary.Minimum.Vertex(0, 0, 0).X == 11 &&
            VolumeStreamingSelection.Select(descriptor, separatedPlayer, new(1, 0, 0),
                width: 4, supportCells: 12, previous: preferredBoundary).Minimum != preferredBoundary.Minimum,
            "Near-face negative control did not exercise the existing support-halo rejection.");
        var baseline = Baseline(separatedPlayer, separatedFoot);
        var fallback = VolumeAuroraProfile.SelectRestoredLanding(descriptor, separatedPlayer, separatedFoot);
        Require(fallback.Minimum == baseline.Minimum && fallback.Camera == baseline.Camera &&
            fallback.SupportCells == baseline.SupportCells,
            "A non-fitting protected endpoint changed the original landing selection.");
        // Both actual endpoints are valid samples, and the original midpoint
        // window is valid. A failed endpoint retention would default outside
        // the density domain; that optional preference must still fall back.
        var maximumCoordinate = PlanetDensityField.MaximumCoordinate;
        var edgePlayer = new PlanetVector(-maximumCoordinate + 4, 0, 0);
        var edgeFoot = new PlanetVector(-maximumCoordinate + 188, 0, 0);
        var edgeBaseline = Baseline(edgePlayer, edgeFoot);
        Require(edgeBaseline.Minimum.X * PlanetDescriptor.BrickEdge == -maximumCoordinate + 32,
            "Density-edge control did not retain the valid original midpoint window.");
        var edgeFallback = VolumeAuroraProfile.SelectRestoredLanding(descriptor, edgePlayer, edgeFoot);
        Require(edgeFallback.Minimum == edgeBaseline.Minimum && edgeFallback.Camera == edgeBaseline.Camera &&
            edgeFallback.SupportCells == edgeBaseline.SupportCells,
            "Unsupported endpoint retention at the density edge failed to preserve the original selection.");
        foreach (var invalid in new[] { double.NaN, double.NegativeInfinity, double.PositiveInfinity, double.MaxValue })
        {
            foreach (var pair in new[] { (Player: new PlanetVector(invalid, 0, 0), Foot: foot),
                         (Player: player, Foot: new PlanetVector(0, invalid, 0)) })
            {
                var rejected = false;
                try { VolumeAuroraProfile.SelectRestoredLanding(descriptor, pair.Player, pair.Foot); }
                catch (ArgumentException) { rejected = true; }
                Require(rejected, "Malformed landing coordinates fabricated a supported selection.");
            }
        }

        VolumeStreamingSelection Check(PlanetVector actualPlayer, PlanetVector actualFoot)
        {
            var original = Baseline(actualPlayer, actualFoot);
            var actual = VolumeAuroraProfile.SelectRestoredLanding(descriptor, actualPlayer, actualFoot);
            var midpoint = Midpoint(actualPlayer, actualFoot);
            var halfBrick = descriptor.CellSizeMeters * (PlanetDescriptor.BrickEdge / 2d);
            var preferred = VolumeStreamingSelection.Select(descriptor,
                new(midpoint.X + halfBrick, midpoint.Y + halfBrick, midpoint.Z + halfBrick), new(1, 0, 0),
                width: 4, supportCells: 12);
            Require(actual.Minimum == preferred.Minimum && actual.Camera == original.Camera &&
                actual.Camera == descriptor.SampleAt(midpoint).Vertex && actual.SupportCells == 12,
                "Restored landing changed the actual midpoint camera or protected halo.");
            Require(actual.Width == 4 && actual.MeshCount == 8 && actual.Requests.Length == 64 &&
                actual.Requests.ToArray().All(request => request.Stride == 1) &&
                actual.RequiresFineCoverage == original.RequiresFineCoverage &&
                VolumeAuroraProfile.MeshBudgetBytes == 32 * 1024 * 1024 &&
                VolumeStreamingCoordinator.RequiredCpuBytes(actual, VolumeAuroraProfile.MeshBudgetBytes) ==
                VolumeStreamingCoordinator.RequiredCpuBytes(original, VolumeAuroraProfile.MeshBudgetBytes),
                "Restored landing changed fine mesh geometry, admission semantics or complete precharge.");
            foreach (var point in new[] { actualPlayer, actualFoot, midpoint })
            {
                var vertex = descriptor.SampleAt(point).Vertex;
                var origin = actual.Minimum.Vertex(0, 0, 0);
                Require(vertex.X - origin.X is >= 12 and <= 116 &&
                    vertex.Y - origin.Y is >= 12 and <= 116 && vertex.Z - origin.Z is >= 12 and <= 116,
                    "A preferred landing window lost an actual protected endpoint halo.");
            }
            return actual;
        }

        VolumeStreamingSelection Baseline(PlanetVector a, PlanetVector b) =>
            VolumeAuroraProfile.Select(descriptor, Midpoint(a, b), new(1, 0, 0), 12);
    }

    private static PlanetVector Midpoint(PlanetVector a, PlanetVector b) =>
        new((a.X + b.X) / 2, (a.Y + b.Y) / 2, (a.Z + b.Z) / 2);

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
