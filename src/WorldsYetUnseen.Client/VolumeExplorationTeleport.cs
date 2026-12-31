using System.Diagnostics.CodeAnalysis;
using Groundwork.Core;
using Groundwork.Rendering.D3D12;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    private sealed class ConsoleRelocationAttempt(VolumeWorldRoot source, VolumeRelocationRequest request,
        VolumeStreamingSelection selection, ConstructionCollision? obstacles, IEnumerable<PlanetVector> places)
    {
        internal VolumeWorldRoot Source { get; } = source;
        internal VolumeRelocationRequest Request { get; } = request;
        internal VolumeStreamingSelection Selection { get; } = selection;
        internal ConstructionCollision? Obstacles { get; } = obstacles;
        internal IEnumerable<PlanetVector> Places { get; } = places;
        internal VolumeRelocationStatus Status { get; set; }
        internal PlanetWalkState? CommittedPose { get; set; }
    }

    private async Task<(PlanetWalkState? Pose, string Result)> RelocateConsoleAsync(VolumeStreamingCoordinator terrain,
        D3D12Renderer renderer, PlanetWalkState source, PlanetVector destination, CancellationToken token)
    {
        if (!freeTestWorld)
            return (null, "Teleport: Free Test World only.");
        var distance = Length(Subtract(destination, source.Position));
        var radius = Length(destination);
        if (!double.IsFinite(distance) || !double.IsFinite(radius) ||
            radius <= PlanetSurfaceWalker.BodyHeight + VolumeRelocationRequest.MaximumSettleMeters ||
            radius > Descriptor.RadiusMeters + 1024)
            return (null, "Coordinates outside the world.");
        if (distance > VolumeRelocationRequest.MaximumDistanceMeters)
            return (null, FormattableString.Invariant($"Teleport limit: {VolumeRelocationRequest.MaximumDistanceMeters:0} m."));
        if (distance == 0)
            return (null, "Already at that position.");

        var (pose, status, outcome) = await RelocateAsync(terrain, renderer, source, [destination], token).ConfigureAwait(false);
        return pose is not null ? (pose, "Teleported.") : (null, status switch
        {
            VolumeRelocationStatus.Obstructed => "Teleport blocked.\nTerrain or construction.",
            VolumeRelocationStatus.Unsupported => "No walkable support within 1 m.",
            VolumeRelocationStatus.InvalidDestination => "Invalid teleport destination.",
            VolumeRelocationStatus.StaleSource => "Teleport source changed. Try again.",
            _ => outcome switch
            {
                TerrainPublicationOutcome.Busy => "Teleport terrain busy. Try again.",
                TerrainPublicationOutcome.Stale => "Teleport held. Wait for terrain.",
                TerrainPublicationOutcome.InvalidRegion => "Teleport coordinates outside terrain.",
                _ => "Teleport terrain unavailable.",
            },
        });
    }

    private bool CanRelocate(VolumeStreamingCoordinator terrain, PlanetWalkState source, [NotNullWhen(true)] out VolumeWorldRoot? root)
    {
        root = _ports.Committed.Read().Root as VolumeWorldRoot;
        return root is not null && root.Player == source && root.Terrain == _published && root.Terrain.View == terrain.View &&
            terrain.Statistics is not ({ Stopped: true } or { MovementHeld: true });
    }

    /// <summary>Moves the player to the first of these places where a body can stand. All of them must lie within the
    /// terrain around the first one. Without a pose the player stands where they stood and the terrain there is back.</summary>
    private async Task<(PlanetWalkState? Pose, VolumeRelocationStatus Status, TerrainPublicationOutcome Outcome)> RelocateAsync(
        VolumeStreamingCoordinator terrain, D3D12Renderer renderer, PlanetWalkState source, IEnumerable<PlanetVector> places,
        CancellationToken token)
    {
        var destination = places.First();
        if (!CanRelocate(terrain, source, out var root))
            return (null, VolumeRelocationStatus.Unavailable, TerrainPublicationOutcome.Stale);

        var heading = LevelHeading(source.Heading, Unit(destination));
        VolumeStreamingSelection selection;
        try
        {
            selection = SelectTerrain(destination, heading);
        }
        catch (ArgumentOutOfRangeException)
        {
            return (null, VolumeRelocationStatus.Unavailable, TerrainPublicationOutcome.InvalidRegion);
        }

        var obstacles = root.State is CaveInventory inventory && !inventory.Construction.Blocks.IsEmpty
            ? Collision(inventory.Construction) : null;
        var attempt = new ConsoleRelocationAttempt(root, new(root.Terrain, source, destination), selection, obstacles, places);
        var sourceView = terrain.View;
        token.ThrowIfCancellationRequested();

        TerrainPublicationOutcome outcome;
        try
        {
            outcome = await LoadAsync(terrain, renderer, destination, heading, sourceView.Frame, token, relocation: attempt)
                .ConfigureAwait(false);
        }
        catch (TimeoutException) when (attempt.CommittedPose is null)
        {
            outcome = TerrainPublicationOutcome.Busy;
        }

        if (attempt.CommittedPose is { } pose)
        {
            if (outcome != TerrainPublicationOutcome.Presented)
                throw new InvalidOperationException("Committed relocation was not presented.");
            return (pose, attempt.Status, outcome);
        }

        // The view and mask may be newer, but the old root still owns the walking pose.
        if (!ReferenceEquals(_ports.Committed.Read().Root, root))
            throw new InvalidOperationException("Source terrain changed before relocation recovery.");
        if (terrain.View != sourceView)
        {
            var restored = await LoadAsync(terrain, renderer, source.Position, source.Heading, terrain.View.Frame,
                token, recovery: true).ConfigureAwait(false);
            if (restored != TerrainPublicationOutcome.Presented ||
                _ports.Committed.Read().Root is not VolumeWorldRoot restoredRoot || restoredRoot.Player != source ||
                restoredRoot.Terrain != _published || restoredRoot.Terrain.TerrainRevision != root.Terrain.TerrainRevision)
                throw new InvalidOperationException("Could not restore the source view after relocation.");
        }

        return (null, attempt.Status, outcome);
    }

    private delegate PreparedBarrierPublication? PrepareRelocation(VolumeRelocationRequest request,
        out VolumeRelocationStatus status, out PlanetWalkState? pose);

    private PreparedBarrierPublication? PrepareConsoleRelocation(ConsoleRelocationAttempt attempt, D3D12Renderer renderer,
        ulong generation, CandidateSet commit, out PlanetWalkState? pose) => PrepareFirstPlace(attempt,
            (VolumeRelocationRequest request, out VolumeRelocationStatus status, out PlanetWalkState? stand) =>
                renderer.TryPrepareVolumeRelocation(generation, commit, [], request, out status, out stand, attempt.Obstacles?.Query), out pose);

    /// <summary>A refused place leaves the staged terrain as it is, so the next one needs no new terrain.</summary>
    private PreparedBarrierPublication? PrepareFirstPlace(ConsoleRelocationAttempt attempt, PrepareRelocation prepare, out PlanetWalkState? pose)
    {
        if (!ReferenceEquals(_ports.Committed.Read().Root, attempt.Source))
        {
            attempt.Status = VolumeRelocationStatus.StaleSource;
            pose = null;
            return null;
        }

        pose = null;
        foreach (var place in attempt.Places)
        {
            var prepared = prepare(attempt.Request with { Destination = place }, out var status, out pose);
            // The first refusal is the one that a single destination reports.
            if (prepared is not null || attempt.Status == VolumeRelocationStatus.Unavailable)
                attempt.Status = status;
            if (prepared is not null || status == VolumeRelocationStatus.StaleSource)
                return prepared;
        }
        return null;
    }
}
