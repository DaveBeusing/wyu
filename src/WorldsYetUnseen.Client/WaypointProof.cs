using System.Collections.Immutable;
using System.Numerics;
using Groundwork.Core;
using Groundwork.Persistence;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static System.Buffers.Binary.BinaryPrimitives;
using static WorldsYetUnseen.Client.LocalEditReusePreviewProof;

namespace WorldsYetUnseen.Client;

/// <summary>Rules and save section of the waypoints, without a world.</summary>
internal static class WaypointProof
{
    internal static void VerifyRules()
    {
        var place = new PlanetVector(1, 4000, 2);
        var state = WaypointState.Empty;
        Check(state.SuggestName() == "Waypoint 1" && state.TryRemove(0, out _) == WaypointChangeStatus.NotFound &&
            state.TrySelect(0, out _) == WaypointChangeStatus.NotFound, "An empty list has a waypoint.");
        Check(state.TryAdd(place, "Cave", out state) == WaypointChangeStatus.Applied && state.Target == 0, "A new waypoint is not shown.");
        Check(state.TryAdd(place, "cave", out var same) == WaypointChangeStatus.NameInUse && ReferenceEquals(same, state), "A name was used twice.");
        foreach (var name in new[] { "", " Cave", "Cave ", "a\nb", new string('a', WorldName.MaximumLength + 1) })
            Check(state.TryAdd(place, name, out _) == WaypointChangeStatus.InvalidName &&
                state.TryRename(0, name, out _) == WaypointChangeStatus.InvalidName, $"The name '{name}' was accepted.");
        Check(state.TryAdd(new(double.NaN, 0, 0), "Nowhere", out _) == WaypointChangeStatus.InvalidPosition, "A waypoint has no place.");
        Check(state.TryRename(0, "CAVE", out state) == WaypointChangeStatus.Applied && state.Items[0].Name == "CAVE", "A waypoint cannot change its case.");
        while (state.Items.Length < WaypointState.Maximum)
            Check(state.TryAdd(place, state.SuggestName(), out state) == WaypointChangeStatus.Applied, "The list is full too early.");
        Check(state.TryAdd(place, "One more", out _) == WaypointChangeStatus.Full, "The list has no limit.");
        Check(state.TrySelect(5, out state) == WaypointChangeStatus.Applied && state.TryRemove(2, out var before) == WaypointChangeStatus.Applied &&
            before.Items[before.Target!.Value] == state.Items[5] && state.TryRemove(7, out var after) == WaypointChangeStatus.Applied &&
            after.Target == 5 && state.TryRemove(5, out var gone) == WaypointChangeStatus.Applied && gone.Target is null,
            "Deleting a waypoint changed which one is shown.");
    }

