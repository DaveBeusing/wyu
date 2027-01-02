using System.Collections.Immutable;
using System.Diagnostics;
using System.Numerics;
using Groundwork.Core;
using Groundwork.Persistence;
using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using WorldsYetUnseen.Interface;
using static System.Buffers.Binary.BinaryPrimitives;
using static WorldsYetUnseen.Client.FlightVector;
using static WorldsYetUnseen.Client.LocalEditReusePreviewProof;

namespace WorldsYetUnseen.Client;

/// <summary>Save section, world manifest and shapes of the old outposts, without a renderer.</summary>
internal static class OutpostProof
{
    internal static void VerifySaves()
    {
        var planet = new ReferencePlanet(new Guid("00112233-4455-6677-8899-aabbccddeeff"), 42).Descriptor;
        var player = new PlanetWalkState(new(0, planet.RadiusMeters, 0), new(1, 0, 0), default);
        var craft = ModularCraftFixture.Create(new(0, planet.RadiusMeters + 3, 0), PlanetFlightOrientation.Identity);
        var loose = new byte[LooseBodyCheckpoint.Limit];
        Check(LooseBodyCheckpoint.Write([.. Enumerable.Range(0, LooseBodyCheckpoint.MaximumBodies).Select(slot => new LooseBodySnapshot(new(slot, 1),
            new(new(slot, planet.RadiusMeters + 2, 0), Quaternion.Identity, default, default), new(.18, .8, .1), 5, false, VolumeQueryStatus.Contact))], loose) ==
            loose.Length, "The loose body fixture is invalid.");
        var waypoints = WaypointState.Empty;
        while (waypoints.Items.Length < WaypointState.Maximum)
            Check(waypoints.TryAdd(new(waypoints.Items.Length, planet.RadiusMeters, 0), new((char)('\u4e00' + waypoints.Items.Length), WorldName.MaximumLength), out waypoints) ==
                WaypointChangeStatus.Applied, "The waypoint fixture is invalid.");
        var hurt = PlayerLife.New with { State = new(5000, 0, 0, 0) };

        var few = new OutpostState([new(3, 0b101, []), new(42, 0, [1UL << 63, 0, 7]), new(900, 1, [5])]);
        var full = new OutpostState([.. Enumerable.Range(0, 12).Select(static number => new OutpostChange((ushort)number, 255,
            [.. Enumerable.Repeat(ulong.MaxValue, number < 11 ? OutpostChange.MaximumWords : 4)]))]);
        Check(few.IsValid() && full.IsValid() && full.EncodedBytes > OutpostState.BytesLimit - OutpostChange.MaximumWords * 8, "The outpost fixture is invalid.");
        var most = 0;
        foreach (var life in new[] { PlayerLife.New, hurt })
        foreach (var savedCraft in new ModularCraftState?[] { null, craft })
        foreach (var bodies in new[] { [], loose })
        foreach (var places in new[] { WaypointState.Empty, waypoints })
        {
            var old = new byte[VolumeCheckpoint.MaximumGameBytes];
            old = old[..InventoryCheckpoint.Write(InventoryState.Starter, ConstructionState.Empty, null, player, 5, 123, savedCraft, bodies, places, PowerState.Empty, life, old)];
            Check(Encode(OutpostState.Empty).AsSpan().SequenceEqual(old), "A world with untouched outposts is saved in another format.");
            foreach (var state in new[] { few, full })
            {
                var bytes = Encode(state);
                var start = InventoryCheckpoint.HeaderBytes + ReadUInt16LittleEndian(bytes.AsSpan(8)) + ReadUInt16LittleEndian(bytes.AsSpan(10));
                most = Math.Max(most, bytes.Length - start + InventoryCheckpoint.HeaderBytes);
                Check(bytes.AsSpan().StartsWith("WYUGAME7"u8) && InventoryCheckpoint.IsCurrent(bytes) &&
                    bytes.AsSpan().EndsWith(old.AsSpan(start)), "The section does not hold the other parts of the world unchanged.");
                Check(InventoryCheckpoint.Read(Save(bytes), out var items, out var blocks, out var landing, out var tick, out var readCraft, out var readBodies,
                    out var readPlaces, out var power, out var readLife, out var read) == SaveGameValidation.Valid && Same(read, state) &&
                    readCraft == savedCraft && (readBodies?.Length ?? 0) == (bodies.Length == 0 ? 0 : LooseBodyCheckpoint.MaximumBodies) &&
                    WaypointProof.Same(readPlaces, places) && readLife == life, "The outposts or another part did not survive a save.");
                var again = new byte[bytes.Length];
                Check(InventoryCheckpoint.Write(items!, blocks!, landing, player, 5, tick, readCraft, bodies, readPlaces, power, readLife, read, again) == bytes.Length &&
                    again.AsSpan().SequenceEqual(bytes), "A second save differs.");
            }

            byte[] Encode(OutpostState state)
            {
                var bytes = new byte[VolumeCheckpoint.MaximumGameBytes];
                var length = InventoryCheckpoint.Write(InventoryState.Starter, ConstructionState.Empty, null, player, 5, 123, savedCraft, bodies, places,
                    PowerState.Empty, life, state, bytes);
                Check(length > 0, "The save exceeds its budget.");
                return bytes[..length];
            }
        }
        // Every other section at its own limit still leaves room for the largest list of changes.
        most += 12 + PowerCheckpoint.BytesLimit + LifeCheckpoint.BytesWithBed - LifeCheckpoint.Bytes + 36;
        Check(most <= InventoryCheckpoint.OtherBytesLimit, $"All sections together need {most} bytes.");

        var section = new byte[OutpostState.BytesLimit];
        section = section[..OutpostCheckpoint.Write(few, section)];
        for (var length = 0; length < section.Length; length++)
            Check(OutpostCheckpoint.Read(section.AsSpan(0, length), out _) == SaveGameValidation.Malformed, $"A section of {length} bytes loaded.");
        Check(OutpostCheckpoint.Read([.. section, 0], out _) == SaveGameValidation.Malformed, "Extra bytes loaded.");
        Damage(bytes => bytes[0]++, SaveGameValidation.Unsupported, "a future version");
        Damage(bytes => bytes[2] = 0, SaveGameValidation.Malformed, "no outposts");
        Damage(bytes => bytes[3] = 255, SaveGameValidation.Malformed, "too many outposts");
        Damage(bytes => bytes[4] = 42, SaveGameValidation.Malformed, "one outpost twice");
        Damage(bytes => bytes[6] = 0, SaveGameValidation.Malformed, "an outpost without a change");
        Damage(bytes => bytes[7] = 255, SaveGameValidation.Malformed, "too many parts");
        Damage(bytes => bytes.AsSpan(^8).Clear(), SaveGameValidation.Malformed, "an empty last word");
        Console.WriteLine($"PASS: changed outposts use at most {OutpostState.BytesLimit} bytes, and all sections together {most} of {InventoryCheckpoint.OtherBytesLimit}. Untouched ones change no byte.");

        VolumeCheckpoint Save(byte[] game) => new(new(Guid.NewGuid(), 0, Guid.NewGuid()), Guid.NewGuid(), planet, 7, 5, new byte[8], game, player: player);

        void Damage(Action<byte[]> change, SaveGameValidation expected, string fault)
        {
            var bytes = section.ToArray();
            change(bytes);
            Check(OutpostCheckpoint.Read(bytes, out var read) == expected && ReferenceEquals(read, OutpostState.Empty), $"A section with {fault} loaded.");
        }
    }

