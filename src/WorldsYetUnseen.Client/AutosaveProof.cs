using Groundwork.Core;
using Groundwork.Persistence;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.LocalEditReusePreviewProof;

namespace WorldsYetUnseen.Client;

internal static partial class GameHost
{
    /// <summary>Runs the production autosave against real files, with a scripted clock instead of five-minute waits.</summary>
    internal static void VerifyAutosave(string fixtureRoot)
    {
        var root = Path.Combine(fixtureRoot, "autosave-worlds", "v2");
        VerifySavedWorld(root);
        VerifyUnsavedWorld(root);
        VerifyUnusedReservations(root);
    }

    private static void VerifySavedWorld(string root)
    {
        Guid id;
        using (var slot = VolumeWorldSlot.Create(root, 42, VolumeWorldSlot.WorldProfile.Reference))
        {
            id = VolumeWorldSlot.List(root).Single();
            slot.EnableAutosave();
            RunAutosaveSession(slot, (exploration, terrain, token) => exploration.ProveAutosaveAsync(terrain, root, id, token));
        }

        // The first session ended without a manual save, as after a crash. Its autosave continues in the same world.
        var autosaves = VolumeWorldSlot.AutosaveRoot(root, id);
        var first = VolumeWorldSlot.List(autosaves).Single();
        Check(VolumeWorldSlot.List(root).SequenceEqual([id]) && new WorldCatalogueReader(root).ReadNext().Slots.SequenceEqual([id]),
            "An autosave was listed as a world of its own.");
        using (var slot = VolumeWorldSlot.OpenForCatalogue(root, id, out _))
        {
            var manual = slot?.Checkpoint ?? throw new InvalidOperationException("The manual save did not reopen.");
            var found = VolumeWorldSlot.ReadAutosave(root, id, manual, settle: true);
            var offer = found.Checkpoint ?? throw new InvalidOperationException("The newer autosave was not offered.");
            Check(VolumeWorldSlot.ReadCatalogueMetadata(root, id) is { Generation: 1, AutosavedAt: not null },
                "The world list does not show the newer autosave.");
            Check(slot.TryResume(offer) && ReferenceEquals(slot.Checkpoint, manual) && ReferenceEquals(slot.Resume, offer),
                "Choosing the autosave replaced the manual save.");
            slot.EnableAutosave();
            slot.ReplaceAutosaves(found.Replaceable);
            // Another running game keeps its autosave slot claimed. It must survive the cleanup of this session.
            using var claimed = new FileStream(Path.Combine(autosaves, first.ToString("N"), "volume.writer"),
                FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            RunAutosaveSession(slot, (exploration, terrain, token) => exploration.ProveResumedAutosaveAsync(terrain, root, id, token));
            Check(VolumeWorldSlot.List(autosaves) is { Length: 2 } kept && kept.Contains(first), "A claimed autosave was removed.");
        }

        VerifyKeptAutosaves(root, id);
        VerifyCopiedWorld(root, id);

        // A damaged manual save opens read-only and never writes an autosave.
        var member = Path.Combine(root, id.ToString("N"), "volume.b");
        var bytes = File.ReadAllBytes(member);
        bytes[^1] ^= 1;
        File.WriteAllBytes(member, bytes);
        using var recovered = VolumeWorldSlot.OpenForCatalogue(root, id, out var status);
        recovered?.EnableAutosave();
        Check(status == VolumeSlotStatus.ReadOnlyRecovery && recovered is { CanAutosave: false }, "A read-only world accepted autosaves.");
        VerifyDamagedSave(root, id, recovered!);
        Console.WriteLine("PASS: autosave keeps the manual save, survives a blocked write and continues after a restart.");
    }

    // The manual save has generation 2 here. Beside the newest autosave, the claimed one of the first session is left.
    private static void VerifyKeptAutosaves(string root, Guid id)
    {
        var autosaves = VolumeWorldSlot.AutosaveRoot(root, id);
        using (var slot = VolumeWorldSlot.OpenForCatalogue(root, id, out _))
        {
            var manual = slot?.Checkpoint ?? throw new InvalidOperationException("The second manual save did not reopen.");
            var member = Path.Combine(root, id.ToString("N"), "volume.b");
            var savedAt = File.GetLastWriteTimeUtc(member);
            File.SetLastWriteTimeUtc(member, savedAt.AddHours(2));
            var offer = VolumeWorldSlot.ReadAutosave(root, id, manual, settle: true);
            Check(offer is { Checkpoint: not null, Replaceable.Count: 2 }, "A clock that was set back hid the autosave.");
            File.SetLastWriteTimeUtc(member, savedAt);

            // An autosave that is only busy is reported, and a session that could not read it must not delete it.
            var newest = offer.Checkpoint!.Operation;
            var files = Path.Combine(autosaves, newest.SlotId.ToString("N"));
            using (new FileStream(Path.Combine(files, "volume.lock"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                offer = VolumeWorldSlot.ReadAutosave(root, id, manual, settle: true);
            Check(offer is { Checkpoint: null, Unreadable: true, Replaceable.Count: 1 }, "A busy autosave was not reported.");
            slot.EnableAutosave();
            slot.ReplaceAutosaves(offer.Replaceable);
            RunAutosaveSession(slot, async (exploration, terrain, token) =>
                { await exploration.ProveNextAutosaveAsync(terrain, token).ConfigureAwait(false); });
            var kept = VolumeWorldSlot.List(autosaves);
            Check(kept.Length == 2 && kept.Contains(newest.SlotId), "An autosave that was never read was deleted, or a passed one stayed.");

            // It also stays when it changed after it was read.
            slot.ReplaceAutosaves([newest with { Nonce = Guid.NewGuid() }]);
            RunAutosaveSession(slot, async (exploration, terrain, token) =>
                { await exploration.ProveNextAutosaveAsync(terrain, token).ConfigureAwait(false); });
            Check(VolumeWorldSlot.List(autosaves).Contains(newest.SlotId), "An autosave that changed after it was read was deleted.");
        }
    }

    // The copy runs, saves and autosaves as its own world.
    private static void VerifyCopiedWorld(string root, Guid id)
    {
        var copy = VolumeWorldSlot.CopyWorld(root, id).World ?? throw new InvalidOperationException("A world could not be copied.");
        var original = Files(id);
        using (var slot = VolumeWorldSlot.OpenForCatalogue(root, copy, out _))
        {
            var offer = VolumeWorldSlot.ReadAutosave(root, copy, slot!.Checkpoint, settle: true);
            Check(offer.Checkpoint is not null && slot.TryResume(offer.Checkpoint), "A copied world lost its newer autosave.");
            slot.EnableAutosave();
            slot.ReplaceAutosaves(offer.Replaceable);
            RunAutosaveSession(slot, async (exploration, terrain, token) =>
            {
                await exploration.ProveManualSaveAsync(terrain, 2, token).ConfigureAwait(false);
                await exploration.ProveNextAutosaveAsync(terrain, token).ConfigureAwait(false);
            });
        }
        Check(original.SequenceEqual(Files(id)), "Playing a copied world changed the original.");
        Directory.Delete(Path.Combine(root, copy.ToString("N")), recursive: true);
        File.Delete(Path.Combine(root, $"{copy:N}.wyu"));
        Console.WriteLine("PASS: a copied world continues, saves and autosaves beside its original.");

        string[] Files(Guid world) => [.. new[] { Path.Combine(root, world.ToString("N")), VolumeWorldSlot.AutosaveRoot(root, world) }
            .SelectMany(static folder => Directory.EnumerateFiles(folder, "volume.?", SearchOption.AllDirectories)).Order(StringComparer.Ordinal)
            .Select(static file => file + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(file))))];
    }

    // Fails after the reservation and before the first commit, then recovers in a new slot.
    private static void VerifyUnusedReservations(string root)
    {
        using var slot = VolumeWorldSlot.Create(root, 44, VolumeWorldSlot.WorldProfile.Reference);
        slot.EnableAutosave();
        var id = VolumeWorldSlot.List(root).Single(world => VolumeWorldSlot.ReadManifestSeed(root, world) == 44);
        var autosaves = VolumeWorldSlot.AutosaveRoot(root, id);
        slot.CaptureLooseBodies = static () => throw new IOException("No space left.");
        RunAutosaveSession(slot, (exploration, terrain, token) => exploration.ProveFailedReservationsAsync(terrain, autosaves, () =>
            slot.CaptureLooseBodies = null, token));
        Check(Directory.GetDirectories(autosaves).Length == 1 && VolumeWorldSlot.List(autosaves).Length == 1,
            "Unused autosave reservations were left behind.");
    }

    private static void VerifyDamagedSave(string root, Guid id, VolumeWorldSlot recovered)
    {
        var worlds = VolumeWorldSlot.List(root);
        var directory = Path.Combine(root, id.ToString("N"));
        var offer = VolumeWorldSlot.ReadAutosave(root, id, recovered.Checkpoint, settle: true).Checkpoint;
        Check(offer is not null && VolumeWorldSlot.ReadCatalogueMetadata(root, id).AutosavedAt is not null,
            "The intact autosave of a recovered world is not shown.");
        var first = File.ReadAllBytes(Path.Combine(directory, "volume.a"));
        Copy(recovered);

        // Both members damaged: nothing but the autosave is left.
        first[^1] ^= 1;
        File.WriteAllBytes(Path.Combine(directory, "volume.a"), first);
        Check(VolumeWorldSlot.OpenForCatalogue(root, id, out var status) is null && status == VolumeSlotStatus.Corrupt &&
            VolumeWorldSlot.ReadCatalogueMetadata(root, id).AutosavedAt is not null, "The autosave of a damaged world is not shown.");
        using var damaged = VolumeWorldSlot.OpenWithoutSave(root, id);
        Check(damaged is { ReadOnly: true, Checkpoint: null }, "A damaged world was opened for writing.");
        Copy(damaged!);
        Check(File.ReadAllBytes(Path.Combine(directory, "volume.a")).AsSpan().SequenceEqual(first), "The copy changed the damaged save.");
        Console.WriteLine("PASS: an autosave survives a changed clock, a busy file and a damaged manual save.");

        void Copy(VolumeWorldSlot source)
        {
            using var copy = source.CopyAutosave(offer!);
            Check(copy is { ReadOnly: false, Checkpoint: { Generation: 1 } checkpoint } && checkpoint.Tick == offer!.Tick &&
                checkpoint.Player == offer.Player && checkpoint.Overlay.SequenceEqual(offer.Overlay) && checkpoint.Game.SequenceEqual(offer.Game) &&
                !worlds.Contains(checkpoint.Operation.SlotId), "The autosave was not copied into a new world.");
            RunAutosaveSession(copy!, async (exploration, terrain, token) =>
                { await exploration.ProveManualSaveAsync(terrain, 2, token).ConfigureAwait(false); });
        }
    }

    private static void VerifyUnsavedWorld(string root)
    {
        Guid id;
        using (var slot = VolumeWorldSlot.Create(root, 43, VolumeWorldSlot.WorldProfile.Reference))
        {
            id = VolumeWorldSlot.List(root).Single(world => VolumeWorldSlot.ReadManifestSeed(root, world) == 43);
            slot.EnableAutosave();
            RunAutosaveSession(slot, async (exploration, terrain, token) =>
            {
                await exploration.LandForAutosaveAsync(terrain, token).ConfigureAwait(false);
                await exploration.ProveNextAutosaveAsync(terrain, token).ConfigureAwait(false);
            });
        }
        using (var empty = VolumeWorldSlot.OpenForCatalogue(root, id, out var status))
            Check(empty is null && status == VolumeSlotStatus.Empty && VolumeWorldSlot.ReadCatalogueMetadata(root, id).AutosavedAt is not null,
                "The autosave of a world without a manual save is not shown.");
        var found = VolumeWorldSlot.ReadAutosave(root, id, null, settle: true);
        var offer = found.Checkpoint;
        using (var slot = VolumeWorldSlot.OpenWithoutSave(root, id))
        {
            Check(slot is not null && offer is not null && slot.TryResume(offer), "A world without a manual save could not continue.");
            slot!.EnableAutosave();
            slot.ReplaceAutosaves(found.Replaceable);
            RunAutosaveSession(slot, async (exploration, terrain, token) =>
            {
                exploration.ConfirmAutosavedLanding(terrain);
                await exploration.ProveManualSaveAsync(terrain, 1, token).ConfigureAwait(false);
                await exploration.ProveNextAutosaveAsync(terrain, token).ConfigureAwait(false);
            });
        }
        Check(VolumeWorldSlot.List(VolumeWorldSlot.AutosaveRoot(root, id)) is [var kept] && kept != offer!.Operation.SlotId,
            "A replaced autosave was not removed.");
        using var other = VolumeWorldSlot.Create(root, 43, VolumeWorldSlot.WorldProfile.Reference);
        Check(!other.TryResume(offer!), "A world continued the autosave of another world.");
        Console.WriteLine("PASS: a world without a manual save continues from its autosave, also after a landing.");
    }

    private static void RunAutosaveSession(VolumeWorldSlot slot,
        Func<VolumeExploration, VolumeStreamingCoordinator, CancellationToken, Task> body)
    {
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        RunEditProofWorld(async world =>
        {
            await VolumeExploration.RunAutosaveFixtureAsync(world, slot, body, cancel.Token).ConfigureAwait(false);
            return true;
        }, slot.Resume?.Tick ?? 0, slot.Resume is { } checkpoint ? id =>
        {
            Check(InventoryCheckpoint.Read(checkpoint, out var items, out var construction, out var landing, out _, out var craft,
                out _, out var waypoints, out var power, out var life) ==
                SaveGameValidation.Valid && items is not null && construction is not null, "Autosaved inventory decode failed.");
            return new(id, items!, landing) { Construction = construction!, Craft = craft, Waypoints = waypoints, Power = power, Life = life };
        } : null);
    }
}

internal sealed partial class VolumeExploration
{
    private TimeSpan _autosaveProofTime;

    internal static async Task RunAutosaveFixtureAsync(WorldSafetyPorts world, VolumeWorldSlot slot,
        Func<VolumeExploration, VolumeStreamingCoordinator, CancellationToken, Task> body, CancellationToken token)
    {
        using var exploration = new VolumeExploration(world, slot.Planet, null!, null, null, slot, null);
        using var terrain = exploration.CreateTerrain();
        await OpenSavedFixtureAsync(world, exploration, terrain, slot, token).ConfigureAwait(false);
        await using var autosave = exploration._autosave = new WorldAutosave(slot, () => exploration._autosaveProofTime);
        await body(exploration, terrain, token).ConfigureAwait(false);
    }

    internal async Task ProveAutosaveAsync(VolumeStreamingCoordinator terrain, string root, Guid id, CancellationToken token)
    {
        var manual = await ProveManualSaveAsync(terrain, 1, token).ConfigureAwait(false);
        var member = Path.Combine(root, id.ToString("N"), "volume.a");
        var saved = File.ReadAllBytes(member);
        var tick = _tick;

        _autosaveProofTime += AutosaveSchedule.Interval - TimeSpan.FromSeconds(1);
        await UpdateAutosaveAsync(terrain, quiet: true, token).ConfigureAwait(false);
        _autosaveProofTime += TimeSpan.FromSeconds(1);
        await UpdateAutosaveAsync(terrain, quiet: false, token).ConfigureAwait(false);
        ApplyAudioSettings(AudioSettings with { Autosave = false });
        await UpdateAutosaveAsync(terrain, quiet: true, token).ConfigureAwait(false);
        ApplyAudioSettings(AudioSettings with { Autosave = true });
        Check(_tick == tick && !Directory.Exists(VolumeWorldSlot.AutosaveRoot(root, id)),
            "Autosave ran too early, while walking or while switched off.");

        // The interval has already passed here.
        await DriveAutosaveAsync(terrain, saves: true, token).ConfigureAwait(false);
        Check(Offer() is { Generation: 1 } first && first.Tick > manual.Tick && first.Player == manual.Player &&
            first.Game.SequenceEqual(manual.Game) && first.Overlay.SequenceEqual(manual.Overlay), "The autosave misses the current world.");
        await ProveNextAutosaveAsync(terrain, token).ConfigureAwait(false);
        var good = Offer();
        Check(good is { Generation: 2 }, "The second autosave did not reuse the slot of this session.");

        // The third write replaces volume.a. An open reader blocks the rename.
        var target = Path.Combine(VolumeWorldSlot.AutosaveRoot(root, id), good!.Operation.SlotId.ToString("N"), "volume.a");
        using (new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            _autosaveProofTime += AutosaveSchedule.Interval;
            await DriveAutosaveAsync(terrain, saves: false, token).ConfigureAwait(false);
            Check(CurrentNotice?.StartsWith("Autosave failed.", StringComparison.Ordinal) == true, "A failed autosave was not reported.");
            Check(Offer()?.Operation == good.Operation, "A failed autosave lost the previous one.");
        }
        _autosaveProofTime += AutosaveSchedule.RetryDelay;
        await DriveAutosaveAsync(terrain, saves: true, token).ConfigureAwait(false);
        Check(Offer() is { Generation: 3 } && !_autosaveFailing, "The blocked autosave did not settle.");
        await DriveAutosaveAsync(terrain, saves: true, token).ConfigureAwait(false);
        Check(Offer() is { Generation: 4 }, "The current world did not follow the settled autosave.");
        Check(ReferenceEquals(slot!.Checkpoint, manual) && File.ReadAllBytes(member).AsSpan().SequenceEqual(saved) &&
            !File.Exists(Path.Combine(root, id.ToString("N"), "volume.b")), "Autosaves changed the manual save.");

        VolumeCheckpoint? Offer() => VolumeWorldSlot.ReadAutosave(root, id, manual, settle: false).Checkpoint;
    }

    internal async Task ProveFailedReservationsAsync(VolumeStreamingCoordinator terrain, string autosaves, Action recover, CancellationToken token)
    {
        _autosaveProofTime += AutosaveSchedule.Interval;
        for (var attempt = 0; attempt < 3; attempt++)
        {
            await DriveAutosaveAsync(terrain, saves: false, token).ConfigureAwait(false);
            Check(Directory.GetDirectories(autosaves).Length == 0, "A failed autosave left its reservation behind.");
            _autosaveProofTime += AutosaveSchedule.RetryDelay;
        }
        recover();
        await DriveAutosaveAsync(terrain, saves: true, token).ConfigureAwait(false);
    }

    internal async Task ProveResumedAutosaveAsync(VolumeStreamingCoordinator terrain, string root, Guid id, CancellationToken token)
    {
        var resumed = slot!.Resume!;
        var manual = await ProveManualSaveAsync(terrain, 2, token).ConfigureAwait(false);
        Check(manual.Tick > resumed.Tick && manual.Player == resumed.Player && manual.Overlay.SequenceEqual(resumed.Overlay) &&
            manual.Game.SequenceEqual(resumed.Game), "The manual save lost the state that the autosave restored.");
        Check(VolumeWorldSlot.ReadAutosave(root, id, manual, settle: false).Checkpoint is null, "An autosave older than the manual save was offered.");
        await ProveNextAutosaveAsync(terrain, token).ConfigureAwait(false);
        Check(VolumeWorldSlot.ReadAutosave(root, id, manual, settle: false).Checkpoint is { Generation: 1 } next && next.Tick > manual.Tick,
            "The newest autosave was not offered.");
    }

    internal async Task<VolumeCheckpoint> ProveManualSaveAsync(VolumeStreamingCoordinator terrain, ulong generation, CancellationToken token)
    {
        var result = await SaveAsync(terrain, token).ConfigureAwait(false);
        Check(result.Status == VolumeSlotStatus.Committed && result.Checkpoint?.Generation == generation,
            $"The manual save did not commit ({result.Status}).");
        return result.Checkpoint!;
    }

    internal async Task ProveNextAutosaveAsync(VolumeStreamingCoordinator terrain, CancellationToken token)
    {
        _autosaveProofTime += AutosaveSchedule.Interval;
        await DriveAutosaveAsync(terrain, saves: true, token).ConfigureAwait(false);
    }

    internal async Task LandForAutosaveAsync(VolumeStreamingCoordinator terrain, CancellationToken token)
    {
        var player = (_ports.Committed.Read().Root as VolumeWorldRoot)?.Player ?? throw new InvalidOperationException("The fixture has no player.");
        PlanetVector foot;
        using (var lease = terrain.TryRead() ?? throw new InvalidOperationException("The fixture terrain is not readable."))
        {
            var up = FlightVector.Unit(player.Position);
            var (start, end) = (FlightVector.Add(player.Position, FlightVector.Scale(up, 2)), FlightVector.Add(player.Position, FlightVector.Scale(up, -1.5)));
            var contact = SweepGear(lease, start, end);
            Check(contact.Status == VolumeQueryStatus.Contact, $"The craft does not stand at the start ({contact.Status}).");
            foot = FlightVector.Add(start, FlightVector.Scale(FlightVector.Subtract(end, start), contact.Fraction));
        }
        _ = await PublishLandingAsync(terrain, player, new(foot, _published.TerrainRevision, 1), token).ConfigureAwait(false);
    }

    // The same check that opens a landed world in the game.
    internal void ConfirmAutosavedLanding(VolumeStreamingCoordinator terrain)
    {
        var landing = ReadInventory()?.Landing ?? throw new InvalidOperationException("The autosave lost the landing.");
        // The fixture publishes this selection without the renderer path that records it.
        _selection = SelectTerrain(reference!.FindSpawnCandidates().First(), East);
        _ = ConfirmRestoredLanding(terrain, landing);
    }

    // Calls the hook of the game loop until the autosave reports an outcome.
    private async Task DriveAutosaveAsync(VolumeStreamingCoordinator terrain, bool saves, CancellationToken token)
    {
        _autosaveStatus = null;
        var loop = TimeSpan.Zero;
        while (_autosaveStatus is null)
        {
            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            await UpdateAutosaveAsync(terrain, quiet: true, token).ConfigureAwait(false);
            var elapsed = System.Diagnostics.Stopwatch.GetElapsedTime(started);
            loop = elapsed > loop ? elapsed : loop;
            await Task.Delay(5, token).ConfigureAwait(false);
        }
        Console.WriteLine(FormattableString.Invariant($"Autosave longest game loop step {loop.TotalMilliseconds:F2} ms (diagnostic)."));
        Check(_autosaveFailing == !saves, $"Autosave outcome differs: {_autosaveStatus}");
    }
}