    internal static void VerifySaves()
    {
        var planet = new ReferencePlanet(new Guid("00112233-4455-6677-8899-aabbccddeeff"), 42).Descriptor;
        var player = new PlanetWalkState(new(0, planet.RadiusMeters, 0), new(1, 0, 0), default);
        var landing = new ProceduralLanding(player.Position, 5, 100);
        var craft = ModularCraftFixture.Create(new(0, planet.RadiusMeters + 3, 0), PlanetFlightOrientation.Identity);
        var bodies = Enumerable.Range(0, LooseBodyCheckpoint.MaximumBodies).Select(slot => new LooseBodySnapshot(new(slot, 1),
            new(new(slot, planet.RadiusMeters + 2, 0), Quaternion.Identity, default, default), new(.18, .8, .1), 5, false, VolumeQueryStatus.Contact)).ToArray();
        var section = new byte[LooseBodyCheckpoint.Limit];
        Check(LooseBodyCheckpoint.Write(bodies, section) == section.Length, "The loose body fixture is invalid.");

        // The longest names: 24 characters with three bytes each.
        var full = WaypointState.Empty;
        for (var index = 0; index < WaypointState.Maximum; index++)
            Check(full.TryAdd(new(index, planet.RadiusMeters, -index), new string((char)('\u4e00' + index), WorldName.MaximumLength), out full) ==
                WaypointChangeStatus.Applied, "The full list is invalid.");
        Check(full.TrySelect(3, out full) == WaypointChangeStatus.Applied, "The full list has no target.");
        Check(WaypointState.Empty.TryAdd(player.Position, "Höhle 1", out var one) == WaypointChangeStatus.Applied && one.TrySelect(null, out one) ==
            WaypointChangeStatus.Applied, "The short list is invalid.");

        var largest = 0;
        foreach (var savedLanding in new ProceduralLanding?[] { null, landing })
        foreach (var savedCraft in new ModularCraftState?[] { null, craft })
        foreach (var loose in new[] { [], section })
        {
            var plain = Encode(WaypointState.Empty);
            var old = new byte[VolumeCheckpoint.MaximumGameBytes];
            var oldLength = InventoryCheckpoint.Write(InventoryState.Starter, ConstructionState.Empty, savedLanding, player, 5, 123, savedCraft, loose, old);
            Check(plain.AsSpan().SequenceEqual(old.AsSpan(0, oldLength)) && !plain.AsSpan().StartsWith("WYUGAME4"u8),
                "A world without waypoints is saved in another format.");
            Check(Decode(plain, out var none) == SaveGameValidation.Valid && ReferenceEquals(none, WaypointState.Empty), "An older save has waypoints.");
            foreach (var waypoints in new[] { one, full })
            {
                var bytes = Encode(waypoints);
                largest = Math.Max(largest, bytes.Length - plain.Length);
                var status = InventoryCheckpoint.Read(Save(bytes), out var items, out var construction, out var readLanding, out var tick,
                    out var readCraft, out var readBodies, out var read);
                Check(bytes.AsSpan().StartsWith("WYUGAME4"u8) && InventoryCheckpoint.IsCurrent(bytes) &&
                    status == SaveGameValidation.Valid && Same(read, waypoints), "Waypoints did not survive a save.");
                Check(items is not null && items.OreCount == InventoryState.Starter.OreCount && construction is { Blocks.IsEmpty: true } &&
                    readLanding == savedLanding && tick == 123 && readCraft == savedCraft && (readBodies?.Length ?? 0) == (loose.Length == 0 ? 0 : bodies.Length),
                    "Waypoints changed another part of the save.");
                var again = new byte[bytes.Length];
                Check(InventoryCheckpoint.Write(items!, construction!, readLanding, player, 5, tick, readCraft, loose, read, again) == bytes.Length &&
                    again.AsSpan().SequenceEqual(bytes), "A second save differs.");
            }

            byte[] Encode(WaypointState waypoints)
            {
                var bytes = new byte[VolumeCheckpoint.MaximumGameBytes];
                var length = InventoryCheckpoint.Write(InventoryState.Starter, ConstructionState.Empty, savedLanding, player, 5, 123, savedCraft, loose, waypoints, bytes);
                Check(length > 0, "The save exceeds its budget.");
                return bytes[..length];
            }
        }
        VerifyDamage();
        Console.WriteLine($"Waypoints: a full list adds {largest} bytes, also beside a craft and {LooseBodyCheckpoint.MaximumBodies} loose bodies.");

        void VerifyDamage()
        {
            var buffer = new byte[WaypointState.BytesLimit];
            var valid = buffer[..one.Write(buffer)];
            Check(WaypointState.Read(valid, out var read) == SaveGameValidation.Valid && Same(read, one), "The section did not load.");
            for (var length = 0; length < valid.Length; length++)
                Check(WaypointState.Read(valid.AsSpan(0, length), out _) == SaveGameValidation.Malformed, $"A section of {length} bytes loaded.");
            Check(WaypointState.Read([.. valid, 0], out _) == SaveGameValidation.Malformed, "Extra bytes loaded.");
            Damage(bytes => bytes[0] = 2, SaveGameValidation.Unsupported, "a future version");
            Damage(bytes => bytes[2] = 0, SaveGameValidation.Malformed, "an empty list");
            Damage(bytes => bytes[2] = WaypointState.Maximum + 1, SaveGameValidation.Malformed, "too many waypoints");
            Damage(bytes => bytes[3] = 2, SaveGameValidation.Malformed, "a missing target");
            Damage(bytes => WriteDoubleLittleEndian(bytes.AsSpan(4), double.NaN), SaveGameValidation.Malformed, "no position");
            Damage(bytes => bytes[29] = (byte)'\n', SaveGameValidation.Malformed, "a line break in the name");
            Damage(bytes => bytes[30] = 0xff, SaveGameValidation.Malformed, "invalid UTF-8");

            var save = new byte[VolumeCheckpoint.MaximumGameBytes];
            save = save[..InventoryCheckpoint.Write(InventoryState.Starter, ConstructionState.Empty, landing, player, 5, 123, null, [], one, save)];
            var other = InventoryCheckpoint.HeaderBytes + ReadUInt16LittleEndian(save.AsSpan(8)) + ReadUInt16LittleEndian(save.AsSpan(10));
            WriteUInt16LittleEndian(save.AsSpan(other + 8), ushort.MaxValue);
            Check(Decode(save, out _) == SaveGameValidation.Malformed, "A section longer than the save loaded.");
            save[7] = (byte)'9';
            Check(Decode(save, out _) == SaveGameValidation.Unsupported, "An unknown save format loaded.");

            void Damage(Action<byte[]> change, SaveGameValidation expected, string what)
            {
                var bytes = valid.ToArray();
                change(bytes);
                Check(WaypointState.Read(bytes, out var damaged) == expected && ReferenceEquals(damaged, WaypointState.Empty), $"A section with {what} loaded.");
            }
        }

        VolumeCheckpoint Save(byte[] game) => new(new(Guid.NewGuid(), 0, Guid.NewGuid()), Guid.NewGuid(), planet, 7, 5, new byte[8], game, player: player);

        SaveGameValidation Decode(byte[] game, out WaypointState waypoints) =>
            InventoryCheckpoint.Read(Save(game), out _, out _, out _, out _, out _, out _, out waypoints);
    }