    internal static bool Same(OutpostState left, OutpostState right) => left.Changes.Length == right.Changes.Length &&
        left.Changes.Zip(right.Changes).All(static pair => pair.First.Number == pair.Second.Number && pair.First.Opened == pair.Second.Opened &&
            pair.First.Taken.SequenceEqual(pair.Second.Taken));

    /// <summary>Only a world that a player starts from now on has outposts, and its copies keep them.</summary>
    internal static void VerifyManifests(string root)
    {
        foreach (var profile in Enum.GetValues<VolumeWorldSlot.WorldProfile>())
        {
            var seed = profile == VolumeWorldSlot.WorldProfile.Cave ? CavePlanet.Seed : 42;
            using var old = VolumeWorldSlot.Create(root, seed, profile);
            using var created = VolumeWorldSlot.CreateNew(root, seed, profile);
            var allowed = profile is VolumeWorldSlot.WorldProfile.Reference or VolumeWorldSlot.WorldProfile.SummitSea or
                VolumeWorldSlot.WorldProfile.AlpineSummitSea;
            var (before, after) = (Manifest(old.Id), Manifest(created.Id));
            Check(!old.HasOutposts && before.Length == 49 && before.AsSpan().StartsWith("WYUVOL05"u8), $"The older kind of {profile} world changed.");
            var wrecks = profile is VolumeWorldSlot.WorldProfile.SummitSea or VolumeWorldSlot.WorldProfile.AlpineSummitSea;
            Check(created.HasOutposts == allowed && created.HasWrecks == wrecks && after.Length == (wrecks ? 51 : allowed ? 50 : 49) &&
                after.AsSpan().StartsWith(wrecks ? "WYUVOL07"u8 : allowed ? "WYUVOL06"u8 : "WYUVOL05"u8),
                $"A new {profile} world has the wrong manifest.");
            if (!allowed)
                continue;
            foreach (var version in wrecks ? new[] { 49, 50 } : [49])
            {
                var other = after.ToArray();
                other[version]++;
                File.WriteAllBytes(Path.Combine(root, $"{created.Id:N}.wyu"), other);
                Check(VolumeWorldSlot.Open(root, created.Id, out var status) is null && status == VolumeSlotStatus.Incompatible,
                    "A world with outposts or wrecks of another version opened.");
            }
            File.WriteAllBytes(Path.Combine(root, $"{created.Id:N}.wyu"), after);
        }
        Console.WriteLine("PASS: worlds from before the outposts keep their manifest; only new worlds on planets with open land have outposts.");

        byte[] Manifest(Guid id) => File.ReadAllBytes(Path.Combine(root, $"{id:N}.wyu"));
    }

