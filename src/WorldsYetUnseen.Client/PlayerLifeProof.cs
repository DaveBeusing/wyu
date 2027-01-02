using System.Diagnostics;
using System.Numerics;
using Groundwork.Core;
using Groundwork.Persistence;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static System.Buffers.Binary.BinaryPrimitives;
using static WorldsYetUnseen.Client.FlightVector;
using static WorldsYetUnseen.Client.LocalEditReusePreviewProof;

namespace WorldsYetUnseen.Client;

/// <summary>Save section of the player's health and last bundle, without a world.</summary>
internal static class PlayerLifeProof
{
    internal static void VerifySaves()
    {
        var planet = new ReferencePlanet(new Guid("00112233-4455-6677-8899-aabbccddeeff"), 42).Descriptor;
        var player = new PlanetWalkState(new(0, planet.RadiusMeters, 0), new(1, 0, 0), default);
        var craft = ModularCraftFixture.Create(new(0, planet.RadiusMeters + 3, 0), PlanetFlightOrientation.Identity);
        var bodies = Enumerable.Range(0, LooseBodyCheckpoint.MaximumBodies).Select(slot => new LooseBodySnapshot(new(slot, 1),
            new(new(slot, planet.RadiusMeters + 2, 0), Quaternion.Identity, default, default), new(.18, .8, .1), 5, false, VolumeQueryStatus.Contact)).ToArray();
        var section = new byte[LooseBodyCheckpoint.Limit];
        Check(LooseBodyCheckpoint.Write(bodies, section) == section.Length, "The loose body fixture is invalid.");
        Check(WaypointState.Empty.TryAdd(new(0, planet.RadiusMeters, 0), "Camp", out var waypoints) == WaypointChangeStatus.Applied, "The waypoint fixture is invalid.");
        var building = new ConstructionState(1, 3, [new(1, 8_000_000, 0, 0, 1)], [new(2, 1, 0, 0, 0, ConstructionBlockType.Battery, 0)]);
        var power = new PowerState(4, [new(2, PowerDeviceKind.Battery, 17)], []);
        var dropped = InventoryOperations.Relieve(InventoryState.Starter, new(0, planet.RadiusMeters, 1)).State;
        var bundle = dropped.Containers[0].Id;
        (PlayerLife Life, InventoryState Items)[] lives =
        [
            (new(new(5_432, -5_100, 7, 59), 0), InventoryState.Starter), (new(new(SurvivalState.FullHealth, 1, 0, 0), 0), InventoryState.Starter),
            (new(default(SurvivalState) with { RestSeconds = 10 }, bundle), dropped), (new(SurvivalState.Healthy, bundle), dropped),
        ];

        foreach (var savedLanding in new ProceduralLanding?[] { null, new(player.Position, 5, 100) })
        foreach (var savedCraft in new ModularCraftState?[] { null, craft })
        foreach (var loose in new[] { [], section })
        foreach (var savedWaypoints in new[] { WaypointState.Empty, waypoints })
        foreach (var supplied in new[] { false, true })
        foreach (var (life, items) in lives)
        {
            var plain = new byte[VolumeCheckpoint.MaximumGameBytes];
            plain = plain[..InventoryCheckpoint.Write(items, Building(), savedLanding, player, 5, 123, savedCraft, loose, savedWaypoints, Power(), plain)];
            // A healthy player leaves no trace, also with steps of the running second or a bundle that was emptied.
            foreach (var trace in new[] { PlayerLife.New, new(SurvivalState.Healthy with { Steps = 31 }, 0), new(SurvivalState.Healthy, 77) })
                Check(Encode(trace).AsSpan().SequenceEqual(plain), "A healthy player is saved in another format.");
            Check(Decode(plain, out var none, out _) == SaveGameValidation.Valid && none == PlayerLife.New, "An older save does not start healthy.");

            var bytes = Encode(life);
            Check(bytes.Length == plain.Length + 28 && bytes.AsSpan().StartsWith("WYUGAME6"u8) && InventoryCheckpoint.IsCurrent(bytes) &&
                bytes.AsSpan().EndsWith(plain.AsSpan(OtherStart(plain))), "The section does not hold the same world without it unchanged.");
            var status = InventoryCheckpoint.Read(Save(bytes), out var readItems, out var blocks, out var readLanding, out var tick,
                out var readCraft, out var readBodies, out var readWaypoints, out var readPower, out var read);
            Check(status == SaveGameValidation.Valid && read == life, "Health or the bundle did not survive a save.");
            var again = new byte[bytes.Length];
            Check(readLanding == savedLanding && tick == 123 && readCraft == savedCraft && (readBodies?.Length ?? 0) == (loose.Length == 0 ? 0 : bodies.Length) &&
                InventoryCheckpoint.Write(readItems!, blocks!, readLanding, player, 5, tick, readCraft, loose, readWaypoints, readPower, read, again) ==
                bytes.Length && again.AsSpan().SequenceEqual(bytes), "Health changed another part of the save.");

            ConstructionState Building() => supplied ? building : ConstructionState.Empty;
            PowerState Power() => supplied ? power : PowerState.Empty;
            byte[] Encode(PlayerLife written)
            {
                var result = new byte[VolumeCheckpoint.MaximumGameBytes];
                var length = InventoryCheckpoint.Write(items, Building(), savedLanding, player, 5, 123, savedCraft, loose, savedWaypoints, Power(), written, result);
                Check(length > 0, "The save exceeds its budget.");
                return result[..length];
            }
        }

        var hurt = lives[2];
        var save = new byte[VolumeCheckpoint.MaximumGameBytes];
        save = save[..InventoryCheckpoint.Write(hurt.Items, building, null, player, 5, 123, craft, [], waypoints, power, hurt.Life, save)];
        var other = OtherStart(save);
        var state = other + 12;
        Damage(bytes => bytes[7] = (byte)'5', SaveGameValidation.Unsupported, "health in the format without it");
        Damage(bytes => bytes[7] = (byte)'7', SaveGameValidation.Unsupported, "an unknown format");
        Damage(bytes => bytes[other + 7] = (byte)'9', SaveGameValidation.Unsupported, "another section");
        Damage(bytes => bytes[state + LifeCheckpoint.Bytes + 7] = (byte)'8', SaveGameValidation.Unsupported, "two sections of health");
        Damage(bytes => bytes[other + 10] = 1, SaveGameValidation.Malformed, "a used reserved field");
        Damage(bytes => WriteUInt16LittleEndian(bytes.AsSpan(other + 8), ushort.MaxValue), SaveGameValidation.Malformed, "a section longer than the save");
        Damage(bytes => WriteUInt16LittleEndian(bytes.AsSpan(other + 8), 0), null, "an empty section");
        Damage(bytes => bytes[state] = 2, SaveGameValidation.Malformed, "a bed without its number");
        Damage(bytes => bytes[state] = 3, SaveGameValidation.Unsupported, "a future version");
        Damage(bytes => WriteUInt16LittleEndian(bytes.AsSpan(state + 2), SurvivalState.FullHealth + 1), SaveGameValidation.Malformed, "too much health");
        Damage(bytes => WriteInt16LittleEndian(bytes.AsSpan(state + 4), -SurvivalState.WarmthLimit - 1), SaveGameValidation.Malformed, "too little warmth");
        Damage(bytes => bytes[state + 6] = SurvivalState.RecoveryDelaySeconds + 1, SaveGameValidation.Malformed, "too long a rest");
        Damage(bytes => bytes[state + 7] = SurvivalState.StepsPerSecond, SaveGameValidation.Malformed, "too many steps");
        Damage(bytes => WriteUInt64LittleEndian(bytes.AsSpan(state + 8), bundle + 1), SaveGameValidation.Malformed, "a bundle that does not exist");
        Damage(bytes =>
        {
            WriteUInt16LittleEndian(bytes.AsSpan(state + 2), SurvivalState.FullHealth);
            bytes.AsSpan(state + 4, 12).Clear();
        }, SaveGameValidation.Malformed, "nothing to say");
        for (var length = 0; length < save.Length; length++)
            Check(Decode(save[..length], out _, out _) != SaveGameValidation.Valid, $"A save of {length} bytes loaded.");
        Check(LifeCheckpoint.Write(new(new(10_001, 0, 0, 0), 0), dropped, building, new byte[LifeCheckpoint.Bytes]) == -1, "Invalid health was saved.");
        Console.WriteLine("PASS: health and the last bundle add 28 bytes to every save format; a healthy player adds none; damaged sections are rejected.");

        void Damage(Action<byte[]> change, SaveGameValidation? expected, string what)
        {
            var bytes = save.ToArray();
            change(bytes);
            var status = Decode(bytes, out var damaged, out var items);
            Check(status != SaveGameValidation.Valid && (expected is null || status == expected) && damaged == PlayerLife.New && items is null,
                $"A save with {what} loaded ({status}).");
        }

        VolumeCheckpoint Save(byte[] game) => new(new(Guid.NewGuid(), 0, Guid.NewGuid()), Guid.NewGuid(), planet, 7, 5, new byte[8], game, player: player);

        SaveGameValidation Decode(byte[] game, out PlayerLife life, out InventoryState? items) =>
            InventoryCheckpoint.Read(Save(game), out items, out _, out _, out _, out _, out _, out _, out _, out life);
    }

