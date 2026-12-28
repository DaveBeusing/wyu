using System.Security.Cryptography;
using System.Text;
using Groundwork.Voxels;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    private void WriteConnectedLandingWitness(VolumeStreamingCoordinator terrain, PlanetWalkState state, string phase)
    {
        var checkpoint = slot?.Checkpoint ?? throw new InvalidOperationException("Missing landed checkpoint.");
        if (!Connected || checkpoint.Generation != 2 || checkpoint.Player != state || checkpoint.Planet != Descriptor ||
            checkpoint.TerrainRevision != _published.TerrainRevision || CaveOre <= 0 ||
            CheckLaunchSurface(terrain, state.Position) != TakeoffStatus.Ready)
            throw new InvalidOperationException("The connected landing checkpoint lost identity, support, inventory or pose.");
        using var lease = terrain.TryRead() ?? throw new InvalidOperationException("Missing landed collision.");
        var overlay = new byte[lease.EditOverlayBytes];
        if (!lease.TryWriteEditOverlay(overlay, out var written) || written != overlay.Length ||
            !overlay.AsSpan().SequenceEqual(checkpoint.Overlay) ||
            lease.Sweep(CaveBody(state.Position), default, CaveQueries).Status != VolumeQueryStatus.Clear)
            throw new InvalidOperationException("The landed overlay or capsule did not restore.");

        var probes = new StringBuilder();
        var center = Descriptor.SampleAt(state.Position).Vertex;
        for (var z = -2; z <= 2; z++)
        for (var y = -2; y <= 2; y++)
        for (var x = -2; x <= 2; x++)
        {
            var sample = new PlanetLatticeSample(Descriptor.WorldId, Descriptor.PlanetId,
                new(center.X + x, center.Y + y, center.Z + z));
            if (!lease.TryReadDensity(sample, out var density))
                throw new InvalidOperationException("The landed density stencil has missing coverage.");
            probes.Append(FormattableString.Invariant($"{density};"));
        }
        var up = Unit(state.Position);
        var heading = state.Heading;
        var right = Unit(new(heading.Y * up.Z - heading.Z * up.Y,
            heading.Z * up.X - heading.X * up.Z, heading.X * up.Y - heading.Y * up.X));
        foreach (var offset in new[] { -0.5, 0, 0.5 })
        {
            var point = Add(state.Position, Scale(right, offset));
            var hits = new VolumeRayHit[8];
            var ray = lease.Raycast(Add(point, Scale(up, 2)), Add(point, Scale(up, -4)), hits, CaveQueries);
            if (ray.Status != VolumeQueryStatus.Contact || ray.Count == 0)
                throw new InvalidOperationException("The landed material ray has no published contact.");
            var hit = hits[0];
            probes.Append(FormattableString.Invariant($"{hit.Material}:{hit.Position.X:R},{hit.Position.Y:R},{hit.Position.Z:R};"));
        }
        var geometry = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(probes.ToString())));
        var overlayHash = Convert.ToHexStringLower(SHA256.HashData(overlay));
        var gameHash = Convert.ToHexStringLower(SHA256.HashData(checkpoint.Game));
        Console.WriteLine(FormattableString.Invariant(
            $"WP17 landing {phase}: seed={Descriptor.Seed} recipe={Descriptor.ParameterSha256} generation={checkpoint.Generation} revision={checkpoint.TerrainRevision} ore={CaveOre} overlay={overlayHash} game={gameHash} geometry={geometry} pose={state.Position.X:R},{state.Position.Y:R},{state.Position.Z:R}"));
    }
}