    internal static void VerifyShapes()
    {
        foreach (var kind in Enum.GetValues<OutpostPartKind>())
        {
            var found = OutpostModels.Find(kind, out var turn);
            if (WreckModels.Find(kind) is >= 0 and var torn)
            {
                VerifyWreckShape(kind, torn);
                continue;
            }
            if (found < 0)
            {
                Check(OutpostPart.BlockType(kind) is not null, $"{kind} has no shape.");
                continue;
            }
            var size = OutpostPart.Size(kind);
            var extent = new Vector3(size.X, size.Y, size.Z) / 8;
            foreach (var mesh in new[] { OutpostModels.Get(found).Near, OutpostModels.Get(found).Far })
            {
                var (low, high) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
                foreach (var position in mesh.Positions)
                {
                    var place = Vector3.Transform(position, turn);
                    (low, high) = (Vector3.Min(low, place), Vector3.Max(high, place));
                }
                Check(Vector3.Distance(high, extent) < 1e-4f && Vector3.Distance(low, -extent) < 1e-4f, $"{kind} does not fill its box: {low} to {high}.");
            }
            ConstructionModelProof.CheckFlicker(kind, OutpostModels.Get(found).Near);
            Check(OutpostModels.Get(found).Near.Indices.Length <= 3 * ConstructionModels.MaximumNearTriangles, $"{kind} has too many triangles.");
        }
        // Patches lie with their rim in the surface, and nothing reaches far enough to hide a window.
        foreach (var kind in new[] { WearKind.Layer, WearKind.Drift })
        {
            var (near, far) = WearModels.Get(WearModels.Find(kind));
            foreach (var mesh in new[] { near, far })
            {
                Check(mesh.Positions.ToArray().All(static point => point.Y is > -.05f and < .5f && MathF.Abs(point.X) < .75f), $"{kind} is too large.");
                for (var index = 0; index < mesh.Indices.Length; index += 3)
                {
                    var (a, b, c) = (mesh.Positions[(int)mesh.Indices[index]], mesh.Positions[(int)mesh.Indices[index + 1]], mesh.Positions[(int)mesh.Indices[index + 2]]);
                    Check(Vector3.Cross(b - a, c - a).Y >= 0 == TopCounts(), $"{kind} shows its lower side.");
                }
            }
            Check(far.Indices.Length * 2 < near.Indices.Length && near.Indices.Length <= 3 * 200, $"{kind} has too many triangles.");
        }
        // The same turn puts the shape and the box of a part into the same place.
        for (byte quarter = 0; quarter < 4; quarter++)
        {
            var box = new OutpostPart(OutpostPartKind.Wall, 0, 0, 0, quarter).Box(new(default, new(1, 0, 0), new(0, 1, 0), new(0, 0, 1)));
            var turned = Vector3.Abs(Vector3.Transform(new(.5f, 1.25f, .125f), OutpostModels.Turn(quarter)));
            Check(Vector3.Distance(turned, new((float)box.HalfExtent.X, (float)box.HalfExtent.Y, (float)box.HalfExtent.Z)) < 1e-4f, "A turned wall leaves its box.");
        }
        Console.WriteLine("PASS: every part of an outpost or a wreck fills its box.");
    }