    private static int OtherStart(ReadOnlySpan<byte> save) =>
        InventoryCheckpoint.HeaderBytes + ReadUInt16LittleEndian(save[8..]) + ReadUInt16LittleEndian(save[10..]);
}

internal static partial class GameHost
{
    /// <summary>Falls, death and the way back in real worlds, without a renderer.</summary>
    internal static void VerifyDeathAndReturn()
    {
        PlayerLifeProof.VerifySaves();
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        foreach (var caves in new[] { false, true })
            Console.WriteLine(RunEditProofWorld(world => VolumeExploration.VerifyDeathAndReturnAsync(world, caves, cancel.Token),
                initialState: id => new CaveInventory(id, InventoryState.Starter)));
        Console.WriteLine(RunEditProofWorld(world => VolumeExploration.VerifyColdNightAsync(world, cancel.Token),
            initialState: id => new CaveInventory(id, InventoryState.Starter)));
        // The last one is about as wide as the player, and not every grid has a cell in it.
        foreach (var (pole, offset, wanted) in new[] { (true, (2, 2, 2), 16), (false, (2, 2, 2), 16), (false, (3, 0, 2), 4) })
            Console.WriteLine(RunEditProofWorld(world => VolumeExploration.VerifyPassageAsync(world, pole, offset, wanted, cancel.Token),
                initialState: static id => new CaveInventory(id, InventoryState.Starter)));
        Console.WriteLine(RunEditProofWorld(world => VolumeExploration.VerifyHeatedRoomAsync(world, cancel.Token),
            initialState: static id => new CaveInventory(id, InventoryState.Starter)));
        Console.WriteLine(RunEditProofWorld(world => VolumeExploration.VerifyPitDeathAsync(world, cancel.Token),
            initialState: id => new CaveInventory(id, InventoryState.Starter) { FreeGround = true }));
        Console.WriteLine(RunEditProofWorld(world => VolumeExploration.VerifyColdRainAsync(world, cancel.Token)));
        Console.WriteLine(RunEditProofWorld(world => VolumeExploration.VerifyWaterAsync(world, cancel.Token),
            initialState: id => new CaveInventory(id, InventoryState.Starter)));
        Console.WriteLine(RunEditProofWorld(world => VolumeExploration.VerifyHeatedWaterAsync(world, cancel.Token),
            initialState: id => new CaveInventory(id, InventoryState.Starter)));
        for (var stop = 0; stop <= VolumeExploration.DeathSteps; stop++)
        {
            // Without files, so it also runs outside Windows. The save section is the real one.
            var saved = Continue(null, stop);
            saved = Continue(saved, VolumeExploration.DeathSteps);
            Continue(saved, VolumeExploration.DeathSteps);
        }
        Console.WriteLine("PASS: a game that ends before, during or after a death continues with one bundle that holds everything once.");

        VolumeCheckpoint Continue(VolumeCheckpoint? from, int stop)
        {
            InventoryState? items = InventoryState.Starter;
            var life = PlayerLife.New;
            Check(from is null || InventoryCheckpoint.Read(from, out items, out _, out _, out _, out _, out _, out _, out _, out life) == SaveGameValidation.Valid,
                "The save did not load.");
            return RunEditProofWorld(world => VolumeExploration.ContinueDeathAsync(world, from?.Player, stop, cancel.Token),
                initialState: id => new CaveInventory(id, items!) { Life = life });
        }
    }