    internal static bool Same(WaypointState left, WaypointState right) => left.Target == right.Target && left.Items.SequenceEqual(right.Items);
}

internal static partial class GameHost
{
    /// <summary>Rules, save section and keys. Needs no save slot, so it also runs outside Windows.</summary>
    internal static void VerifyWaypointList()
    {
        WaypointProof.VerifyRules();
        WaypointProof.VerifySaves();
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        RunEditProofWorld(world => VolumeExploration.VerifyWaypointKeysAsync(world, cancel.Token));
        Console.WriteLine("PASS: waypoints are set, named, shown and deleted by key; refusals name their reason.");
    }

    /// <summary>Sets waypoints with the real keys and follows them through a manual save, an autosave and Continue.</summary>
    internal static void VerifyWaypoints(string fixtureRoot)
    {
        var root = Path.Combine(fixtureRoot, "waypoint-worlds", "v2");
        WaypointState saved = WaypointState.Empty, autosaved = WaypointState.Empty;
        using (var slot = VolumeWorldSlot.Create(root, 42, VolumeWorldSlot.WorldProfile.Reference))
        {
            slot.EnableAutosave();
            RunAutosaveSession(slot, async (exploration, terrain, token) =>
                (saved, autosaved) = await exploration.ProveWaypointKeysAsync(terrain, exploration.SavedPlayer, token).ConfigureAwait(false));
        }
        var id = VolumeWorldSlot.List(root).Single();
        foreach (var autosave in new[] { false, true })
        {
            using var slot = VolumeWorldSlot.Open(root, id, out _);
            var offer = VolumeWorldSlot.ReadAutosave(root, id, slot!.Checkpoint, settle: true).Checkpoint;
            Check(offer is not null && (!autosave || slot.TryResume(offer)), "An autosave with waypoints cannot be continued.");
            RunAutosaveSession(slot, (exploration, terrain, token) =>
            {
                exploration.ProveWaypoints(autosave ? autosaved : saved);
                return Task.CompletedTask;
            });
        }
        Console.WriteLine("PASS: waypoints set by key survive Save, autosave and Continue.");
    }
}

internal sealed partial class VolumeExploration
{
    internal void ProveWaypoints(WaypointState expected) =>
        Check(ReadInventory() is { } root && WaypointProof.Same(root.Waypoints, expected), "Continue restored other waypoints.");

    internal PlanetWalkState SavedPlayer => (_ports.Committed.Read().Root as VolumeWorldRoot)?.Player ??
        throw new InvalidOperationException("The fixture has no player.");

    internal static async Task<bool> VerifyWaypointKeysAsync(WorldSafetyPorts world, CancellationToken token)
    {
        var planet = new ReferencePlanet(new Guid("87ac32eb-b206-4aa9-8a58-c066e950e678"), 42);
        using var exploration = new VolumeExploration(world, planet, null!, null, null, null, null, freeTestWorld: true);
        using var terrain = exploration.CreateTerrain(restore: false);
        var player = new PlanetWalkState(HomeBeacon.Find(planet)!.Value, East, default);
        await exploration.PublishScanTerrainAsync(terrain, player.Position, token).ConfigureAwait(false);
        exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
        await exploration.ProveWaypointKeysAsync(terrain, player, token).ConfigureAwait(false);
        exploration._waypoints.Open();
        terrain.Stop();
        Check(exploration.HoldClosedTerrain(terrain) && !exploration.PanelOpen, "Closed terrain left the list open.");
        return true;
    }