    // Whether the order of the triangles on top of a block counts as up.
    private static bool TopCounts()
    {
        var block = ConstructionVisuals.BuildMesh(Vector3.One);
        var (a, b, c) = (block.Positions[(int)block.Indices[0]], block.Positions[(int)block.Indices[1]], block.Positions[(int)block.Indices[2]]);
        return Vector3.Dot(Vector3.Cross(b - a, c - a), a + b + c) > 0;
    }

    // A torn part has holes in its outline, but it reaches every side of its box.
    private static void VerifyWreckShape(OutpostPartKind kind, int shape)
    {
        var size = OutpostPart.Size(kind);
        var extent = new Vector3(size.X, size.Y, size.Z) / 8;
        Check(Vector3.Distance(extent, WreckModels.Extent(shape)) < 1e-6f, $"{kind} has another size than its box.");
        var (near, far) = WreckModels.Get(shape);
        foreach (var mesh in new[] { near, far })
        {
            var (low, high) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
            foreach (var position in mesh.Positions)
                (low, high) = (Vector3.Min(low, position), Vector3.Max(high, position));
            var (below, above) = (low + extent, extent - high);
            Check(Vector3.Min(below, above) is { X: > -1e-5f, Y: > -1e-5f, Z: > -1e-5f } && Vector3.Max(below, above) is { X: < .08f, Y: < .08f, Z: < .08f },
                $"{kind} does not fill its box: {low} to {high}.");
        }
        Check(near.Indices.Length <= 3 * WreckModels.MaximumTriangles && far.Indices.Length * 3 <= near.Indices.Length * 2, $"{kind} has {near.Indices.Length / 3} and {far.Indices.Length / 3} triangles.");
    }
}

internal static partial class GameHost
{
    /// <summary>Searches a crate, takes a wall down, saves and continues in a real world with outposts. Needs no renderer and no save slot.</summary>
    internal static void VerifyOutposts()
    {
        OutpostProof.VerifySaves();
        OutpostProof.VerifyShapes();
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        foreach (var (profile, wrecks) in new[]
        {
            (ReferenceWorld.FarHorizon, false), (ReferenceWorld.SummitSea, false), (ReferenceWorld.SummitSea, true),
            (ReferenceWorld.AlpineSummitSea, false), (ReferenceWorld.AlpineSummitSea, true),
        })
        {
            var planet = new ReferencePlanet(new Guid("87ac32eb-b206-4aa9-8a58-c066e950e678"), 42, profile, wrecks);
            var saved = RunEditProofWorld(world => VolumeExploration.ProveOutpostAsync(world, planet, null, cancel.Token),
                initialState: static id => new CaveInventory(id, InventoryState.Empty));
            Check(InventoryCheckpoint.Read(saved, out var items, out var blocks, out _, out _, out _, out _, out _, out _, out var life, out var changes) ==
                SaveGameValidation.Valid && changes.Changes is [{ Opened: not 0, Taken.Length: > 0 }], "The save lost a change of a site.");
            var again = RunEditProofWorld(world => VolumeExploration.ProveOutpostAsync(world, planet, saved, cancel.Token), saved.Tick,
                id => new CaveInventory(id, items!) { Construction = blocks!, Life = life, Outposts = changes });
            Check(again.Game.SequenceEqual(saved.Game), "Continue changed a site or an item.");
            Console.WriteLine($"PASS: {profile}: a searched crate and a {(wrecks ? "hull panel" : "wall")} that was taken down stay so after Continue.");
        }
    }