    /// <summary>Leaves the game after every step of a death and continues it from the save.</summary>
    internal static void VerifyReturnThroughSaves(string fixtureRoot)
    {
        var root = Path.Combine(fixtureRoot, "return-worlds", "v2");
        var known = new HashSet<Guid>();
        for (var stop = 0; stop <= VolumeExploration.DeathSteps; stop++)
        {
            using (var slot = VolumeWorldSlot.Create(root, 42, VolumeWorldSlot.WorldProfile.Reference))
                RunAutosaveSession(slot, async (exploration, terrain, token) =>
                {
                    await exploration.DieAndReturnAsync(terrain, stop, token).ConfigureAwait(false);
                    await exploration.ProveManualSaveAsync(terrain, 1, token).ConfigureAwait(false);
                });
            var id = VolumeWorldSlot.List(root).Single(known.Add);
            for (var visit = 0; visit < 2; visit++)
            {
                using var slot = VolumeWorldSlot.Open(root, id, out _);
                RunAutosaveSession(slot!, async (exploration, terrain, token) =>
                {
                    if (visit == 0)
                    {
                        await exploration.DieAndReturnAsync(terrain, VolumeExploration.DeathSteps, token).ConfigureAwait(false);
                        await exploration.ProveManualSaveAsync(terrain, 2, token).ConfigureAwait(false);
                    }
                    exploration.ProveReturned();
                });
            }
        }
        Console.WriteLine("PASS: a game that ends before, during or after a death continues from its save file with one bundle.");
    }
}

internal sealed partial class VolumeExploration
{
    /// <summary>Death with its bundle, the way to the start, and full health.</summary>
    internal const int DeathSteps = 3;

    internal static async Task<string> VerifyDeathAndReturnAsync(WorldSafetyPorts world, bool caves, CancellationToken token)
    {
        var planet = caves ? null : new ReferencePlanet(new Guid("87ac32eb-b206-4aa9-8a58-c066e950e678"), 42);
        using var exploration = new VolumeExploration(world, planet, null!, null, null, null, null)
        {
            UnsavedCave = caves ? new(new Guid("0d6fd1b4-7a55-4a5e-9f0c-3c1f3a0f5a11"), CavePlanet.Seed, true) : null
        };
        using var terrain = exploration.CreateTerrain(restore: false);
        var result = await exploration.ProveDeathAndReturnAsync(terrain, token).ConfigureAwait(false);
        terrain.Stop();
        return result;
    }