    internal async Task<(WaypointState Saved, WaypointState Autosaved)> ProveWaypointKeysAsync(VolumeStreamingCoordinator terrain,
        PlanetWalkState player, CancellationToken token)
    {
        ulong sequence = 0;
        var items = ReadInventory()!.Items;
        Check(!await PressAsync(InputControl.N).ConfigureAwait(false), "A closed list took a key.");
        await PressAsync(InputControl.M).ConfigureAwait(false);
        Check(PanelOpen && Panel().Contains("> Home beacon · 0 m", StringComparison.Ordinal), $"The list is wrong: {Panel()}");
        await PressAsync(InputControl.X).ConfigureAwait(false);
        Check(_waypoints.Notice == "The home beacon cannot be renamed or deleted.", "The home beacon was deleted.");

        // Accept the suggested name, then cancel one.
        await PressAsync(InputControl.N).ConfigureAwait(false);
        await PressAsync(InputControl.Enter).ConfigureAwait(false);
        Check(State().Items is [{ Name: "Waypoint 1" } first] && first.Position == player.Position && State().Target == 0, "The waypoint is not here.");
        await PressAsync(InputControl.N).ConfigureAwait(false);
        await PressAsync(InputControl.Escape).ConfigureAwait(false);
        Check(State().Items.Length == 1 && PanelOpen, "A canceled name set a waypoint or closed the list.");

        // Typing M and N belongs to the name.
        await PressAsync(InputControl.Down).ConfigureAwait(false);
        await PressAsync(InputControl.R).ConfigureAwait(false);
        for (var index = 0; index < "Waypoint 1".Length; index++)
            await PressAsync(InputControl.Backspace).ConfigureAwait(false);
        await PressAsync(InputControl.Enter).ConfigureAwait(false);
        Check(Panel().Contains(WaypointCommand.Result(WaypointChangeStatus.InvalidName), StringComparison.Ordinal) && State().Items[0].Name == "Waypoint 1", "An empty name was accepted.");
        await PressAsync(InputControl.Escape).ConfigureAwait(false);
        await PressAsync(InputControl.R).ConfigureAwait(false);
        await PressAsync(InputControl.End).ConfigureAwait(false);
        await PressAsync(InputControl.M).ConfigureAwait(false);
        await PressAsync(InputControl.N).ConfigureAwait(false);
        await PressAsync(InputControl.Enter).ConfigureAwait(false);
        Check(State().Items[0].Name == "Waypoint 1mn", $"The new name is {State().Items[0].Name}.");
        Check(DescribeTargetWaypoint(player) == "Waypoint 1mn 0 m\nYou are here.", "The shown waypoint has the wrong text.");
        await PressAsync(InputControl.Enter).ConfigureAwait(false);
        Check(State().Target is null && DescribeTargetWaypoint(player) is null, "The waypoint is still shown.");
        var saved = State();
        Check(slot is null || (await SaveAsync(terrain, token).ConfigureAwait(false)).Status == VolumeSlotStatus.Committed, "The manual save failed.");

        while (State().Items.Length < WaypointState.Maximum)
        {
            await PressAsync(InputControl.N).ConfigureAwait(false);
            await PressAsync(InputControl.Enter).ConfigureAwait(false);
        }
        await PressAsync(InputControl.N).ConfigureAwait(false);
        Check(!_waypoints.IsTyping && _waypoints.Notice == WaypointCommand.Result(WaypointChangeStatus.Full), "A full list asked for a name.");
        await PressAsync(InputControl.End).ConfigureAwait(false);
        var menu = Panel();
        Check(menu.Contains($"> {State().Items[^1].Name} · 0 m · shown", StringComparison.Ordinal) && menu.Split('\n').Length < 20, $"The end of the list is wrong: {menu}");
        await PressAsync(InputControl.X).ConfigureAwait(false);
        await PressAsync(InputControl.Enter).ConfigureAwait(false);
        Check(State().Items.Length == WaypointState.Maximum, "A deletion does not start on the safe answer.");
        await PressAsync(InputControl.X).ConfigureAwait(false);
        await PressAsync(InputControl.Right).ConfigureAwait(false);
        await PressAsync(InputControl.Enter).ConfigureAwait(false);
        Check(State().Items.Length == WaypointState.Maximum - 1 && State().Target is null, "The waypoint was not deleted.");
        await PressAsync(InputControl.Escape).ConfigureAwait(false);
        Check(!PanelOpen && ReferenceEquals(items, ReadInventory()!.Items), "The list stayed open or changed the inventory.");
        if (slot is not null)
            await ProveNextAutosaveAsync(terrain, token).ConfigureAwait(false);
        return (saved, State());

        string Panel() => _waypointsShown.Text;
        WaypointState State() => ReadInventory()!.Waypoints;

        Task<bool> PressAsync(InputControl control) => HandleWaypointsAsync(terrain, player, new InputSnapshot(++sequence,
            [new(InputEventKind.Pressed, InputDevice.Keyboard, control, sequence, 0, default, 0)], ImmutableArray.Create(control), null, false), token);
    }
}