    /// <summary>Which worlds have outposts, through Save, copy and autosave.</summary>
    internal static void VerifyOutpostWorlds(string fixtureRoot)
    {
        OutpostProof.VerifyManifests(Path.Combine(fixtureRoot, "outposts", "manifests", "v2"));
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        foreach (var ruins in Enum.GetValues<VolumeWorldSlot.WorldRuinSet>())
        {
            var (outposts, wrecks) = (ruins >= VolumeWorldSlot.WorldRuinSet.Outposts, ruins >= VolumeWorldSlot.WorldRuinSet.OutpostsAndWrecks);
            var root = Path.Combine(fixtureRoot, "outposts", ruins.ToString(), "v2");
            Guid id;
            using (var slot = VolumeWorldSlot.Create(root, 42, wrecks ? VolumeWorldSlot.WorldProfile.AlpineSummitSea : VolumeWorldSlot.WorldProfile.Reference, ruins))
            {
                id = slot.Id;
                _ = RunEditProofWorld(world => VolumeExploration.ProveBiomeCheckpoint(world, slot, cancel.Token));
                slot.EnableAutosave();
                using var autosave = slot.ReserveAutosave();
                Check(autosave.HasOutposts == outposts && autosave.HasWrecks == wrecks, "An autosave has other outposts than its world.");
                autosave.RemoveUnused();
            }
            var copied = VolumeWorldSlot.CopyWorld(root, id).World ?? throw new InvalidOperationException("The world cannot be copied.");
            foreach (var world in new[] { id, copied })
            {
                using var opened = VolumeWorldSlot.Open(root, world, out var status);
                using var chosen = VolumeWorldSlot.OpenForCatalogue(root, world, out var chosenStatus);
                Check(status == VolumeSlotStatus.Loaded && chosenStatus == VolumeSlotStatus.Loaded && opened!.HasOutposts == outposts &&
                    chosen!.HasOutposts == outposts && opened.HasWrecks == wrecks && chosen.HasWrecks == wrecks &&
                    opened.Planet!.Crashes.SequenceEqual(chosen.Planet!.Crashes) && opened.Planet.Crashes.IsEmpty != wrecks, "A continued or copied world has other outposts.");
            }
        }
    }
}

internal sealed partial class VolumeExploration
{
    /// <param name="earlier">The save of a session that changed the outpost, or null for an untouched one.</param>
    internal static async Task<VolumeCheckpoint> ProveOutpostAsync(WorldSafetyPorts world, ReferencePlanet planet, VolumeCheckpoint? earlier, CancellationToken token)
    {
        var (outposts, wrecks) = (new OutpostSites(planet), new WreckSites(planet));
        // A world with wrecks proves one of them. Its outposts are the same as in any other world.
        var sites = planet.Crashes.IsEmpty ? (IRuinSites)outposts : new WorldRuins(outposts, wrecks);
        using var exploration = new VolumeExploration(world, planet, null!, null, null, null, null) { UnsavedPlanet = true, Outposts = sites };
        using var terrain = exploration.CreateTerrain(restore: false);
        exploration._tick = earlier?.Tick ?? 0;
        var candidates = planet.Crashes.IsEmpty ? Enumerable.Range(0, outposts.Count).Select(outposts.Get) : Enumerable.Range(0, wrecks.Crashes.Length).Select(wrecks.Get);
        var site = candidates.OfType<OutpostSite>().First(static site => site.Plan.Parts.Any(static part => part.Kind == OutpostPartKind.Crate));
        await exploration.PublishScanTerrainAsync(terrain, site.Anchor.Position, token).ConfigureAwait(false);
        exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
        exploration.ObserveOutposts(site.Anchor.Position);
        await exploration.ProveOutpostAsync(terrain, site, planet, continued: earlier is not null, token).ConfigureAwait(false);
        terrain.Stop();
        var state = exploration.ReadInventory()!;
        var game = new byte[VolumeCheckpoint.MaximumGameBytes];
        var length = InventoryCheckpoint.Write(state.Items, state.Construction, null, exploration.SavedPlayer, 1, 5, null, [], state.Waypoints, state.Power,
            state.Life, state.Outposts, game);
        Check(length > 0, "The outpost cannot be saved.");
        return new(new(Guid.NewGuid(), 0, Guid.NewGuid()), Guid.NewGuid(), planet.Descriptor, 7, 1, new byte[8], game.AsSpan(0, length), player: exploration.SavedPlayer);
    }