    /// <summary>A night in the highland with the starting coat first in the bag, then worn, then below the ground.</summary>
    internal static async Task<string> VerifyColdNightAsync(WorldSafetyPorts world, CancellationToken token)
    {
        var planet = new ReferencePlanet(new Guid("87ac32eb-b206-4aa9-8a58-c066e950e678"), 42);
        using var exploration = new VolumeExploration(world, planet, null!, null, null, null, null, volumeAurora: new VolumeAuroraOptions(PreviewRain: true));
        using var terrain = exploration.CreateTerrain(restore: false);
        var foot = FindHighland(planet);
        await exploration.PublishScanTerrainAsync(terrain, foot, token).ConfigureAwait(false);
        exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
        exploration._environmentTick = FindNight(foot);
        var player = new PlanetWalkState(Add(foot, Scale(Unit(foot), 1)), LevelHeading(East, Unit(foot)), default);

        // An hour in the craft is warm. The air counts from the first step outside.
        exploration._craftSteps = 36_000;
        player = await exploration.StepForProofAsync(terrain, player, null, token).ConfigureAwait(false);
        var air = exploration._airTemperature!.Value;
        Check(Life().IsHealthy && air < 0 && exploration._craftSteps == 0, $"The craft was cold, or the night is not ({air:F1} °C).");
        // Ten minutes in the same cold. That would kill anyone outside a fixed viewpoint.
        exploration._sceneView = SceneView.Find("snow-night");
        exploration._lifeSteps = 60 * 600;
        player = await exploration.StepForProofAsync(terrain, player, null, token).ConfigureAwait(false);
        Check(Life() is { IsHealthy: true, IsWarned: false }, "A fixed viewpoint does not stand still: the player freezes.");
        exploration._sceneView = null;
        var seconds = 0;
        await FreezeUntilAsync(static state => state.IsWarned).ConfigureAwait(false);
        var warned = seconds;
        Check(exploration.CurrentNotice == $"You are getting cold. Put on your coat ({exploration.Keys.Name(GameKey.Inventory)}) or go below the ground." &&
            exploration.DescribeLife()!.StartsWith("Cold 5", StringComparison.Ordinal) && Life().SpeedScale == 1, $"The cold gives no advice: {exploration.CurrentNotice} {exploration.DescribeLife()}");
        await FreezeUntilAsync(static state => state.IsExhausted).ConfigureAwait(false);
        var exhausted = seconds;
        await FreezeUntilAsync(static state => state.Health < 9_900).ConfigureAwait(false);
        Check(exploration.CurrentNotice?.StartsWith("Hypothermia costs health.", StringComparison.Ordinal) == true && Life().SpeedScale < 1 &&
            exploration.DescribeLife() is { } shown && shown.StartsWith("Health 99\nHYPOTHERMIA 100 · air -", StringComparison.Ordinal), $"Hypothermia is not shown: {exploration.DescribeLife()}");

        var items = exploration.ReadInventory()!.Items;
        var coat = items.Carried.First(static stack => stack.Item == InventoryItem.Coat);
        Check(await exploration.PublishInventoryAsync(exploration.ReadInventory()!, InventoryOperations.Equip(items, coat.Slot).State, token).ConfigureAwait(false),
            "The coat cannot be worn.");
        exploration._lifeSteps = 60 * 700;
        player = await exploration.StepForProofAsync(terrain, player, null, token).ConfigureAwait(false);
        Check(Life().IsHealthy && exploration.DescribeLife() is null, "The coat does not help.");

        Check(Math.Abs(exploration.ReadAirTemperature(terrain, Add(player.Position, Scale(Unit(player.Position), -5))) - ReferenceTemperature.Underground) < .01,
            "The ground does not protect from the cold.");
        terrain.Stop();
        return $"PASS: highland night of {air:F1} °C: warning after {warned} s, hypothermia after {exhausted} s, the coat ends it.";

        SurvivalState Life() => exploration.ReadInventory()!.Life.State;

        async Task FreezeUntilAsync(Func<SurvivalState, bool> done)
        {
            while (!done(Life()))
            {
                Check(++seconds < 600, "The night is too warm.");
                exploration._lifeSteps = Life().Steps + 59;
                player = await exploration.StepForProofAsync(terrain, player, null, token).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Rain that reaches the player at the start cools the air there.</summary>
    internal static async Task<string> VerifyColdRainAsync(WorldSafetyPorts world, CancellationToken token)
    {
        var planet = new ReferencePlanet(new Guid("87ac32eb-b206-4aa9-8a58-c066e950e678"), 351);
        using var exploration = new VolumeExploration(world, planet, null!, null, null, null, null, volumeAurora: new VolumeAuroraOptions(PreviewRain: true));
        using var terrain = exploration.CreateTerrain(restore: false);
        var foot = Add(exploration.FindHome()!.Value, new(0, .3, 0));
        await exploration.PublishScanTerrainAsync(terrain, foot, token).ConfigureAwait(false);
        exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
        float strength;
        while ((strength = ReferenceRain.Strength(exploration._opticalWeather!, planet.Descriptor, foot, exploration._environmentTick, 0)) < .5f)
        {
            exploration._environmentTick += 60;
            Check(exploration._environmentTick < 36_000 * 20, "It never rains here.");
        }
        const int reads = 200;
        var wet = 0d;
        var watch = Stopwatch.StartNew();
        for (var read = 0; read < reads; read++)
            wet = exploration.ReadAirTemperature(terrain, foot);
        var cost = watch.Elapsed.TotalMilliseconds / reads;
        var dry = ReferenceTemperature.Surface(planet, new ReferenceBiomes(planet), foot, exploration._environmentTick, 0);
        Check(Math.Abs(dry - wet - ReferenceTemperature.RainLoss * strength) < .1, $"Rain of {strength:F2} changes {dry:F2} °C to {wet:F2} °C.");
        terrain.Stop();
        return $"PASS: rain of {strength:F2} cools the start by {dry - wet:F1} °C; one reading takes {cost:F3} ms.";
    }

    /// <summary>The natural ground of a highland.</summary>
    private static PlanetVector FindHighland(ReferencePlanet planet)
    {
        var (biomes, radius) = (new ReferenceBiomes(planet), planet.Descriptor.RadiusMeters);
        return Enumerable.Range(1, 400).Select(step => Unit(new(Math.Sin(step * .01), Math.Cos(step * .01), .1)))
            .Select(up => Scale(up, radius)).Select(place => Scale(Unit(place), Length(place) + ReferenceTemperature.Depth(planet, place)))
            .First(place => biomes.Evaluate(place).Highland == 255 && Length(place) > radius);
    }

    /// <summary>It is night at another time on every side of the planet.</summary>
    private static ulong FindNight(PlanetVector foot) =>
        Enumerable.Range(0, 100).Select(static part => ReferenceWeather.InitialTick + (ulong)part * 360)
            .MinBy(tick => ReferenceWeather.SunDirection(tick) is var sun ? Dot(Unit(foot), new(sun.X, sun.Y, sun.Z)) : 0);

    /// <summary>Digs down, dies at every depth in the middle and at each wall, and reaches the bundle from there.</summary>
    internal static async Task<string> VerifyPitDeathAsync(WorldSafetyPorts world, CancellationToken token)
    {
        var planet = new ReferencePlanet(new Guid("87ac32eb-b206-4aa9-8a58-c066e950e678"), 42);
        using var exploration = new VolumeExploration(world, planet, null!, null, null, null, null);
        using var terrain = exploration.CreateTerrain(restore: false);
        // Down is a diagonal of the grid here, so a dug hole has no level ground.
        var up = Unit(new(1, 1, .4));
        var ground = exploration.Descriptor.RadiusMeters + 100;
        while (exploration.Field.SampleDensity(exploration.Descriptor.SampleAt(Scale(up, ground)).Vertex) >= 0)
            ground--;
        var home = Scale(up, ground);
        var player = new PlanetWalkState(Add(home, Scale(up, 2)), LevelHeading(East, up), default);
        await exploration.PublishScanTerrainAsync(terrain, player.Position, token).ConfigureAwait(false);
        exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
        await WalkAsync(120, 0).ConfigureAwait(false);

        // Nothing goes into the rock when the last standing place is filled and the player dies in the air.
        var stand = player.Position;
        await WalkAsync(90, 1).ConfigureAwait(false);
        var air = Add(stand, Scale(up, 40));
        exploration._lastStand = stand;
        var full = exploration.ReadInventory()!;
        Check(exploration.LeaveBundle(terrain, full, air).Items.Containers.Length == 1, "The last standing place is refused.");
        await exploration.DigForProofAsync(terrain, stand, token, VolumeBrushOperation.Add).ConfigureAwait(false);
        using (var lease = terrain.TryRead()!)
        {
            Check(!exploration.IsOpen(lease, stand), "The filled place counts as open.");
            Check(exploration.LeaveBundle(terrain, full, air).Items.Containers is not [var beside] ||
                lease.TryReadDensity(exploration.Descriptor.SampleAt(InventoryDropSite.ContainerBody(beside.Position).A), out var density) && density >= 0,
                "A bundle was put into the rock.");
        }

        var (deaths, narrow) = (0, 0);
        for (var depth = 0; depth < 8; depth++)
        {
            await exploration.DigForProofAsync(terrain, player.Position, token).ConfigureAwait(false);
            await WalkAsync(90, 0).ConfigureAwait(false);
            // Beside the middle, against each wall, the ground is steepest.
            for (var side = 0; side < 5; side++)
            {
                if (side > 0)
                    await WalkAsync(40, Math.Cos(side * Math.PI / 2), Math.Sin(side * Math.PI / 2)).ConfigureAwait(false);
                var alive = exploration.ReadInventory()!;
                var starter = alive.Items;
                using (var lease = terrain.TryRead()!)
                    if (InventoryDropSite.Find(lease, player.Position, player.Position, [], out _) != InventoryDropSiteStatus.Found)
                        narrow++;
                exploration._lastStand = null;
                while (!exploration.ReadInventory()!.Life.State.IsDead)
                    player = await exploration.StepForProofAsync(terrain, player, 60, token).ConfigureAwait(false);
                exploration.CheckBundle(starter);
                var bundle = exploration.ReadInventory()!.Items.Containers[0];
                using (var lease = terrain.TryRead()!)
                    Check(CanAccessInventory(lease, player.Position, bundle, null), $"The bundle cannot be reached {Length(home) - Length(player.Position):F1} m deep.");
                deaths++;
                Check(await exploration.CommitStateAsync(terrain, exploration.ReadInventory()!, alive with { Life = PlayerLife.New }, token).ConfigureAwait(false), "The next life did not begin.");
            }
        }
        Check(Length(home) - Length(player.Position) > 5 && narrow > 0, $"The pit is {Length(home) - Length(player.Position):F1} m deep and has {narrow} places without level ground.");
        terrain.Stop();
        return $"PASS: {exploration.PlanetName}: {deaths} deaths in a pit down to {Length(home) - Length(player.Position):F0} m leave a bundle in reach, {narrow} of them without level ground.";

        async Task WalkAsync(int steps, double forward, double right = 0)
        {
            for (var step = 0; step < steps; step++)
                player = await exploration.StepForProofAsync(terrain, player, null, token, forward, right).ConfigureAwait(false);
        }
    }

    private async Task DigForProofAsync(VolumeStreamingCoordinator terrain, PlanetVector foot, CancellationToken token,
        VolumeBrushOperation operation = VolumeBrushOperation.Remove)
    {
        var begin = await BeginAsync(token).ConfigureAwait(false);
        terrain.BeginTick(begin);
        var center = Descriptor.SampleAt(Add(foot, Scale(Unit(foot), operation == VolumeBrushOperation.Remove ? -1 : 1))).Vertex;
        var old = _published;
        var brush = new VolumeBrushIntent(begin.Tick, 1, old.TerrainRevision, new(center.X - 1, center.Y - 1, center.Z - 1),
            new(center.X + 1, center.Y + 1, center.Z + 1), operation, operation == VolumeBrushOperation.Add ? (ushort)1 : (ushort)0);
        Check(terrain.SealEditTick(begin.Tick, Descriptor, [brush]) == VolumeAdmission.Accepted, "The dig was refused.");
        Finish(await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
        var view = terrain.ChangeView(old.View.Frame, old.View.RendererEpoch);
        Check(terrain.ConfirmMask(view), "The pit has no mask.");
        var (work, admission) = await AdmitTerrainAsync(terrain, new(VolumeWorkClass.FirstEdit, view, old.TerrainRevision, old.TerrainRevision + 1,
            SelectTerrain(foot, East, brush), brush), Stopwatch.GetTimestamp(), token).ConfigureAwait(false);
        Check(admission == VolumeAdmission.Accepted && work is not null, "The pit was not admitted.");
        using var owned = work!;
        Check(await ExecuteTerrainAsync(owned, token).ConfigureAwait(false), "The pit was not built.");
        _ = await PublishLocalEditCpuWork(terrain, owned, view, token).ConfigureAwait(false);
        Finish(await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
    }

    /// <summary>The direction of a place with 10 to 14 m of cold water.</summary>
    private static PlanetVector FindColdSea(ReferencePlanet planet) =>
        Enumerable.Range(0, 20_000).Select(static step => Unit(new(Math.Sin(step * .7), Math.Cos(step * .31), Math.Sin(step * .013))))
            .First(place => planet.GroundHeight(Scale(place, planet.Descriptor.RadiusMeters)) is > -14 and < -10 && WaterInSea(planet, place) is > 0 and < 4);

    private static double WaterInSea(ReferencePlanet planet, PlanetVector up) =>
        ReferenceSwimming.WaterTemperature(planet.Climate!.Evaluate(Scale(up, planet.Descriptor.RadiusMeters)).Temperature);

    /// <summary>A fall into a cold sea, the cold of the water, and the end of the air.</summary>
    internal static async Task<string> VerifyWaterAsync(WorldSafetyPorts world, CancellationToken token)
    {
        var planet = new ReferencePlanet(new Guid("87ac32eb-b206-4aa9-8a58-c066e950e678"), 42, ReferenceWorld.SummitSea);
        using var exploration = new VolumeExploration(world, planet, null!, null, null, null, null);
        using var terrain = exploration.CreateTerrain(restore: false);
        // Cold water, deep enough to break a fall and with its ground inside one terrain window.
        var up = FindColdSea(planet);
        var water = WaterAt(up);
        _ = await exploration.PublishScanTerrainAsync(terrain, Sea(up), token).ConfigureAwait(false);
        exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));

        // The speed of a fall from 100 m.
        var player = new PlanetWalkState(Add(Sea(up), Scale(up, 2)), LevelHeading(East, up), Scale(up, -Math.Sqrt(200 * PlanetSurfaceWalker.GravityStrength)));
        var deepest = 0d;
        for (var step = 0; step < 300; step++)
        {
            await StepAsync(0).ConfigureAwait(false);
            deepest = Math.Max(deepest, exploration.WaterDepth(player.Position));
        }
        Check(Life().Health == SurvivalState.FullHealth && deepest > 3, $"A fall into {deepest:F1} m of water leaves {Life().Health} health.");
        Check(exploration._lastStand is null, "The swimmer stands on the ground.");

        // The coat is wet.
        var items = World().Items;
        Check(await exploration.PublishInventoryAsync(World(), InventoryOperations.Equip(items,
            items.Carried.First(static stack => stack.Item == InventoryItem.Coat).Slot).State, token).ConfigureAwait(false), "The coat cannot be worn.");
        var before = Life();
        var expected = SurvivalOperations.AfterSecond(before, water - ReferenceSwimming.WaterLoss, coat: false).Warmth - before.Warmth;
        for (var step = 0; step < 60; step++)
            await StepAsync(0).ConfigureAwait(false);
        Check(expected < 0 && Math.Abs(Life().Warmth - before.Warmth - expected) <= 3, $"The water takes {before.Warmth - Life().Warmth} instead of {-expected} warmth.");
        var seconds = 0;
        while (!Life().IsWarned)
        {
            Check(++seconds < 300, "The water does not cool the player.");
            for (var step = 0; step < 60; step++)
                await StepAsync(0).ConfigureAwait(false);
        }
        Check(exploration.CurrentNotice == "You are getting cold. Get out of the water." &&
            exploration.DescribeLife()?.EndsWith($" · water {Celsius(water)}", StringComparison.Ordinal) == true,
            $"The cold of the water is not shown: {exploration.CurrentNotice} {exploration.DescribeLife()}");

        // Down to the ground with air: nothing is lost. The end of the air costs health on the way up, and only there.
        await RestAsync(SurvivalState.FullHealth).ConfigureAwait(false);
        while (!exploration._footing)
            await StepAsync(-1).ConfigureAwait(false);
        Check(Life().Health == SurvivalState.FullHealth, "Diving with air costs health.");
        await RestAsync(SurvivalState.FullHealth).ConfigureAwait(false);
        exploration._breath = new(BreathState.Capacity);
        var below = 0;
        for (; exploration.IsUnderWater(player.Position); below++)
            await StepAsync(-1).ConfigureAwait(false);
        var lost = SurvivalState.FullHealth - Life().Health;
        Check(lost % 500 == 0 && Math.Abs(lost / 500 - below / 60) <= 1 && lost > 0, $"{below / 60d:F1} s without air cost {lost / 100} health.");
        for (var step = 0; step < 120; step++)
            await StepAsync(0).ConfigureAwait(false);
        Check(SurvivalState.FullHealth - Life().Health == lost && !exploration._breath.IsEmpty, "The player drowns at the surface.");

        // Who dies on the ground of the sea leaves the bundle there and has air again at the start.
        while (!exploration._footing)
            await StepAsync(-1).ConfigureAwait(false);
        await RestAsync(100).ConfigureAwait(false);
        exploration._breath = new(BreathState.Capacity);
        while (!Life().IsDead)
            await StepAsync(-1).ConfigureAwait(false);
        exploration.CheckBundle(InventoryState.Starter);
        Check(Length(Subtract(World().Items.Containers[0].Position, player.Position)) < 4, "The bundle does not lie where the player drowned.");
        Check(await exploration.ReviveAsync(terrain, token).ConfigureAwait(false) && exploration._breath == default, "The player returns without air.");
        terrain.Stop();
        return $"PASS: Summit Sea: water breaks a fall from 100 m, {water:F1} °C warns after {seconds + 1} s in a wet coat, " +
            $"{below / 60d:F1} s without air cost {lost / 100} health, and a bundle lies on the sea floor.";

        CaveInventory World() => exploration.ReadInventory()!;
        SurvivalState Life() => World().Life.State;
        PlanetVector Sea(PlanetVector place) => Scale(place, planet.Descriptor.RadiusMeters);
        double WaterAt(PlanetVector place) => WaterInSea(planet, place);

        // Warm and rested, so that only the next loss counts.
        async Task RestAsync(ushort health) => Check(await exploration.CommitStateAsync(terrain, World(), World() with
        {
            Life = World().Life with { State = new(health, 0, 0, 0) }
        }, token).ConfigureAwait(false), "The player cannot rest.");

        async Task StepAsync(double vertical) =>
            player = await exploration.StepForProofAsync(terrain, player, null, token, vertical: vertical).ConfigureAwait(false);
    }

    internal static async Task<VolumeCheckpoint> ContinueDeathAsync(WorldSafetyPorts world, PlanetWalkState? saved, int stop, CancellationToken token)
    {
        var planet = new ReferencePlanet(new Guid("87ac32eb-b206-4aa9-8a58-c066e950e678"), 42);
        using var exploration = new VolumeExploration(world, planet, null!, null, null, null, null);
        using var terrain = exploration.CreateTerrain(restore: false);
        var finished = saved is not null && stop == DeathSteps;
        var player = saved ?? new(Add(exploration.FindHome()!.Value, new(0, 0.3, 0)), East, default);
        await exploration.PublishScanTerrainAsync(terrain, player.Position, token).ConfigureAwait(false);
        // The first step only places the player.
        var draft = exploration.PlanWalkingStep(terrain, player, 0, 0, out _);
        var cut = await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false);
        Check(draft is not null && exploration.Finish(cut, terrain.TryPrepareMovement(draft, cut, [])).Status == BarrierStatus.Committed, "The saved player has no place.");
        await exploration.DieAndReturnAsync(terrain, stop, token).ConfigureAwait(false);
        if (finished)
            exploration.ProveReturned();
        var state = exploration.ReadInventory()!;
        var game = new byte[VolumeCheckpoint.MaximumGameBytes];
        var length = InventoryCheckpoint.Write(state.Items, state.Construction, null, exploration.SavedPlayer, 1, 5, null, [], state.Waypoints, state.Power, state.Life, game);
        Check(length > 0, "The death cannot be saved.");
        terrain.Stop();
        return new(new(Guid.NewGuid(), 0, Guid.NewGuid()), Guid.NewGuid(), planet.Descriptor, 7, 1, new byte[8], game.AsSpan(0, length), player: exploration.SavedPlayer);
    }

    private async Task<string> ProveDeathAndReturnAsync(VolumeStreamingCoordinator terrain, CancellationToken token)
    {
        const double fall = 25;
        var home = FindHome() ?? throw new InvalidOperationException("The fixture has no start.");
        // Three kilometres away, over natural ground.
        var there = Unit(Add(home, Scale(LevelHeading(default, Unit(home)), 3_000)));
        var ground = Descriptor.RadiusMeters + 100;
        while (Field.SampleDensity(Descriptor.SampleAt(Scale(there, ground)).Vertex) >= 0)
            ground--;
        var high = Scale(there, ground + fall);
        await PublishScanTerrainAsync(terrain, high, token).ConfigureAwait(false);
        Finish(await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
        var player = new PlanetWalkState(high, LevelHeading(East, there), default);
        var starter = World().Items;

        var steps = 0;
        var fastest = 0d;
        while (World().Life.State.Health == SurvivalState.FullHealth)
        {
            Check(++steps < 300, "The player does not land.");
            fastest = DownwardSpeed(player);
            await StepAsync(null).ConfigureAwait(false);
        }
        var height = fastest * fastest / (2 * PlanetSurfaceWalker.GravityStrength);
        var expected = SurvivalState.FullHealth - SurvivalOperations.FallDamage(fastest);
        Check(Math.Abs(height - fall) < 3 && Math.Abs(World().Life.State.Health - expected) < 120 && CurrentNotice?.StartsWith("The fall cost ", StringComparison.Ordinal) == true,
            $"A fall of {height:F1} m left {World().Life.State.Health} instead of about {expected} health.");
        Check(DescribeLife() == $"Health {(World().Life.State.Health + 99) / 100}" && ReferenceEquals(World().Items, starter), "The damage is not shown or moved items.");
        for (var step = 0; step < 60 * 12; step++)
            await StepAsync(null).ConfigureAwait(false);
        Check(World().Life.State.Health > expected + 20 && World().Life.State.Health < expected + 200, "The player does not recover after ten seconds.");

        // In the air without a place to put it down, the last standing place takes the bundle, or else nobody.
        var air = Add(player.Position, Scale(there, 20));
        var weak = World() with { Life = World().Life with { State = World().Life.State with { Health = 0 } } };
        Check(InventoryOperations.Relieve(starter, player.Position).Status == InventoryChangeStatus.Applied &&
            LeaveBundle(terrain, weak, air).Items.Containers is [var fallback] && Length(Subtract(fallback.Position, player.Position)) < 3,
            "The bundle did not move to the last standing place.");
        var stand = _lastStand;
        _lastStand = null;
        Check(ReferenceEquals(LeaveBundle(terrain, weak, air), weak), "A bundle without ground was made.");
        _lastStand = stand;

        while (!World().Life.State.IsDead)
        {
            Check(World().Items.Containers.IsEmpty && ReferenceEquals(World().Items, starter), "A living player lost something.");
            await StepAsync(60).ConfigureAwait(false);
        }
        CheckBundle(starter);
        var died = player.Position;
        Check(Length(Subtract(World().Items.Containers[0].Position, died)) < 3, "The bundle does not lie where the player died.");

        // Build over the start: a solid block, 2.5 m wide and 2 m high.
        Check(ConstructionAnchor.TryCreate(home, out var anchor), "The start has no grid.");
        var building = Build(from x in Enumerable.Range(-5, 10) from z in Enumerable.Range(-5, 10) from y in Enumerable.Range(0, 8) select (x, y, z));
        Check(building.IsValid() && await CommitStateAsync(terrain, World(), World() with { Construction = building }, token).ConfigureAwait(false), "The start was not built over.");

        var watch = Stopwatch.StartNew();
        player = await ReturnForProofAsync(terrain, player, token).ConfigureAwait(false);
        Check(!Collision(building).Intersects(CaveTerrain.Body(player.Position)) && Length(Subtract(player.Position, home)) < 12 &&
            Length(Subtract(player.Position, died)) > 2_500, "The player did not come back to a free place at the start.");
        Check(World().Life.State.IsDead && World().Items.Containers.Length == 1, "The way back changed the world.");
        // A game that continues here stands on new terrain as well and goes the way again.
        Check(!CanRelocate(terrain, player, out _), "New terrain does not hold the player.");
        await OpenMovementAsync(terrain, token).ConfigureAwait(false);
        Check(CanRelocate(terrain, player, out _), "A continued death cannot go back to the start.");
        Check(await ReviveAsync(terrain, token).ConfigureAwait(false) && !await ReviveAsync(terrain, token).ConfigureAwait(false), "The player did not recover once.");
        await StepAsync(null).ConfigureAwait(false);
        CheckBundle(starter);
        Check(World().Life.State.IsHealthy && DescribeLife() is null && DescribeBundle(player)?.StartsWith("Your bundle ", StringComparison.Ordinal) == true,
            $"The display after the return is wrong: {DescribeLife()} {DescribeBundle(player)}");

        // Emptying the bundle ends the way to it.
        var emptied = InventoryOperations.MoveAll(World().Items, World().Life.Bundle, 0, allowOverload: true);
        for (var move = 0; move < 4 && !emptied.State.Containers.IsEmpty; move++)
        {
            var worn = emptied.State.Carried.FirstOrDefault(static stack => stack.Item == InventoryItem.Backpack);
            var equipped = worn.Quantity == 0 ? emptied.State : InventoryOperations.Equip(emptied.State, worn.Slot).State;
            emptied = InventoryOperations.MoveAll(equipped, World().Life.Bundle, 0, allowOverload: true);
        }
        Check(emptied.State.Containers.IsEmpty && await PublishInventoryAsync(World(), emptied.State, token).ConfigureAwait(false) &&
            DescribeBundle(player) is null && Same(World().Items, starter), "The bundle does not give everything back once.");

        // The next death, on the blocks, leads into a closed room around the start. The tool lies in the bundle outside.
        for (var step = 0; step < 120; step++)
            await StepAsync(null).ConfigureAwait(false);
        Check(Length(player.Position) - Length(home) > 1.5, "The player does not stand on the blocks.");
        while (!World().Life.State.IsDead)
            await StepAsync(60).ConfigureAwait(false);
        CheckBundle(starter);
        var room = Build(from x in Enumerable.Range(-7, 14) from z in Enumerable.Range(-7, 14) from y in Enumerable.Range(-1, 11)
            where x is -7 or 6 || z is -7 or 6 || y is -1 or 9 select (x, y, z));
        Check(room.IsValid() && await CommitStateAsync(terrain, World(), World() with { Construction = room }, token).ConfigureAwait(false), "The room was not built.");
        player = await ReturnForProofAsync(terrain, player, token).ConfigureAwait(false);
        await OpenMovementAsync(terrain, token).ConfigureAwait(false);
        Check(await ReviveAsync(terrain, token).ConfigureAwait(false) && World().Items.Equipped.IsEmpty, "The player did not recover in the room.");
        // A shaft of blocks around the body: the level ground lies behind its walls.
        var shaft = World() with
        {
            Items = starter,
            Construction = Build(from x in Enumerable.Range(-3, 6) from z in Enumerable.Range(-3, 6) from y in Enumerable.Range(0, 8)
                where x is -3 or 2 || z is -3 or 2 select (x, y, z))
        };
        Check(LeaveBundle(terrain, shaft, player.Position).Items.Containers is [var inside] && Length(Subtract(Unit(inside.Position), Unit(player.Position))) * Length(home) < .3,
            "The bundle lies behind the wall.");
        var door = room.Blocks.Where(static block => block is { X: -7, Y: >= 0 and < 9, Z: >= -3 and < 3 }).ToArray();
        var goal = Add(home, Scale(Subtract(door.First(static block => block.Z == 0).Box(anchor).Center, home), 3));
        Check(await WalkOutAsync().ConfigureAwait(false) < 2.5, "The room is not closed.");
        foreach (var block in door)
        {
            var before = World();
            var removed = BaseOperations.Remove(before.Construction, before.Power, before.Items, block.Id);
            Check(removed.Status == ConstructionStatus.Applied && await CommitStateAsync(terrain, before,
                before with { Construction = removed.Construction, Items = removed.Inventory }, token).ConfigureAwait(false),
                $"A wall stays closed without the tool ({removed.Status}).");
        }
        Check(await WalkOutAsync().ConfigureAwait(false) > 3, $"The player does not leave the opened room ({Length(Subtract(player.Position, home)):F1} m).");
        return $"PASS: {PlanetName}: a fall of {height:F0} m costs {(SurvivalState.FullHealth - expected) / 100} health; death leaves one bundle; " +
            $"the player returns from 3 km to a free place beside the blocked start ({watch.Elapsed.TotalMilliseconds:F0} ms with terrain) " +
            "and leaves a closed room at the start without the tool.";

        CaveInventory World() => ReadInventory()!;

        ConstructionState Build(IEnumerable<(int X, int Y, int Z)> cells)
        {
            var cubes = cells.Select((at, index) => new ConstructionBlock((uint)index + 2, 1, (short)at.X, (short)at.Y, (short)at.Z,
                ConstructionBlockType.StoneCube, 0)).ToArray();
            return new(1, (uint)cubes.Length + 2, [anchor with { Id = 1 }], [.. cubes]);
        }

        // Walks towards a place outside for three seconds and returns the distance from the start.
        async Task<double> WalkOutAsync()
        {
            for (var step = 0; step < 180; step++)
            {
                var up = Unit(player.Position);
                var towards = LevelHeading(Subtract(goal, player.Position), up);
                await StepAsync(null, Dot(towards, player.Heading), Dot(towards, CraftPose.Cross(player.Heading, up))).ConfigureAwait(false);
            }
            return Length(Subtract(player.Position, home));
        }

        async Task StepAsync(double? impact, double forward = 0, double right = 0)
        {
            player = await StepForProofAsync(terrain, player, impact, token, forward, right).ConfigureAwait(false);
        }
    }

    /// <summary>One step like in the game loop. An impact replaces the speed before the step.</summary>
    private async Task<PlanetWalkState> StepForProofAsync(VolumeStreamingCoordinator terrain, PlanetWalkState player, double? impact, CancellationToken token,
        double forward = 0, double right = 0, double vertical = 0)
    {
        terrain.BeginTick(await BeginAsync(token).ConfigureAwait(false));
        var draft = PlanWalkingStep(terrain, player, forward, right, out var status, vertical);
        Check(draft is not null, $"The step was held ({status}).");
        var before = ReadInventory();
        var life = PlanLife(terrain, impact is { } speed ? player with { Velocity = Scale(Unit(player.Position), -speed) } : player,
            draft!.Result, falling: true);
        var cut = await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false);
        Check(Finish(cut, terrain.TryPrepareMovement(draft, cut, [], life)).Status == BarrierStatus.Committed, "The step did not commit.");
        ObserveSwimming(draft.Result);
        FinishLife(before, life, draft.Result);
        Drain(terrain);
        return draft.Result.State;
    }

    /// <summary>The way back with the game's own search for a place, but without a renderer.</summary>
    private async Task<PlanetWalkState> ReturnForProofAsync(VolumeStreamingCoordinator terrain, PlanetWalkState player, CancellationToken token,
        IEnumerable<PlanetVector>? to = null)
    {
        var (stand, status) = await TryReturnForProofAsync(terrain, player, to ?? ReturnPlaces(FindHome()!.Value), token).ConfigureAwait(false);
        return stand ?? throw new InvalidOperationException($"No place to stand at the start ({status}).");
    }

    private async Task<(PlanetWalkState? Stand, VolumeRelocationStatus Status)> TryReturnForProofAsync(VolumeStreamingCoordinator terrain, PlanetWalkState player,
        IEnumerable<PlanetVector> places, CancellationToken token)
    {
        var root = (VolumeWorldRoot)_ports.Committed.Read().Root;
        var first = places.First();
        var selection = SelectTerrain(first, LevelHeading(player.Heading, Unit(first)));
        // Near the start the player keeps the render origin, like in the game.
        var view = terrain.ChangeView(terrain.View.Frame.TryRebase(first, out var frame) ? frame : terrain.View.Frame, terrain.View.RendererEpoch);
        Check(terrain.ConfirmMask(view), "The start has no mask.");
        Check(terrain.TryStage(VolumeWorkClass.Movement, selection, _published.TerrainRevision, _published.TerrainRevision,
            MeshBytes, Charge(selection), Field, out var staged) == VolumeAdmission.Accepted && staged is not null, "The terrain at the start was refused.");
        using var work = staged!;
        Check(await ExecuteTerrainAsync(work, token).ConfigureAwait(false), "The terrain at the start failed.");
        var state = (CaveInventory)root.State;
        var obstacles = state.Construction.Blocks.IsEmpty ? null : Collision(state.Construction);
        var attempt = new ConsoleRelocationAttempt(root, new(root.Terrain, player, first), selection, obstacles, places);
        _ = await BeginAsync(token).ConfigureAwait(false);
        var cut = await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false);
        var prepared = PrepareFirstPlace(attempt, (VolumeRelocationRequest request, out VolumeRelocationStatus status, out PlanetWalkState? pose) =>
            terrain.TryPrepareRelocation(work.Generation, cut, [], request, out status, out pose, obstacles?.Query), out var stand);
        if (prepared is null)
        {
            Finish(cut);
            return (null, attempt.Status);
        }
        Check(Finish(cut, prepared).Status == BarrierStatus.Committed && stand is not null, "The way back was not committed.");
        using var registration = terrain.TryRegisterFrame(work.Generation, view, ++_sequence)
            ?? throw new InvalidOperationException("The start has no frame registration.");
        Check(terrain.AcknowledgeFrame(registration), "The start was not presented.");
        Drain(terrain);
        _published = ((VolumeWorldRoot)_ports.Committed.Read().Root).Terrain;
        return (stand, attempt.Status);
    }

    /// <summary>Runs the rest of a death up to a step. A continued world starts where its save ended.</summary>
    internal async Task DieAndReturnAsync(VolumeStreamingCoordinator terrain, int stop, CancellationToken token)
    {
        var player = SavedPlayer;
        var life = ReadInventory()!.Life;
        if (stop == 0 || life is { Bundle: not 0, State.IsDead: false })
            return;
        while (!ReadInventory()!.Life.State.IsDead)
            player = await StepForProofAsync(terrain, player, 60, token).ConfigureAwait(false);
        CheckBundle(InventoryState.Starter);
        if (stop == 1)
            return;
        player = await ReturnForProofAsync(terrain, player, token).ConfigureAwait(false);
        CheckBundle(InventoryState.Starter);
        if (stop == 2)
            return;
        Check(await ReviveAsync(terrain, token).ConfigureAwait(false), "The player did not recover.");
    }

    internal void ProveReturned()
    {
        CheckBundle(InventoryState.Starter);
        Check(ReadInventory()!.Life.State.IsHealthy && Length(Subtract(SavedPlayer.Position, FindHome()!.Value)) < 12, "The player is not healthy at the start.");
    }

    private void CheckBundle(InventoryState before)
    {
        var world = ReadInventory()!;
        Check(world.Items is { Carried.IsEmpty: true, Equipped.IsEmpty: true, Containers: [{ Kind: InventoryContainerKind.ReliefDrop } bundle] } &&
            world.Life.FindBundle(world.Items) == bundle && Same(world.Items, before), $"The bundle does not hold everything once: {world.Items.Carried.Length} carried, {world.Items.Equipped.Length} worn, {world.Items.Containers.Length} bundles.");
    }

    /// <summary>Whether both hold the same amount of every item, wherever it is.</summary>
    private static bool Same(InventoryState left, InventoryState right) =>
        Enum.GetValues<InventoryItem>().All(item => Total(left, item) == Total(right, item));

    private static int Total(InventoryState state, InventoryItem item) =>
        state.Carried.Concat(state.Equipped).Concat(state.Containers.SelectMany(static owner => owner.Stacks)).Where(stack => stack.Item == item).Sum(static stack => stack.Quantity);
}
