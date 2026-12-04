using System.Text.Json;
using System.Numerics;
using Groundwork.Core;
using Groundwork.Persistence;
using Groundwork.Rendering.D3D12;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Client;

internal static class Wp16Lifecycle
{
    private const string Marker = ".wp16-qualification.json";
    private const string Lock = ".wp16-qualification.lock";

    internal static FileStream? AcquireDirectory(string? directory)
    {
        if (directory is null) return null;
        ValidateDirectory(directory);
        var marker = Path.Combine(directory, Marker);
        if (!File.Exists(marker) && Directory.EnumerateFileSystemEntries(directory).Any())
            throw new InvalidOperationException("Initial lifecycle evidence directory must be empty.");
        var lockPath = Path.Combine(directory, Lock);
        if (File.Exists(lockPath) && (File.GetAttributes(lockPath) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidOperationException("Lifecycle lock must be a regular file.");
        return new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }

    private static void ValidateDirectory(string directory)
    {
        if (directory.Length > 1024 || directory.Any(char.IsControl) || !Directory.Exists(directory))
            throw new InvalidOperationException("Create a regular exclusive lifecycle evidence directory first.");
        for (var current = new DirectoryInfo(Path.GetFullPath(directory)); current is not null; current = current.Parent)
            if ((current.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException("Lifecycle evidence path must not traverse a reparse point.");
    }

    internal static VolumeWorldSlot? OpenSlot(string? directory, ulong seed)
    {
        if (directory is null) return null;
        ValidateDirectory(directory);
        var marker = Path.Combine(directory, Marker);
        var slots = VolumeWorldSlot.List(directory);
        if (!File.Exists(marker))
        {
            if (Directory.EnumerateFileSystemEntries(directory).Any(path => Path.GetFileName(path) != Lock))
                throw new InvalidOperationException("Refusing an existing world without the exclusive WP16 ownership marker.");
            var created = VolumeWorldSlot.Create(directory, seed, VolumeWorldSlot.WorldProfile.Reference);
            var createdId = VolumeWorldSlot.List(directory).Single();
            using var stream = new FileStream(marker, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            JsonSerializer.Serialize(stream, new { schema = 1, purpose = "WP16-exclusive-destructive-proof", seed,
                slotId = createdId, worldId = created.Planet!.Descriptor.WorldId });
            return created;
        }
        if ((File.GetAttributes(marker) & FileAttributes.ReparsePoint) != 0 || new FileInfo(marker).Length > 4096)
            throw new InvalidOperationException("Lifecycle marker is invalid.");
        using var ownership = JsonDocument.Parse(File.ReadAllBytes(marker));
        var owner = ownership.RootElement;
        if (owner.GetProperty("schema").GetInt32() != 1 || owner.GetProperty("purpose").GetString() != "WP16-exclusive-destructive-proof" ||
            owner.GetProperty("seed").GetUInt64() != seed || slots.Length != 1 || owner.GetProperty("slotId").GetGuid() != slots[0])
            throw new InvalidOperationException("Lifecycle marker does not own this seed and world.");
        if (slots.Length != 1) throw new InvalidOperationException("Lifecycle directory must contain exactly one world.");
        var slot = VolumeWorldSlot.Open(directory, slots[0], out var status);
        if (slot?.Planet?.Descriptor.Seed != seed || status != VolumeSlotStatus.Loaded || slot.ReadOnly ||
            slot.Planet.Descriptor.WorldId != owner.GetProperty("worldId").GetGuid())
            throw new InvalidOperationException($"Lifecycle Continue failed: {status}.");
        return slot;
    }
}

internal sealed partial class VolumeExploration
{
    internal async Task RunWp16LifecycleAsync(VolumeStreamingCoordinator terrain, D3D12Renderer renderer,
        string directory, CancellationToken token)
    {
        var props = Props ?? throw new InvalidOperationException("Lifecycle route requires real reference placement.");
        var continued = slot?.Checkpoint is not null;
        var state = await OpenTerrainAsync(terrain, renderer, token).ConfigureAwait(false);
        state = await CommitInitialSmokePoseAsync(terrain, state, token).ConfigureAwait(false);
        // Spawn search initially loads around a candidate, whereas the walker
        // commits its collision-settled pose. Normalize the proof's source cut
        // to that committed pose before recording deterministic placements.
        await LoadAsync(terrain, renderer, state.Position, state.Heading, terrain.View.Frame, token).ConfigureAwait(false);
        await SettleAsync().ConfigureAwait(false);
        var initialSelection = _selection!;
        var initialDigest = props.QualificationDigest();
        var initialInstances = props.QualificationInstances;
        var receiptPath = Path.Combine(directory, "placement.json");
        if (continued)
        {
            using var receipt = JsonDocument.Parse(await File.ReadAllTextAsync(receiptPath, token).ConfigureAwait(false));
            if (receipt.RootElement.GetProperty("digest").GetString() != initialDigest ||
                receipt.RootElement.GetProperty("instances").GetInt32() != initialInstances)
                throw new InvalidOperationException("Actual Continue changed accepted prop IDs or transforms.");
        }
        else
        {
            using var stream = new FileStream(receiptPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            JsonSerializer.Serialize(stream, new { seed = Descriptor.Seed, digest = initialDigest, instances = initialInstances });
        }

        // Move the real terrain window far enough that its 128-cell prop coverage
        // is disjoint. No synthetic cell invalidation substitutes for unloading.
        var initialCoverage = props.RenderCoverage.ToArray();
        var source = state;
        var away = FindWp16LifecycleDestination(state.Position.X + 256, state.Position.Z);
        state = await RelocateWp16LifecycleAsync(terrain, renderer, state, away, token).ConfigureAwait(false);
        if (props.RenderCoverage.ToArray().Intersect(initialCoverage).Any())
            throw new InvalidOperationException("Lifecycle terrain window did not unload every original prop cell.");
        state = await RelocateWp16LifecycleAsync(terrain, renderer, state, source.Position, token).ConfigureAwait(false);
        await SettleAsync().ConfigureAwait(false);
        if (props.QualificationDigest() != initialDigest || props.QualificationInstances != initialInstances)
            throw new InvalidOperationException($"Real terrain unload/reload changed accepted prop IDs or transforms: " +
                $"before={initialInstances}/{initialDigest}, after={props.QualificationInstances}/{props.QualificationDigest()}, " +
                $"sameCollisionCut={ReferenceProps.SameCollisionCut(initialSelection, _selection!)}; source={source}, returned={state}.");

        // Commit an actual supported player draft so Save uses the ordinary
        // checkpoint reservation/writer and the next process uses normal restore.
        var begin = await BeginAsync(token).ConfigureAwait(false);
        terrain.BeginTick(begin);
        var movement = terrain.TryPlanMovement(state, 0, 0, out var query)
            ?? throw new InvalidOperationException($"Lifecycle player checkpoint held: {query}.");
        var commit = await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false);
        var prepared = terrain.TryPrepareMovement(movement, commit, [])
            ?? throw new InvalidOperationException("Lifecycle checkpoint player draft could not prepare.");
        if (Finish(commit, prepared).Status != BarrierStatus.Committed)
            throw new InvalidOperationException("Lifecycle player draft did not commit.");
        state = movement.Result.State;
        var saved = await SaveAsync(terrain, token).ConfigureAwait(false);
        if (saved.Status != VolumeSlotStatus.Committed)
            throw new InvalidOperationException($"Lifecycle ordinary Save failed: {saved.Status}, member={saved.Member}.", saved.Error);
        var supportProof = await VerifyWp16ProtectedWorkAsync(terrain, renderer, state, away, token).ConfigureAwait(false);
        Console.WriteLine("WP16 LIFECYCLE " + JsonSerializer.Serialize(new
        {
            seed = Descriptor.Seed, initialDigest, initialInstances, unloadedAndReloaded = true,
            actualCheckpointSaved = true, actualContinueCompared = continued,
            status = continued ? "PASSED" : "BLOCKED: run a second process against this directory to verify Continue",
            supportProof,
            placementTiming = props.PlacementTimingSnapshot(),
        }));

        async Task SettleAsync()
        {
            await WaitAsync(renderer, () => { props.Pump(); return !props.PlacementActive; }, token).ConfigureAwait(false);
            if (props.Failed != 0 || props.QualificationInstances == 0)
                throw new InvalidOperationException("Real reference sampler produced no accepted placement receipts.");
            var beginFrame = await BeginAsync(token).ConfigureAwait(false);
            terrain.BeginTick(beginFrame);
            Finish(await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
            var sequence = ++_sequence;
            RequireFrame(renderer.TrySubmitVolumeCamera(_published.Generation, sequence,
                Camera(terrain.View, state.Position, state.Heading)));
            await WaitAsync(renderer, () => renderer.Read().LastPresentedSequence >= sequence, token).ConfigureAwait(false);
            Drain(terrain);
        }
    }

    private PlanetVector FindWp16LifecycleDestination(double x, double z)
    {
        // This chooses only a diagnostic destination. The ordinary relocation
        // path still verifies support/collision against its generated terrain.
        if (Descriptor.CellSizeMeters != 1)
            throw new InvalidOperationException("The reference lifecycle fixture expects the existing one-metre lattice.");
        var latticeX = checked((long)Math.Round(x));
        var latticeZ = checked((long)Math.Round(z));
        var square = Descriptor.RadiusMeters * Descriptor.RadiusMeters - latticeX * latticeX - latticeZ * latticeZ;
        if (square <= 0) throw new InvalidOperationException("Lifecycle destination leaves the positive-Y reference face.");
        var top = checked((long)Math.Ceiling(Math.Sqrt(square)) + 64);
        long above = planet.Field.SampleDensity(new LatticeCoordinate(latticeX, top, latticeZ));
        for (long y = top - 1; y >= top - 128; y--)
        {
            long density = planet.Field.SampleDensity(new LatticeCoordinate(latticeX, y, latticeZ));
            if (density < 0 && above >= 0)
                return new(latticeX, y + (double)-density / (above - density) + 0.3, latticeZ);
            above = density;
        }
        throw new InvalidOperationException("No bounded reference surface was found for the lifecycle relocation.");
    }

    private async Task<PlanetWalkState> RelocateWp16LifecycleAsync(VolumeStreamingCoordinator terrain,
        D3D12Renderer renderer, PlanetWalkState source, PlanetVector destination, CancellationToken token)
    {
        // A terrain-only Load cannot drop coverage beneath the committed player.
        // Use the ordinary verified relocation publication instead, including
        // its acknowledgement and its atomic player/terrain swap.
        await ConsumeTerrainProofPresentAsync(terrain, token).ConfigureAwait(false);
        var moved = await RelocateConsoleAsync(terrain, renderer, source, destination, token).ConfigureAwait(false);
        if (moved.Pose is not { } pose)
            throw new InvalidOperationException($"Lifecycle relocation rejected: {moved.Result}");
        Drain(terrain);
        return pose;
    }

    private async Task<object> VerifyWp16ProtectedWorkAsync(VolumeStreamingCoordinator terrain, D3D12Renderer renderer,
        PlanetWalkState state, PlanetVector away, CancellationToken token)
    {
        var props = Props!;
        var target = props.QualificationTree;
        var support = target.Support;
        long supportBefore = 0;
        using (var collision = terrain.TryRead() ?? throw new InvalidOperationException("No collision for the actual tree support."))
        {
            var surface = new PlanetVector(support.X * Descriptor.CellSizeMeters,
                support.Y * Descriptor.CellSizeMeters, support.Z * Descriptor.CellSizeMeters);
            bool found = false;
            for (int depth = 0; depth <= 3; depth++)
            {
                var sample = Descriptor.SampleAt(FlightVector.Add(surface, FlightVector.Scale(FlightVector.Unit(surface), -depth)));
                if (collision.TryReadDensity(sample, out supportBefore) && supportBefore <= 0)
                {
                    support = sample.Vertex;
                    found = true;
                    break;
                }
            }
            if (!found) throw new InvalidOperationException("No solid lattice support beneath the actual accepted tree.");
        }
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        props.PlacementGateForSmoke = gate.Task;
        try
        {
            var source = state;
            state = await RelocateWp16LifecycleAsync(terrain, renderer, state, away, token).ConfigureAwait(false);
            state = await RelocateWp16LifecycleAsync(terrain, renderer, state, source.Position, token).ConfigureAwait(false);
            if (!props.PlacementActive || props.QualificationPendingRequests != ReferenceProps.RenderCellCapacity)
                throw new InvalidOperationException("Protected-work proof did not saturate all optional placement cell reservations.");
            var before = terrain.Statistics;
            var terrainRequestsBefore = _selection!.Requests.Length;
            var blockedRequests = props.QualificationPendingRequests;
            int movementCommits = 0;
            for (int step = 0; step < 12; step++)
            {
                var begin = await BeginAsync(token).ConfigureAwait(false);
                terrain.BeginTick(begin);
                var movement = terrain.TryPlanMovement(state, 0.01, 0, out var query)
                    ?? throw new InvalidOperationException($"Protected movement held with optional work saturated: {query}.");
                var commit = await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false);
                var prepared = terrain.TryPrepareMovement(movement, commit, [])
                    ?? throw new InvalidOperationException("Protected movement draft rejected while prop placement was blocked.");
                if (Finish(commit, prepared).Status != BarrierStatus.Committed)
                    throw new InvalidOperationException("Protected movement did not commit while optional work was saturated.");
                state = movement.Result.State;
                movementCommits++;
                Drain(terrain);
            }
            // The saturation exercise deliberately unloaded props. Restore and
            // present the actual tree before testing support removal separately.
            props.PlacementGateForSmoke = null;
            gate.TrySetResult();
            await WaitAsync(renderer, () => { props.Pump(); return !props.PlacementActive; }, token).ConfigureAwait(false);
            if (props.QualificationDigest().Length != 64)
                throw new InvalidOperationException("Real placements did not settle after the saturated movement exercise.");
            var presentBegin = await BeginAsync(token).ConfigureAwait(false);
            terrain.BeginTick(presentBegin);
            Finish(await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
            var beforeSequence = ++_sequence;
            var aimed = Camera(terrain.View, state.Position, state.Heading);
            var treeTop = FlightVector.Add(target.Position, FlightVector.Scale(FlightVector.Unit(target.Position), 2));
            var direction = FlightVector.Subtract(treeTop, aimed.Position);
            var forward = Vector3.Normalize(new Vector3((float)direction.X, (float)direction.Y, (float)direction.Z));
            var up = Vector3.Normalize(new Vector3((float)state.Position.X, (float)state.Position.Y, (float)state.Position.Z));
            var tangent = Vector3.Normalize(new Vector3((float)state.Heading.X, (float)state.Heading.Y, (float)state.Heading.Z) -
                up * Vector3.Dot(new((float)state.Heading.X, (float)state.Heading.Y, (float)state.Heading.Z), up));
            _pitch = MathF.Asin(Math.Clamp(Vector3.Dot(forward, up), -1, 1));
            _yaw = MathF.Atan2(Vector3.Dot(forward, Vector3.Cross(tangent, up)), Vector3.Dot(forward, tangent));
            // EditAsync uses this same normal camera path, preserving its view
            // when the first changed terrain frame is presented.
            aimed = Camera(terrain.View, state.Position, state.Heading);
            RequireFrame(renderer.TrySubmitVolumeCamera(_published.Generation, beforeSequence,
                aimed));
            D3D12ResourceSnapshot beforeSnapshot = default;
            await WaitAsync(renderer, () => renderer.TryReadResourceDiagnostics(out beforeSnapshot) &&
                beforeSnapshot.FrameSequence == beforeSequence && beforeSnapshot.RetiredPresentSequence == beforeSequence, token).ConfigureAwait(false);
            var treeInstancesBefore = beforeSnapshot.ObservedNearPropDraw.Instances + beforeSnapshot.ObservedFarPropDraw.Instances;
            if (props.Read().Instances == 0 || treeInstancesBefore == 0)
                throw new InvalidOperationException("No actual native tree draw was present immediately before support removal.");
            if (_selection!.Requests.Length != terrainRequestsBefore)
                throw new InvalidOperationException("Optional placement changed the protected terrain brick request denominator.");
            gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            props.PlacementGateForSmoke = gate.Task;
            var oldRevision = _published.TerrainRevision;
            var result = await EditAsync(terrain, renderer, state, support, VolumeBrushOperation.Remove, 0, token).ConfigureAwait(false);
            var firstSequence = _sequence;
            D3D12ResourceSnapshot snapshot = default;
            await WaitAsync(renderer, () => renderer.TryReadResourceDiagnostics(out snapshot) &&
                snapshot.FrameSequence == firstSequence && snapshot.RetiredPresentSequence == firstSequence, token).ConfigureAwait(false);
            var firstProps = props.Read();
            if (result != TerrainPublicationOutcome.Presented || _published.TerrainRevision != oldRevision + 1 ||
                !props.PlacementActive || gate.Task.IsCompleted || firstProps.Instances != 0 || firstProps.Draws != 0)
                throw new InvalidOperationException("Old props survived the first native frame of the real support-removal terrain revision.");
            if (_selection!.Requests.Length != terrainRequestsBefore)
                throw new InvalidOperationException("Support edit unexpectedly changed its protected terrain brick request denominator.");
            using (var collision = terrain.TryRead() ?? throw new InvalidOperationException("Support edit has no actual collision publication."))
            {
                if (!collision.TryReadDensity(new PlanetLatticeSample(Descriptor.WorldId, Descriptor.PlanetId, support), out var density) || density <= 0)
                    throw new InvalidOperationException("The real tree support density was not removed.");
            }
            return new
            {
                status = "PASSED", target.Id, support, supportBefore, beforeSequence, treeInstancesBefore, firstSequence, oldRevision,
                newRevision = _published.TerrainRevision, firstProps.Instances, firstProps.Draws,
                saturatedPropCellReservations = blockedRequests,
                saturatedPropInstanceReservations = blockedRequests * ReferenceProps.RenderInstancesPerCell,
                movementCommits, terrainRequestsBefore, terrainRequestsAfter = _selection!.Requests.Length,
                actualTerrainBefore = Wp16TerrainStatistics(before), actualTerrainAfter = Wp16TerrainStatistics(terrain.Statistics),
                qualificationScope = "actual configured ReferenceProps optional capacity; separate dense matrix supplies 52001 instances",
            };
        }
        finally
        {
            props.PlacementGateForSmoke = null;
            gate.TrySetResult();
            await WaitAsync(renderer, () => { props.Pump(); return !props.PlacementActive; }, token).ConfigureAwait(false);
        }
    }

    private static object Wp16TerrainStatistics(VolumeStreamingStatistics statistics) => new
    {
        used = Dimensions(statistics.Used), peak = Dimensions(statistics.Peak),
        statistics.Generations, statistics.Readers, statistics.MovementHeld, statistics.Stopped,
    };

    private static object Dimensions(VolumeResources resources) => new
    {
        resources.CpuBytes, resources.NativeBytes, resources.UploadBytes, resources.RetirementBytes,
        resources.DensityJobs, resources.MeshJobs, resources.QueueSlots, resources.LeaseSlots, resources.RetirementSlots,
    };
}