    private async Task ProveOutpostAsync(VolumeStreamingCoordinator terrain, OutpostSite site, ReferencePlanet planet, bool continued, CancellationToken token)
    {
        ulong sequence = 0;
        var (light, flat) = planet.Crashes.IsEmpty ? (OutpostPartKind.Wall, OutpostPartKind.Plate) : (OutpostPartKind.HullPanel, OutpostPartKind.HullPlate);
        var crate = PartOf(OutpostPartKind.Crate);
        var player = await StandBesideAsync(crate).ConfigureAwait(false);
        var blocks = Collision(World().Construction);
        Check(ReferenceEquals(blocks, Obstacles(World().Construction)) && ReferenceEquals(CurrentOutposts(), CurrentOutposts()), "Nothing changed, but the collision is made again.");
        if (continued)
        {
            Check(IsSearched(World(), site, crate) && await UseAsync(crate).ConfigureAwait(false) == "Old crate\nEmpty.\n\nB, then X take apart for materials", "A searched crate is full again.");
            Check(Enumerable.Range(0, site.Plan.Parts.Length).Single(part => CurrentOutposts()!.Find(OutpostScene.PartId(site.Number, part)) is null) ==
                PartOf(light), "Another part is gone.");
            ProveOutpostVisuals(terrain, site, planet);
            return;
        }

        // A crate gives everything once.
        AimAt(crate);
        var shown = FindOutpostTarget(terrain, player) is { } seen ? HudText.Target(seen) : null;
        Check(shown == "Old crate\n\nU search", $"The crate shows: {shown}");
        var contents = site.Plan.Contents(crate);
        Check((await UseAsync(crate).ConfigureAwait(false))?.StartsWith("Found ", StringComparison.Ordinal) == true &&
            contents.All(found => World().Items.Count(found.Item) == found.Quantity), "The crate gave something else.");
        var searched = World();
        Check(await UseAsync(crate).ConfigureAwait(false) == "Old crate\nEmpty.\n\nB, then X take apart for materials" && ReferenceEquals(searched, World()), "A crate gave something twice.");

        // Dismantling works as it does for blocks: the part is gone for the view, the way and the save, and its material is there.
        ProveOutpostVisuals(terrain, site, planet);
        AimAt(crate);
        var id = OutpostScene.PartId(site.Number, crate);
        Check(await CommitAsync(new(_buildSession, ++sequence, World(), _published, null, id, false)).ConfigureAwait(false) == "Taken apart. You keep the materials." &&
            World().Outposts.IsTaken(site.Number, crate) && World().Items.OreCount == searched.Items.OreCount + 1 &&
            !ReferenceEquals(blocks, Collision(World().Construction)) && CurrentOutposts()!.Find(id) is null, "The crate is still there.");
        var gone = World();
        Check(await CommitAsync(new(_buildSession, ++sequence, gone, _published, null, id, false)).ConfigureAwait(false) ==
            "The block is out of reach or no longer in view. Aim and try again." && ReferenceEquals(gone, World()), "A part was taken twice.");
        ProveOutpostVisuals(terrain, site, planet);

        // A searched crate that stays is what Continue has to find.
        await CommitChangeAsync(World() with { Outposts = searched.Outposts, Items = searched.Items }).ConfigureAwait(false);
        var wall = PartOf(light);
        var taken = OutpostOperations.TakeDown(World().Outposts, World().Items, site, wall);
        Check(taken.Status == ConstructionStatus.Applied, $"A {light} cannot be taken down.");
        await CommitChangeAsync(World() with { Outposts = taken.Outposts, Items = taken.Inventory }).ConfigureAwait(false);
        Check(Collision(World().Construction).Intersects(site.Plan.Parts[wall].Box(site.Frame) with { HalfExtent = new(.05, .05, .05) }) == false,
            $"A {light} that was taken down still blocks.");

        // New blocks do not fit into a part, and the ground cannot be filled over one.
        var box = site.Plan.Parts[PartOf(flat)].Box(site.Frame);
        Check(ConstructionAnchor.TryCreate(box.Center, out var anchor), "The outpost has no grid.");
        await CommitChangeAsync(World() with { Items = InventoryOperations.Acquire(World().Items, [new(InventoryItem.Stone, 10), new(InventoryItem.Tool, 1)]).State }).ConfigureAwait(false);
        await CommitChangeAsync(World() with { Items = InventoryOperations.Equip(World().Items,
            World().Items.Carried.First(static stack => stack.Item == InventoryItem.Tool).Slot).State }).ConfigureAwait(false);
        using (var lease = terrain.TryRead())
        {
            var target = new ConstructionTarget(anchor, 0, 0, 0, ConstructionBlockType.StoneCube, 0);
            var command = new BuildCommand(_buildSession, ++sequence, World(), _published, target, 0, false);
            _ = PlanConstruction(lease!, World(), player with { Position = Add(target.Box.Center, Scale(Unit(player.Position), 1)) }, command, out var hold, CurrentOutposts());
            Check(hold == "An old part is in the way.", $"A block stands in a floor: {hold}");
        }
        Check(BuriedHold(Descriptor.SampleAt(box.Center).Vertex) is not null, "Ground can be filled over an outpost.");

        CaveInventory World() => ReadInventory()!;

        int PartOf(OutpostPartKind kind) => site.Plan.Parts.Select(static (part, index) => (part, index)).First(item => item.part.Kind == kind).index;

        async Task CommitChangeAsync(CaveInventory next) =>
            Check(await CommitStateAsync(terrain, World(), next, token).ConfigureAwait(false), "The fixture cannot change the world.");

        async Task<PlanetWalkState> StandBesideAsync(int part)
        {
            var bounds = site.Plan.Parts[part].Bounds;
            if (site.Plan.Parts[part].Pose is { } pose)
                bounds = new((int)(pose.X * 4) - 1, 0, (int)(pose.Z * 4) - 1, (int)(pose.X * 4) + 1, 1, (int)(pose.Z * 4) + 1);
            var obstacles = Collision(World().Construction);
            for (var x = bounds.MinX - 4; x <= bounds.MaxX + 4; x++)
                for (var z = bounds.MinZ - 4; z <= bounds.MaxZ + 4; z++)
                {
                    var place = site.Frame.ToWorld(new(x * .25, bounds.MinY * .25 + .02, z * .25));
                    // Around a crate of a wreck is no floor.
                    if (site.Plan.Parts[part].Pose is not null)
                        place = Scale(Unit(place), planet.Descriptor.RadiusMeters + planet.GroundHeight(place) + .05);
                    var state = new PlanetWalkState(place, LevelHeading(East, Unit(place)), default);
                    var (eye, goal) = (WalkingEye(place), site.Plan.Parts[part].Box(site.Frame).Center);
                    if (obstacles.Intersects(ConstructionCollision.Body(state)) ||
                        obstacles.Raycast(eye, Unit(Subtract(goal, eye)), BuildReach)?.BlockId != OutpostScene.PartId(site.Number, part))
                        continue;
                    terrain.BeginTick(await BeginAsync(token).ConfigureAwait(false));
                    var draft = PlanWalkingStep(terrain, state, 0, 0, out _);
                    var cut = await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false);
                    Check(draft is not null && Finish(cut, terrain.TryPrepareMovement(draft, cut, [])).Status == BarrierStatus.Committed, "The player has no place.");
                    Drain(terrain);
                    return draft!.Result.State;
                }
            throw new InvalidOperationException("There is no place beside the crate.");
        }

        async Task<string?> CommitAsync(BuildCommand command)
        {
            _notices.Clear();
            await CommitConstructionAsync(terrain, command, token).ConfigureAwait(false);
            return CurrentNotice;
        }

        async Task<string?> UseAsync(int part)
        {
            AimAt(part);
            _notices.Clear();
            Check(await HandlePowerAsync(terrain, player, new InputSnapshot(++sequence, [new(InputEventKind.Pressed, InputDevice.Keyboard, InputControl.U, sequence, 0, default, 0)],
                [InputControl.U], null, false), token).ConfigureAwait(false), "U was not taken.");
            return CurrentNotice;
        }

        void AimAt(int part)
        {
            for (_pitch = -1.2f; _pitch < 0.8f; _pitch += 0.05f)
                for (_yaw = -MathF.PI; _yaw < MathF.PI; _yaw += 0.05f)
                    if (AimOutpost(terrain, player, World())?.Part == part)
                        return;
            throw new InvalidOperationException("The player cannot see the part.");
        }
    }

    /// <summary>Draws the outposts on a stream of their own and beside every kind of plants and stones.</summary>
    private void ProveOutpostVisuals(VolumeStreamingCoordinator terrain, OutpostSite site, ReferencePlanet planet)
    {
        var visuals = new ConstructionVisuals { CraftEnabled = true, LooseBodiesEnabled = true, OutpostsEnabled = true };
        foreach (var distant in new[] { false, true })
            foreach (var stones in new[] { false, true })
                visuals.CreateStream(new ReferenceProps(planet, texturedStones: stones, distant: distant, plants: true) { Fade = ReferenceProps.GameFade, Outposts = Outposts });
        visuals.CreateStream();
        var scene = CurrentOutposts()!;
        Check(visuals.Update(terrain.WorldIdentity, _published, ReadInventory()!.Construction, outposts: scene), "The outposts cannot be drawn.");
        Check(visuals.StagedOutpostCells == scene.Sites.Sum(static near => (near.Plan.Parts.Length + 23) / 24 + (near.Wear.Patches.Length + 23) / 24), "A part of an outpost is not drawn.");
        // One part less restages its cell and nothing else.
        var part = Enumerable.Range(0, site.Plan.Parts.Length).Last(part => !scene.Changes.IsTaken(site.Number, part));
        var less = OutpostOperations.TakeDown(scene.Changes, InventoryState.Empty, site, part, allowOverload: true);
        Check(visuals.Update(terrain.WorldIdentity, _published, ReadInventory()!.Construction, outposts: scene with { Changes = less.Outposts }) &&
            visuals.StagedOutpostCells == (site.Wear.Patches.Any(patch => patch.Part == part) ? 2 : 1), $"One part less drew {visuals.StagedOutpostCells} cells again.");
        Check(visuals.Update(terrain.WorldIdentity, _published, ReadInventory()!.Construction), "The outposts cannot go out of view.");
        var models = scene.Sites.SelectMany(static near => near.Plan.Parts).Select(static part => part.Kind).Distinct().Count();
        // Each model is drawn once near, once far and once for each shadow map.
        models += scene.Sites.SelectMany(static near => near.Wear.Patches).Select(static patch => (patch.Kind, patch.Plant)).Distinct().Count();
        Check(4 * models <= 150, $"Outposts need up to {4 * models} draws.");
        if (site.Plan.Parts[0].Pose is not null)
        {
            var wreck = 4 * site.Plan.Parts.Select(static part => part.Kind).Distinct().Count();
            Check(wreck <= 100, $"A wreck needs up to {wreck} draws.");
        }
    }

    /// <summary>A player runs 1.2 km over two outposts. Searches stay in the background, and no step waits for one.</summary>
    internal static void VerifyOutpostWalk()
    {
        foreach (var world in new[] { ReferenceWorld.FarHorizon, ReferenceWorld.SummitSea, ReferenceWorld.AlpineSummitSea })
        {
            var sites = new OutpostSites(new(Guid.NewGuid(), 42, world));
            var site = Enumerable.Range(0, sites.Count).Select(sites.Get).OfType<OutpostSite>().First();
            var near = new NearOutposts(new OutpostSites(new(Guid.NewGuid(), 42, world)));
            var (slowest, seen) = (TimeSpan.Zero, 0d);
            for (var step = 0; step <= 2400; step++)
            {
                var position = site.Frame.ToWorld(new(1200 - step * .5, 0, 0));
                var started = Stopwatch.GetTimestamp();
                var found = near.At(position);
                if (step > 0 && Stopwatch.GetElapsedTime(started) is var time && time > slowest)
                    slowest = time;
                if (seen == 0 && found.Any(other => other.Number == site.Number))
                    seen = Length(Subtract(position, site.Anchor.Position));
                Thread.Sleep(1);
            }
            Check(seen > NearOutposts.ReachMeters - 200 && near.Waits == 1, $"{world}: the outpost appears at {seen:F0} m after {near.Waits} waits.");
            Console.WriteLine(FormattableString.Invariant($"PASS: {world}: an outpost is ready {seen:F0} m before the player. The slowest step took {slowest.TotalMilliseconds:F2} ms."));
        }
    }
}
