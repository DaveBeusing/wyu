using System.Diagnostics;
using System.Text.Json;
using Groundwork.Core;
using Groundwork.Persistence;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;
using static WorldsYetUnseen.Client.LocalEditReusePreviewProof;

namespace WorldsYetUnseen.Client;

/// <summary>What the player got out of a world and what it holds, counted apart from the inventory of the game.</summary>
internal sealed class FeatureSoakLedger
{
    internal long Ore, Coal, Stone;
    internal long Steps;
    internal int Edits, Origins, Flights, RefusedTakeoffs, Deaths, Swims, Showers, Drowned, Frozen, Kept, ChestsMade, ModulesMade, Metal, Saves, Autosaves, Copies, Contacts;
    internal long PeakBytes, BusyPeakBytes;
    internal int PeakHandles;
    internal (long Ore, long Coal, long Metal, long Stone, long Chests, long Modules)? Start;
    // What the player had and wore at the last death. A session can end before the way back. Modules go back on only at
    // the workbench, so they count as had.
    internal (string All, string Worn) Belongings;
    // Summit Sea: the place of the base, the holes in deposits, and a bundle that a second death made the game forget.
    internal PlanetVector Camp;
    internal readonly List<MinedPlace> Mines = [];
    internal readonly Dictionary<PlanetDeposit, int> Visits = [];
    internal (ulong Id, string Contents)? Lost;
    internal int IdleSeconds, Rechecks, Refills, Recovered, ExtraDeaths, CourseDeaths, Colds, Heats, FullBuilds, Rooms, BlockRooms, RoomsLeftOut, Shafts, Quarries, Reopened;
    // What heaters gave off, and what devices held when they were dismantled.
    internal long HeatLost, EnergyDismantled;
    // For a second game that opens a save of this one: the room around the player, or null for an open one.
    internal (Room Room, double Air)? Expected;
    internal ((long Ore, long Coal, long Metal, long Stone, long Chests, long Modules) Items, string Devices) Found;
    internal readonly int[] Course = new int[6];
    // Beds: how often the play ran, what it could not do, and where deaths ended while a bed stood.
    internal int Beds, BedsLeftOut, BedWakes, BedRefusals, BedsReopened;
    internal readonly int[] BedPlays = new int[5];

    internal static (string All, string Worn) ReadBelongings(InventoryState items) => (List(items.Carried.Concat(items.Equipped)),
        List(items.Equipped.Where(static stack => InventoryItems.TryGet(stack.Item, out var item) && !item.NeedsWorkbench)));

    /// <summary>The amount of each item, whatever stacks it lies in.</summary>
    internal static string List(IEnumerable<InventoryStack> stacks) =>
        string.Join(", ", stacks.GroupBy(static stack => stack.Item).OrderBy(static item => item.Key)
            .Select(static item => $"{item.Sum(static stack => stack.Quantity)} {item.Key}"));

    /// <summary>All material in the world. Chests, modules, devices and cables count with what they cost.</summary>
    internal static (long Ore, long Coal, long Metal, long Stone, long Chests, long Modules) Count(CaveInventory world)
    {
        long ore = world.Power.Cables.Length, coal = 0, metal = 0, stone = 0, chests = 0, modules = 0;
        foreach (var stack in world.Items.Carried.Concat(world.Items.Equipped).Concat(world.Items.Containers.SelectMany(static owner => owner.Stacks)))
            Add(stack.Item, stack.Quantity);
        chests += world.Items.Containers.Count(static owner => owner.Kind == InventoryContainerKind.Chest);
        foreach (var block in world.Construction.Blocks)
        {
            Check(ConstructionBlocks.TryGet(block.Type, out var definition), "A block has no price.");
            foreach (var cost in definition.Cost)
                Add(cost.Item, cost.Quantity);
        }
        foreach (var device in world.Power.Devices)
        {
            if (device.Kind == PowerDeviceKind.Workbench && WorkbenchRecipes.TryGet(device.Recipe, out var recipe))
                foreach (var cost in recipe.Cost)
                    Add(cost.Item, (long)cost.Quantity * device.Input);
            else if (device.Input != 0 && device.Kind != PowerDeviceKind.Heater)
                Add(device.Kind == PowerDeviceKind.Smelter ? InventoryItem.Ore : InventoryItem.Coal, device.Input);
            if (PowerOperations.OutputOf(device) is { } product)
                Add(product, device.Output);
        }
        return (ore, coal, metal, stone, chests, modules);

        void Add(InventoryItem item, long quantity)
        {
            switch (item)
            {
                case InventoryItem.Ore: ore += quantity; break;
                case InventoryItem.Coal: coal += quantity; break;
                case InventoryItem.Metal: metal += quantity; break;
                case InventoryItem.Stone: stone += quantity; break;
                case InventoryItem.Chest: chests += quantity; break;
                case InventoryItem.ScannerModule: modules += quantity; break;
            }
        }
    }

    /// <summary>Every piece of material and every unit of energy must still be somewhere.</summary>
    internal void Verify(CaveInventory world)
    {
        var now = Count(world);
        var start = Start ??= now;
        var (chests, modules) = (now.Chests - start.Chests, now.Modules - start.Modules);
        // A chest takes 4 metal and 5 stone, a module 6 metal and 4 coal, and each metal 2 ore.
        var smelted = now.Metal + 4 * chests + 6 * modules - start.Metal;
        var burned = start.Coal + Coal - now.Coal - 4 * modules;
        Check(now.Ore + 2 * smelted == start.Ore + Ore, $"Ore is missing: {start.Ore} + {Ore} mined became {now.Ore} and {smelted} metal.");
        Check(now.Stone + 5 * chests == start.Stone + Stone, $"Stone is missing: {start.Stone} + {Stone} dug became {now.Stone} and {chests} chests.");
        Check(WorkbenchRecipes.TryGet(WorkbenchRecipe.Chest, out var chest) & WorkbenchRecipes.TryGet(WorkbenchRecipe.ScannerModule, out var module), "A recipe is gone.");
        var energy = world.Power.Devices.Sum(static device => (long)device.Energy) + smelted * PowerRules.MetalEnergy +
            chests * chest.Energy + modules * module.Energy + HeatLost + EnergyDismantled;
        Check(burned >= 0 && burned * PowerRules.CoalEnergy == energy, $"{burned} burned coal do not match the energy {energy}.");
        Check(BaseOperations.Matches(world.Construction, world.Power), "Blocks and devices differ.");
        (Metal, ChestsMade, ModulesMade) = ((int)smelted, (int)chests, (int)modules);
    }
}

// Plays the features together for simulated hours: mining, power, workbench, scanner module, chests, waypoints, changed
// keys, solid trees, swimming, snow, flights, saves, autosaves, world copies and the trash. There is no renderer and no window.
internal static partial class GameHost
{
    internal const int SoakSessions = 4;
    internal const int SoakCycles = 3;
    internal const int SoakCourse = 2;

    internal static int RunFeatureSoak(string sessions)
    {
        if (!int.TryParse(sessions, out var count) || count is < SoakSessions or > 1_000)
        {
            Console.Error.WriteLine($"Usage: --feature-soak-proof <sessions from {SoakSessions}>");
            return 2;
        }
        VerifyFeatureSoak(count);
        // Nobody starts another world with low mountains, but older ones go on.
        VerifyFeatureSoak(VolumeWorldSlot.WorldProfile.SummitSea, count);
        return 0;
    }

    internal static void VerifyFeatureSoak(int sessions = SoakSessions)
    {
        VerifyFeatureSoak(VolumeWorldSlot.WorldProfile.Seamed, sessions);
        VerifyFeatureSoak(VolumeWorldSlot.WorldProfile.Reference, sessions);
        VerifyFeatureSoak(VolumeWorldSlot.WorldProfile.AlpineSummitSea, sessions);
    }

    private static void VerifyFeatureSoak(VolumeWorldSlot.WorldProfile profile, int sessions)
    {
        const int warmup = 2;
        const long memoryAllowance = 4 * 1024 * 1024;
        const int handleAllowance = 32;
        const int baselineSeconds = 35;
        const int idleSeconds = 90;
        var sea = profile is VolumeWorldSlot.WorldProfile.SummitSea or VolumeWorldSlot.WorldProfile.AlpineSummitSea;
        var started = Stopwatch.GetTimestamp();
        var storage = Path.Combine(Path.GetTempPath(), "wyu-soak-" + Guid.NewGuid().ToString("N"));
        var root = Path.Combine(storage, "v2");
        var ledger = new FeatureSoakLedger();
        VolumeCheckpoint? saved = null;
        long memory = 0;
        var handles = 0;
        try
        {
            // Checkpoint files need Windows storage. Elsewhere every save is encoded and decoded in memory.
            var files = OperatingSystem.IsWindows();
            Guid id = default;
            if (files)
                using (var created = VolumeWorldSlot.Create(root, SoakSeed(profile), profile))
                    id = created.Id;
            for (var session = 0; session < sessions; session++)
            {
                using var cancel = new CancellationTokenSource(TimeSpan.FromMinutes(5));
                using (var slot = files ? Continue(root, id, saved) : null)
                {
                    slot?.EnableAutosave();
                    var resume = slot is null ? saved : slot.Resume;
                    var number = session;
                    saved = RunEditProofWorld(world => VolumeExploration.RunSoakSessionAsync(world, slot, profile, resume, ledger, number, cancel.Token),
                        resume?.Tick ?? 0, world => resume is null ? new CaveInventory(world, SoakInventory()) : RestoreSoak(world, resume));
                }
                if (files)
                    id = MoveWorld(root, id, saved, ledger, copy: session % 2 == 1);

                var (bytes, open) = VolumeExploration.MeasureSoak();
                if (session + 1 < warmup)
                    continue;
                if (session + 1 == warmup)
                {
                    // The runtime keeps used buffers for the next ones and gives them back after some idle seconds.
                    // In the baseline they would hide growth.
                    Thread.Sleep(baselineSeconds * 1_000);
                    (memory, handles) = (VolumeExploration.MeasureSoak().Bytes, open);
                    continue;
                }
                ledger.BusyPeakBytes = Math.Max(ledger.BusyPeakBytes, bytes);
                var idle = 0;
                for (; bytes - memory > memoryAllowance && idle < idleSeconds; idle++)
                {
                    Thread.Sleep(1_000);
                    bytes = VolumeExploration.MeasureSoak().Bytes;
                }
                ledger.IdleSeconds += idle;
                ledger.PeakBytes = Math.Max(ledger.PeakBytes, bytes);
                ledger.PeakHandles = Math.Max(ledger.PeakHandles, open);
                Check(bytes - memory <= memoryAllowance, $"Managed memory grew from {memory:N0} to {bytes:N0} bytes by session {session + 1}.");
                Check(open - handles <= handleAllowance, $"Open handles grew from {handles} to {open} by session {session + 1}.");
            }
            // A shaft is rare: one in about 40 rooms. More of them mean that closed rooms count as open.
            Check(ledger.Shafts <= 1 + ledger.Rooms / 8, $"{ledger.Shafts} of {ledger.Rooms} rooms had a shaft beside the lid.");
            // The run must have used what it is about.
            var flights = sea ? sessions : sessions * SoakCycles;
            Check(ledger.Flights == flights && ledger.Deaths == sessions + ledger.ExtraDeaths && (profile == VolumeWorldSlot.WorldProfile.Reference ? ledger.Contacts > 0 && ledger.Edits > 0 :
                sea ? ledger.Swims == sessions && ledger.Showers == sessions && ledger is { Drowned: > 0, Frozen: > 0, Kept: > 0, Ore: > 0, Coal: > 0, Metal: > 0, ModulesMade: > 0, ChestsMade: > 0, Rechecks: > 0, Refills: > 0, Recovered: > 0 } :
                ledger is { Ore: > 0, Coal: > 0, Metal: > 0, ChestsMade: > 0, ModulesMade: > 0 }), $"The run left out a feature: {ledger.Metal} metal, {ledger.ChestsMade} chests, {ledger.ModulesMade} modules, {ledger.Contacts} steps beside a prop, {ledger.Deaths} deaths, {ledger.Swims} dives, {ledger.Showers} showers, {ledger.Rechecks} mined places found again, {ledger.Refills} filled and dug again, {ledger.Recovered} forgotten bundles fetched.");
            Check(ledger.FullBuilds > 0 && (profile == VolumeWorldSlot.WorldProfile.Seamed || ledger.Colds == sessions && ledger.Heats == sessions), "The run left out a full build, frost or heat.");
            Check(ledger.Beds == sessions && ledger.BedWakes > sessions && (ledger.BedRefusals > 0 || !sea) && ledger.BedPlays.Count(static plays => plays > 0) >= 3, $"The run left out a bed: {ledger.Beds} plays, {ledger.BedWakes} awake at a bed, {ledger.BedRefusals} refused, {string.Join(", ", ledger.BedPlays)}, {ledger.BedsLeftOut} left out.");
            Check(ledger.Rooms > 1 && ledger.BlockRooms > 0, "The run left out a heated room.");
            Check(ledger.Course.Take(sea ? 6 : 4).All(static count => count > 0), "The run left out a place to die.");
            // The last save must be readable as well.
            if (files)
                Continue(root, id, saved).Dispose();
        }
        finally
        {
            if (Directory.Exists(storage))
                Directory.Delete(storage, recursive: true);
        }
        Console.WriteLine(FormattableString.Invariant($"PASS: features together, {VolumeWorldSlot.ProfileName(profile)}{(profile == VolumeWorldSlot.WorldProfile.AlpineSummitSea ? " with high mountains" : "")}, {sessions} sessions, {ledger.Steps / 216_000d:F1} h in {Stopwatch.GetElapsedTime(started).TotalSeconds:F0} s: ") +
            FormattableString.Invariant($"{ledger.Origins} render origins, {ledger.Edits} terrain edits, mined {ledger.Ore} ore and {ledger.Coal} coal, stone {ledger.Stone:+0;-0;0}, {ledger.Metal} metal, {ledger.ChestsMade} chests and {ledger.ModulesMade} scanner modules made, ") +
            FormattableString.Invariant($"{ledger.Contacts} steps beside a prop, {ledger.Swims} dives until the air ended, {ledger.Showers} snow showers, {ledger.Drowned} drowned, {ledger.Frozen} frozen, {ledger.Kept} without a bundle, {ledger.Rechecks} mined places still empty after loading, {ledger.Refills} filled and dug again, {ledger.Recovered} forgotten bundles fetched, {ledger.Flights} flights after {ledger.RefusedTakeoffs} refused places, {ledger.Saves} saves, {ledger.Autosaves} autosaves, {ledger.Copies} world copies, {ledger.Deaths} deaths with the way back (pit {ledger.Course[0]}, wall {ledger.Course[1]}, slope beside a pit {ledger.Course[2]}, blocks {ledger.Course[3]}, sea floor {ledger.Course[4]}, below the surface {ledger.Course[5]}, frost {ledger.Colds}, heat {ledger.Heats}). {ledger.FullBuilds} terrains after an edit equal a full build. {ledger.Rooms} heated rooms, {ledger.BlockRooms} of them below blocks, {ledger.Shafts} with a shaft beside the lid that more ground closed, {ledger.RoomsLeftOut} left out for want of material or space, read again from {ledger.Reopened} saves. {ledger.BedWakes} times awake at a bed, {ledger.BedRefusals} times at the start because the bed was buried or flooded (plays: dismantled {ledger.BedPlays[0]}, buried {ledger.BedPlays[1]}, closed in {ledger.BedPlays[2]}, undermined {ledger.BedPlays[3]}, flooded {ledger.BedPlays[4]}; {ledger.BedsLeftOut} left out), {ledger.BedsReopened} saves with a death at the bed. Nothing was lost. ") +
            FormattableString.Invariant($"Managed memory between sessions {memory >> 10} KiB, peak {ledger.BusyPeakBytes >> 10} KiB and {ledger.PeakBytes >> 10} KiB after {ledger.IdleSeconds} idle seconds; open handles {handles}, peak {ledger.PeakHandles}. ") +
            (OperatingSystem.IsWindows() ? "No renderer." : "Saves in memory only. No renderer."));
    }

    private static InventoryState SoakInventory()
    {
        // Enough to build the first supply. Everything after that has to be mined and made.
        var items = InventoryState.Starter;
        foreach (var slot in new ushort[] { 1, 2, 3 })
            items = InventoryOperations.Equip(items, slot).State;
        var start = InventoryOperations.Acquire(items, [new(InventoryItem.Ore, 48), new(InventoryItem.Metal, 4), new(InventoryItem.Coal, 20),
            new(InventoryItem.Stone, 60)]);
        Check(start.Status == InventoryChangeStatus.Applied, $"The player cannot carry the start ({start.Status}).");
        return start.State;
    }

    /// <summary>The bases, pits and rooms of a session need firm ground around the start, well above the sea.</summary>
    internal static ulong SoakSeed(VolumeWorldSlot.WorldProfile profile) =>
        profile == VolumeWorldSlot.WorldProfile.AlpineSummitSea ? 5 : CavePlanet.Seed;

    internal static VolumeWorldSlot.WorldProfile SoakProfile(ReferencePlanet? planet) => planet?.World switch
    {
        null => VolumeWorldSlot.WorldProfile.Seamed,
        ReferenceWorld.SummitSea => VolumeWorldSlot.WorldProfile.SummitSea,
        ReferenceWorld.AlpineSummitSea => VolumeWorldSlot.WorldProfile.AlpineSummitSea,
        _ => VolumeWorldSlot.WorldProfile.Reference,
    };

    /// <summary>Opens a save in a second game, looks at the room around the player and saves again.</summary>
    internal static void ReopenSoak(VolumeWorldSlot.WorldProfile profile, VolumeCheckpoint checkpoint, FeatureSoakLedger look, CancellationToken token) =>
        _ = RunEditProofWorld(world => VolumeExploration.RunSoakSessionAsync(world, null, profile, checkpoint, look, -1, token), checkpoint.Tick, world => RestoreSoak(world, checkpoint));

    private static CaveInventory RestoreSoak(WorldId world, VolumeCheckpoint checkpoint)
    {
        Check(InventoryCheckpoint.Read(checkpoint, out var items, out var construction, out var landing, out _, out var craft, out _,
            out var waypoints, out var power, out var life) == SaveGameValidation.Valid && items is not null && construction is not null, "A saved world cannot be read.");
        return new(world, items!, landing) { Construction = construction!, Craft = craft, Waypoints = waypoints, Power = power, Life = life };
    }

    /// <summary>Opens the world like the world selector, with its newer autosave if there is one.</summary>
    private static VolumeWorldSlot Continue(string root, Guid id, VolumeCheckpoint? saved)
    {
        if (saved is null)
            return VolumeWorldSlot.OpenWithoutSave(root, id) ?? throw new InvalidOperationException("The new world cannot be opened.");
        var slot = VolumeWorldSlot.Open(root, id, out var status) ?? throw new InvalidOperationException($"The saved world cannot be opened ({status}).");
        var autosave = VolumeWorldSlot.ReadAutosave(root, id, slot.Checkpoint, settle: true);
        Check(!autosave.Unreadable, "An autosave cannot be read.");
        if (autosave.Checkpoint is { } newer)
            Check(slot.TryResume(newer), "The autosave cannot be continued.");
        slot.ReplaceAutosaves(autosave.Replaceable);
        CheckSame(slot.Resume!, saved);
        return slot;
    }

    private static void CheckSame(VolumeCheckpoint actual, VolumeCheckpoint expected) =>
        Check(actual.Tick == expected.Tick && actual.TerrainRevision == expected.TerrainRevision && actual.Player == expected.Player &&
            actual.Overlay.SequenceEqual(expected.Overlay) && actual.Game.SequenceEqual(expected.Game),
            $"The stored world of tick {actual.Tick} differs from the one that was saved at tick {expected.Tick}.");

    /// <summary>Sends the world through the trash and back, and continues every second time in its copy.</summary>
    private static Guid MoveWorld(string root, Guid id, VolumeCheckpoint saved, FeatureSoakLedger ledger, bool copy)
    {
        Check(WorldTrash.Delete(root, id) == WorldMoveResult.Moved && VolumeWorldSlot.List(root).Length == 0 && WorldTrash.HasWorlds(root) &&
            WorldTrash.Restore(root, id) == WorldMoveResult.Moved, "The world did not come back from the trash.");
        if (!copy)
            return id;
        var copied = VolumeWorldSlot.CopyWorld(root, id);
        Check(copied.World is not null, $"The world was not copied: {copied.Message}");
        using (var original = Continue(root, id, saved)) { }
        Check(WorldTrash.Delete(root, id) == WorldMoveResult.Moved, "The original was not deleted.");
        // Only the test removes files here. The game never empties the trash.
        Directory.Delete(Path.Combine(Path.GetDirectoryName(root)!, "trash"), recursive: true);
        ledger.Copies++;
        return copied.World!.Value;
    }
}

internal sealed partial class VolumeExploration
{
    internal static (long Bytes, int Handles) MeasureSoak()
    {
        // The first collection can leave some megabytes that the next one frees.
        for (var pass = 0; pass < 2; pass++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        var bytes = GC.GetTotalMemory(forceFullCollection: true);
        using var process = Process.GetCurrentProcess();
        return (bytes, OperatingSystem.IsWindows() ? process.HandleCount : Directory.GetFiles("/proc/self/fd").Length);
    }

    /// <summary>One session from opening the world to its last save, which the next session has to find again.</summary>
    internal static async Task<VolumeCheckpoint> RunSoakSessionAsync(WorldSafetyPorts world, VolumeWorldSlot? slot, VolumeWorldSlot.WorldProfile profile,
        VolumeCheckpoint? resume, FeatureSoakLedger ledger, int session, CancellationToken token)
    {
        var identity = new Guid("3f0f6f0a-52d8-4a0e-9d1c-6f1f2f6f7a10");
        var coal = profile == VolumeWorldSlot.WorldProfile.Seamed;
        var planet = slot is not null ? slot.Planet : coal ? null : new ReferencePlanet(identity, GameHost.SoakSeed(profile),
            profile switch
            {
                VolumeWorldSlot.WorldProfile.SummitSea => ReferenceWorld.SummitSea,
                VolumeWorldSlot.WorldProfile.AlpineSummitSea => ReferenceWorld.AlpineSummitSea,
                _ => ReferenceWorld.FarHorizon,
            });
        using var exploration = new VolumeExploration(world, planet, null!, null, null, slot, null,
            volumeAurora: planet is { HasSea: true } ? new(PreviewClouds: true, PreviewCloudLayers: true, PreviewRain: true) : null)
        {
            UnsavedCave = slot is null && coal ? new(identity, CavePlanet.Seed, coal: true) : null,
            UnsavedPlanet = slot is null && !coal
        };
        exploration._tick = resume?.Tick ?? 0;
        using var terrain = exploration.CreateTerrain(resume);
        await using var autosave = slot is null ? null : exploration._autosave = new WorldAutosave(slot, () => exploration._autosaveProofTime);
        if (planet is not null)
            exploration.Props = ReferenceProps.ForProof(planet, receipts: false, solid: true);
        try
        {
            var soak = new FeatureSoak(exploration, terrain, slot, planet, ledger, token);
            return await (session < 0 ? (ledger.Expected is null ? soak.LookAtBedAsync(resume!) : soak.LookAsync(resume!)) : soak.PlayAsync(resume, session)).ConfigureAwait(false);
        }
        finally
        {
            await exploration.DropWalkTerrainAsync().ConfigureAwait(false);
            if (exploration.Props is { } props)
                await props.StopAsync().ConfigureAwait(false);
        }
    }

    private sealed partial class FeatureSoak(VolumeExploration game, VolumeStreamingCoordinator terrain, VolumeWorldSlot? slot,
        ReferencePlanet? planet, FeatureSoakLedger ledger, CancellationToken token)
    {
        // One cycle stands for ten minutes.
        private const int StepsPerCycle = 36_000;
        private const int RoamSteps = 400;
        // The start of a new world above the cave mouth. The base stands here.
        private static readonly PlanetVector Camp = CavePlanet.SurfaceProbe;
        private readonly KeyBindings _keys = ChangedKeys();
        private PlanetWalkState _player;
        private ulong _input;
        private long _cycleSteps;

        private CaveInventory World => game.ReadInventory()!;

        internal async Task<VolumeCheckpoint> PlayAsync(VolumeCheckpoint? resume, int session)
        {
            game.ApplyAudioSettings(game.AudioSettings with { Keys = _keys });
            await OpenAsync(resume).ConfigureAwait(false);
            ledger.Verify(World);
            for (var cycle = 0; cycle < GameHost.SoakCycles; cycle++)
            {
                _cycleSteps = 0;
                if (game.cave is not null)
                {
                    // One way down in every second session gives enough for the next cycles.
                    if (cycle == 0 && session % 2 == 0)
                        await MineAsync().ConfigureAwait(false);
                    // A bed can stand out of reach of the base.
                    if (Length(Subtract(_player.Position, ledger.Camp)) > 3)
                        await GoToCampAsync().ConfigureAwait(false);
                    await UseBaseAsync().ConfigureAwait(false);
                }
                else if (planet!.HasSea)
                {
                    await PlayMineCycleAsync(cycle).ConfigureAwait(false);
                    await PlaySeaCycleAsync(cycle, digs: session % 2 == 0).ConfigureAwait(false);
                }
                else
                    await PlaySurfaceCycleAsync().ConfigureAwait(false);
                await ChangeWaypointsAsync(session * GameHost.SoakCycles + cycle).ConfigureAwait(false);
                if (planet is not { HasSea: true } || cycle == session % GameHost.SoakCycles)
                    await FlyAsync().ConfigureAwait(false);
                if (planet is { HasSea: true } && cycle == 1)
                    await LeaveSnowAsync().ConfigureAwait(false);
                if (cycle == 1)
                {
                    await PlayDeathCourseAsync().ConfigureAwait(false);
                    await DigFieldAsync().ConfigureAwait(false);
                    await PlayRoomAsync().ConfigureAwait(false);
                    await PlayBedAsync().ConfigureAwait(false);
                    await PlayClimateAsync().ConfigureAwait(false);
                }
                while (_cycleSteps < StepsPerCycle)
                    await StepAsync(null).ConfigureAwait(false);
                if (cycle == GameHost.SoakCycles - 1)
                {
                    Check(!World.Life.State.IsDead, $"The resting player died at {_player.Position}: {game.DescribeLife()}");
                    if (planet is { HasSea: true } && session % 4 != 1)
                        await DieInNatureAsync(session % 4).ConfigureAwait(false);
                    else
                    {
                        if (planet is { HasSea: true })
                            await LoseBundleAsync().ConfigureAwait(false);
                        await DieAsync().ConfigureAwait(false);
                    }
                    // Every second session ends before the way back, so that the next one starts with it.
                    if (session % 2 == 1)
                        await ReturnAsync().ConfigureAwait(false);
                }
                ledger.Verify(World);
                await SaveAsync().ConfigureAwait(false);
                var statistics = terrain.Statistics;
                await game.DropWalkTerrainAsync().ConfigureAwait(false);
                Check(terrain.Statistics is { Stopped: false, Readers: 0, Generations: 1 },
                    $"A cycle left {statistics.Readers} readers and {statistics.Generations} terrain generations.");
            }
            // Every second session ends without a save by hand, so that the next one continues its autosave.
            if (session % 2 == 1)
                await StepAsync(null).ConfigureAwait(false);
            if (slot is null)
                return await SaveAsync().ConfigureAwait(false);
            if (session % 2 == 0)
                return slot.Checkpoint!;
            await game.ProveNextAutosaveAsync(terrain, token).ConfigureAwait(false);
            ledger.Autosaves++;
            var offer = VolumeWorldSlot.ReadAutosave(slot.Root, slot.Id, slot.Checkpoint, settle: false).Checkpoint;
            return offer ?? throw new InvalidOperationException("The last autosave is not offered.");
        }

        private async Task OpenAsync(VolumeCheckpoint? resume)
        {
            var position = resume?.Player?.Position ?? planet?.FindSpawnCandidates().First() ?? CaveTerrain.Probes().First();
            var heading = game.cave is null ? East : CavePlanet.Heading;
            Check(terrain.View.Frame.TryRebase(position, out var frame), "The first frame was refused.");
            _player = new(position, heading, default);
            await LoadAsync(VolumeWorkClass.Movement, frame, 1, position, revision: resume?.TerrainRevision ?? 1).ConfigureAwait(false);
            if (resume?.Player is { } saved)
                _player = saved;
            else if (planet is not null)
            {
                Check(planet.TryConfirmSpawn(terrain, position, out var spawn), "The new world has no start.");
                _player = new(spawn.Foot, East, default);
            }
            else
                using (var lease = terrain.TryRead())
                    _player = CaveTerrain.TryConfirm(lease!, position) ?? throw new InvalidOperationException("The new cave world has no start.");
            await StandAsync().ConfigureAwait(false);
            if (World.Life.State.IsDead)
                await ReturnAsync().ConfigureAwait(false);
            if (resume is not null || !game.HasOre)
                return;
            await BuildBaseAsync().ConfigureAwait(false);
            ledger.Camp = _player.Position;
        }

        // ---- Movement and terrain windows

        private async Task LoadAsync(VolumeWorkClass path, PlanetLocalFrame frame, ulong epoch, PlanetVector center, int supportCells = 8,
            ulong? revision = null)
        {
            var selection = game.SelectTerrain(center, _player.Heading, supportCells: supportCells);
            using var donor = path == VolumeWorkClass.Movement && revision is null ? await game.TakeWalkTerrainAsync(selection).ConfigureAwait(false) : null;
            var before = revision is null ? game._published.TerrainRevision : 0;
            var view = terrain.ChangeView(frame, epoch);
            Check(terrain.ConfirmMask(view), "A terrain mask was refused.");
            var (work, admission) = await game.AdmitTerrainAsync(terrain, new(path, view, before, revision ?? before, selection, null),
                Stopwatch.GetTimestamp(), token).ConfigureAwait(false);
            Check(admission == VolumeAdmission.Accepted && work is not null, $"A terrain window was not admitted ({admission}).");
            using var owned = work!;
            Check(await ExecuteTerrainAsync(owned, token, prebuilt: donor).ConfigureAwait(false), "A terrain window did not build.");
            await game.PublishLocalEditCpuWork(terrain, owned, view, token).ConfigureAwait(false);
            await SealOpenTickAsync().ConfigureAwait(false);
            game._selection = selection;
            ledger.Origins++;
            if (game.Props is not { } props)
                return;
            props.Refresh(terrain, game._published, selection, _player.Position, null, token);
            while (props.PlacementActive)
            {
                await Task.Delay(1, token).ConfigureAwait(false);
                props.Pump();
            }
            Check(props.Failed == 0, "A prop placement failed.");
        }

        // The publication leaves a tick open. The game would use it for the next step.
        private async Task SealOpenTickAsync() =>
            game.Finish(await game.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));

        private async Task StepAsync(Func<VolumeMovementDraft?>? plan, bool falling = true, double? impact = null)
        {
            terrain.BeginTick(await game.BeginAsync(token).ConfigureAwait(false));
            var draft = plan?.Invoke();
            var before = World;
            var life = draft is null ? null : game.PlanLife(terrain, impact is { } speed ? _player with { Velocity = Scale(Unit(_player.Position), -speed) } : _player,
                draft.Result, falling);
            var cut = await game.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false);
            if (draft is null)
                game.Finish(cut);
            else
            {
                Check(game.Finish(cut, terrain.TryPrepareMovement(draft, cut, [], life)).Status == BarrierStatus.Committed, "A step did not commit.");
                var previous = _player.Position;
                _player = draft.Result.State;
                game.PrepareWalkTerrain(terrain, previous, _player, token);
                game.ObserveSwimming(draft.Result);
                game.ObserveRain(terrain, _player.Position);
                game._environmentTick++;
                game.FinishLife(before, life, draft.Result);
            }
            game.Drain(terrain);
            ledger.Steps++;
            _cycleSteps++;
            game._powerSteps++;
            var (power, seconds) = (World.Power, game._powerSteps);
            await game.AdvancePowerAsync(terrain, token).ConfigureAwait(false);
            CountHeat(power, seconds);
            if (draft is not null && terrain.View.Frame.TryRebase(_player.Position, out var frame))
                await LoadAsync(VolumeWorkClass.Movement, frame, terrain.View.RendererEpoch, _player.Position).ConfigureAwait(false);
        }

        private Task StandAsync() => WalkAsync(0, 0);

        private Task WalkAsync(double forward, double right) => StepAsync(() => game.PlanWalkingStep(terrain, _player, forward, right, out _));

        /// <summary>One step in the direction of a place, turned by an angle.</summary>
        private Task WalkToAsync(PlanetVector place, double turn = 0)
        {
            var up = Unit(_player.Position);
            var ahead = Unit(Subtract(_player.Heading, Scale(up, Dot(_player.Heading, up))));
            var side = new PlanetVector(ahead.Y * up.Z - ahead.Z * up.Y, ahead.Z * up.X - ahead.X * up.Z, ahead.X * up.Y - ahead.Y * up.X);
            var way = Subtract(place, _player.Position);
            var angle = Math.Atan2(Dot(way, side), Dot(way, ahead)) + turn;
            return WalkAsync(Math.Cos(angle), Math.Sin(angle));
        }

        private async Task ReachAsync(PlanetVector place, double near = 0.1)
        {
            // The height does not matter: the player walks on the ground.
            var blocked = 0;
            for (var step = 0; Aside() > near; step++)
            {
                Check(step < 3_000, $"The way to {place} ends at {_player.Position}.");
                var before = _player.Position;
                await WalkToAsync(place).ConfigureAwait(false);
                if (Length(Subtract(_player.Position, before)) >= 0.01)
                    continue;
                // Something is in the way. Go around it, each time further.
                blocked++;
                for (var aside = 0; aside < 15 * blocked; aside++)
                    await WalkToAsync(place, blocked % 2 == 0 ? -1.4 : 1.4).ConfigureAwait(false);
            }

            double Aside()
            {
                var way = Subtract(place, _player.Position);
                var up = Unit(_player.Position);
                return Length(Subtract(way, Scale(up, Dot(way, up))));
            }
        }

        private async Task DescendAsync(int steps)
        {
            for (var step = 0; step < steps; step++)
            {
                await WalkAsync(1, 0).ConfigureAwait(false);
            }
        }

        private async Task<bool> TryClimbAsync()
        {
            game.StartCaveClimb(terrain, _player);
            if (game._caveExitWaypoint < 0)
                return false;
            while (game.NextCaveClimb(_player) is { } way)
            {
                var before = _player.Position;
                await StepAsync(() => terrain.TryPlanCaveClimb(_player, way, out _, CaveQueries), falling: false).ConfigureAwait(false);
                Check(_player.Position != before, $"The climb stopped at {before}.");
            }
            for (var step = 0; step < 90; step++)
                await StandAsync().ConfigureAwait(false);
            return true;
        }

        // ---- Terrain edits

        private async Task<bool> EditAsync(LatticeCoordinate center, VolumeBrushOperation operation)
        {
            if (operation == VolumeBrushOperation.Add && (game.BuriedHold(center) ?? game.FillHold(terrain, center)) is not null)
                return false;
            MinedDeposits deposits = default;
            int points;
            using (var lease = terrain.TryRead() ?? throw new InvalidOperationException("The terrain cannot be read."))
            {
                Check(game.TryCountOpenPoints(lease, center, out var open), "The terrain at an edit is not loaded.");
                points = operation == VolumeBrushOperation.Add ? -open : 27 - open;
                if (game.HasOre && operation == VolumeBrushOperation.Remove)
                    Check(InventoryOrePreview.TryCount(lease, game.Field, center, out deposits), "The deposits at an edit cannot be counted.");
            }
            var before = World.Items;
            // The game asks before it overloads the player. This player goes back to the base instead.
            if (!deposits.IsEmpty && InventoryOperations.Acquire(before, deposits.Amounts).Status != InventoryChangeStatus.Applied)
                return false;
            var begin = await game.BeginAsync(token).ConfigureAwait(false);
            terrain.BeginTick(begin);
            var material = game.cave is null ? (ushort)ReferenceTerrainMaterial.OchreStone : CavePlanet.MiddleRock;
            (var changed, _) = await game.EditWithoutRendererAsync(terrain, begin, _player.Position, center, operation, token,
                heading: _player.Heading, material: material).ConfigureAwait(false);
            await SealOpenTickAsync().ConfigureAwait(false);
            Check(changed, $"An edit at {center} was refused.");
            var after = World.Items;
            var stone = after.Count(InventoryItem.Stone) - before.Count(InventoryItem.Stone);
            Check(after.Count(InventoryItem.Ore) - before.Count(InventoryItem.Ore) == deposits.Ore &&
                after.Count(InventoryItem.Coal) - before.Count(InventoryItem.Coal) == deposits.Coal,
                $"An edit mined {deposits}, but the bag changed differently.");
            // Only a full bag may leave stone behind.
            Check(stone == points || stone >= 0 && stone < points && InventoryOperations.Acquire(after, [new(InventoryItem.Stone, 1)]).Status != InventoryChangeStatus.Applied,
                $"An edit moved {points} points, but {stone} stone.");
            ledger.Ore += deposits.Ore;
            ledger.Coal += deposits.Coal;
            ledger.Stone += stone;
            ledger.Edits++;
            // Not after every edit, because the full build is the start of the next ones.
            if (ledger.Edits % 4 == 0)
                await CompareWithFullBuildAsync().ConfigureAwait(false);
            return true;
        }

        // ---- One cycle in the world with coal

        private async Task MineAsync()
        {
            // From the base, where a player who woke at a bed is not, down to what the scanner finds, and up again.
            await GoToCampAsync().ConfigureAwait(false);
            for (var place = 0; place < 4; place++)
            {
                await DescendAsync(place == 0 ? 600 : 180).ConfigureAwait(false);
                for (var edit = 0; edit < 3; edit++)
                    if (FindDeposit() is { } center)
                    {
                        if (!await EditAsync(center, VolumeBrushOperation.Remove).ConfigureAwait(false))
                            (place, edit) = (4, 3);
                        // Spare stone closes some holes again.
                        if (edit == 1 && World.Items.Count(InventoryItem.Stone) > 90)
                            await EditAsync(center, VolumeBrushOperation.Add).ConfigureAwait(false);
                    }
            }
            if (!await TryClimbAsync().ConfigureAwait(false))
            {
                // Own holes in the floor can lead away from the marked way.
                await GoToCampAsync().ConfigureAwait(false);
                return;
            }
            if (_player.Position.Y < Camp.Y + 2)
                await ReachAsync(Camp with { Y = Camp.Y + 2, Z = _player.Position.Z }).ConfigureAwait(false);
            await ReachAsync(Camp with { Y = Camp.Y + 2 }).ConfigureAwait(false);
            await ReachAsync(Camp).ConfigureAwait(false);
        }

        private LatticeCoordinate? FindDeposit()
        {
            Check(game.ScanTerrain(terrain, _player).StartsWith("Scanner:", StringComparison.Ordinal), "The scanner did not answer.");
            // Only what the player can see and reach from here.
            var wanted = World.Items.Count(InventoryItem.Coal) < World.Items.Count(InventoryItem.Ore) ? CavePlanet.Coal : CavePlanet.Ore;
            LatticeCoordinate? other = null;
            for (game._pitch = -1.4f; game._pitch < 1.5f; game._pitch += 0.2f)
                for (game._yaw = -MathF.PI; game._yaw < MathF.PI; game._yaw += 0.2f)
                {
                    var aim = game.AimTerrainEdit(terrain, _player, VolumeBrushOperation.Remove);
                    if (aim.Status != TerrainEditAimStatus.Target)
                        continue;
                    if (aim.Material == wanted)
                        return aim.Center;
                    if (aim.Material is CavePlanet.Ore or CavePlanet.Coal)
                        other ??= aim.Center;
                }
            return other;
        }

        // ---- The base

        private async Task BuildBaseAsync()
        {
            // Behind the player, so that the way down stays free.
            var (generator, battery) = (await PlaceAsync(ConstructionBlockType.FuelGenerator, -6).ConfigureAwait(false), await PlaceAsync(ConstructionBlockType.Battery, -1).ConfigureAwait(false));
            var (smelter, bench) = (await PlaceAsync(ConstructionBlockType.Smelter, 3).ConfigureAwait(false), await PlaceAsync(ConstructionBlockType.Workbench, -11).ConfigureAwait(false));
            await CableAsync(generator, battery).ConfigureAwait(false);
            await CableAsync(battery, smelter).ConfigureAwait(false);
            await CableAsync(generator, bench).ConfigureAwait(false);
            await InventoryAsync(InventoryAction.PlaceChest, 0, 0, InventoryItem.Chest, 1).ConfigureAwait(false);
            Check(World is { Power: { Devices.Length: 4, Cables.Length: 3 }, Items.Containers.Length: 1 }, "The base is not complete.");
        }

        private async Task UseBaseAsync()
        {
            // What a heated room takes stays in the chests, out of the smelter.
            foreach (var (item, reserve) in RoomNeeds)
                if (Math.Min(World.Items.Count(item), reserve - World.Items.Containers.Sum(owner => owner.Stacks.Where(stack => stack.Item == item).Sum(static stack => stack.Quantity))) is > 0 and var spare)
                    await PutAwayAsync(item, spare).ConfigureAwait(false);
            if (World.Items.Count(InventoryItem.Ore) > 0 && Device(PowerDeviceKind.Smelter).Input < PowerRules.OreCapacity)
                await UseAsync(PowerDeviceKind.Smelter).ConfigureAwait(false);
            if (World.Items.Count(InventoryItem.Coal) > 0 && Device(PowerDeviceKind.FuelGenerator).Input < PowerRules.CoalCapacity)
                await UseAsync(PowerDeviceKind.FuelGenerator).ConfigureAwait(false);
            await StoreAsync().ConfigureAwait(false);
            foreach (var kind in new[] { PowerDeviceKind.Smelter, PowerDeviceKind.Workbench })
                if (Device(kind).Output != 0)
                {
                    await UseAsync(kind, take: true).ConfigureAwait(false);
                    Check(Device(kind).Output == 0, $"The {kind} kept its products.");
                }
            // The standard key does nothing after the change of the keys.
            var before = World;
            await game.HandlePowerAsync(terrain, _player, Press(InputControl.U), token).ConfigureAwait(false);
            Check(ReferenceEquals(before, World) && !game.PanelOpen, "A replaced key still works.");

            await WorkAsync().ConfigureAwait(false);

            // A device that is built, connected and dismantled again gives everything back.
            if (World.Items.Count(InventoryItem.Ore) >= 2)
            {
                before = World;
                var junction = await PlaceAsync(ConstructionBlockType.Junction, 8).ConfigureAwait(false);
                await CableAsync(Device(PowerDeviceKind.Smelter).Id, junction).ConfigureAwait(false);
                await AimAtAsync(junction).ConfigureAwait(false);
                await CommitAsync(new(game._buildSession, ++_input, World, game._published, null, junction, false)).ConfigureAwait(false);
                Check(World.Items.Count(InventoryItem.Ore) == before.Items.Count(InventoryItem.Ore) && World.Power.Devices.Length == 4 && World.Power.Cables.Length == 3,
                    "A dismantled junction did not come back.");
            }
            await StoreAsync().ConfigureAwait(false);
        }

        /// <summary>Puts everything that the next cycle does not need into the chests, and places a new one beside them.</summary>
        private async Task StoreAsync()
        {
            if (World.Items.Count(InventoryItem.Chest) != 0 && World.Items.Containers.Length < (planet is null ? 6 : 16))
                await InventoryAsync(InventoryAction.PlaceChest, 0, 0, InventoryItem.Chest, 1).ConfigureAwait(false);
            foreach (var (item, keep) in new[] { (InventoryItem.Stone, 60), (InventoryItem.Ore, 24), (InventoryItem.Coal, 8), (InventoryItem.Metal, 12) })
                if (World.Items.Count(item) - keep is > 0 and var spare)
                    await PutAwayAsync(item, spare).ConfigureAwait(false);
        }

        /// <summary>Fills the chests in reach, the last one first. When they are full, a new one follows if the player carries one.</summary>
        private async Task PutAwayAsync(InventoryItem item, int quantity)
        {
            while (true)
            {
                foreach (var chest in World.Items.Containers.Where(chest => chest.Kind == InventoryContainerKind.Chest && Reaches(chest)).Reverse().ToArray())
                    for (var part = quantity; part > 0;)
                    {
                        var stack = World.Items.Carried.First(stack => stack.Item == item);
                        part = Math.Min(part, stack.Quantity);
                        var status = InventoryOperations.Transfer(World.Items, 0, chest.Id, stack.Slot, (ushort)part).Status;
                        if (status != InventoryChangeStatus.Applied)
                        {
                            Check(status == InventoryChangeStatus.CapacityExceeded && !HasRoom(chest.Id, item, part), $"A chest refused {part} {item}: {status}.");
                            part /= 2;
                            continue;
                        }
                        await RequestAsync(InventoryAction.Transfer, 0, chest.Id, stack.Slot, part).ConfigureAwait(false);
                        part = quantity -= part;
                    }
                if (quantity == 0 || World.Items.Count(InventoryItem.Chest) == 0)
                    return;
                await InventoryAsync(InventoryAction.PlaceChest, 0, 0, InventoryItem.Chest, 1).ConfigureAwait(false);
            }
        }

        /// <summary>Counts itself whether a chest can take more, so that a wrong refusal is no full chest.</summary>
        private bool HasRoom(ulong chest, InventoryItem item, int quantity)
        {
            Check(InventoryItems.TryGet(item, out var added), "An item is unknown.");
            var (grams, milliliters) = ((long)added.Grams * quantity, (long)added.Milliliters * quantity);
            var free = InventoryState.ChestSlots * added.StackLimit;
            foreach (var stack in World.Items.Containers.First(owner => owner.Id == chest).Stacks)
            {
                Check(InventoryItems.TryGet(stack.Item, out var stored), "An item is unknown.");
                grams += (long)stored.Grams * stack.Quantity;
                milliliters += (long)stored.Milliliters * stack.Quantity;
                free -= stack.Item == item ? stack.Quantity : added.StackLimit;
            }
            return grams <= 80_000 && milliliters <= 120_000 && free >= quantity;
        }

        private async Task WorkAsync()
        {
            await UseAsync(PowerDeviceKind.Workbench).ConfigureAwait(false);
            Check(game._workbench.Device != 0, "The changed key does not open the workbench.");
            var modules = World.Items.HasScannerModule || World.Items.Count(InventoryItem.ScannerModule) != 0;
            if (modules)
            {
                await SelectAsync(WorkbenchRecipe.ScannerModule).ConfigureAwait(false);
                var fitted = World.Items.HasScannerModule;
                await PressAsync(_keys[GameKey.FitModule]).ConfigureAwait(false);
                if (fitted)
                    await PressAsync(_keys[GameKey.FitModule]).ConfigureAwait(false);
                Check(World.Items.HasScannerModule && OreScanner.ReachOf(World.Items) == OreScanner.ModuleReachMeters, $"The scanner module was not fitted: {game.CurrentNotice} {World.Items.Count(InventoryItem.ScannerModule)}");
            }
            var recipe = modules ? WorkbenchRecipe.Chest : WorkbenchRecipe.ScannerModule;
            await SelectAsync(recipe).ConfigureAwait(false);
            Check(WorkbenchRecipes.TryGet(recipe, out var definition), "A recipe is gone.");
            if (definition.Cost.All(cost => World.Items.Count(cost.Item) >= cost.Quantity) && Device(PowerDeviceKind.Workbench).Recipe == WorkbenchRecipe.None)
            {
                var before = World.Items;
                await PressAsync(InputControl.Enter).ConfigureAwait(false);
                Check(Device(PowerDeviceKind.Workbench) is { Input: 1 } ordered && ordered.Recipe == recipe, "An order was refused.");
                await PressAsync(_keys[GameKey.CancelOrder]).ConfigureAwait(false);
                Check(definition.Cost.All(cost => World.Items.Count(cost.Item) == before.Count(cost.Item)), "A canceled order lost material.");
                await PressAsync(InputControl.Enter).ConfigureAwait(false);
            }
            await PressAsync(_keys[GameKey.UseDevice]).ConfigureAwait(false);
            Check(!game.PanelOpen, "The workbench does not close.");

            async Task SelectAsync(WorkbenchRecipe wanted)
            {
                for (var press = 0; game._workbench.Selected != wanted; press++)
                {
                    Check(press < WorkbenchRecipes.All.Length, $"The workbench does not list {wanted}.");
                    await PressAsync(WorkbenchRecipes.All.IndexOf(wanted) < WorkbenchRecipes.All.IndexOf(game._workbench.Selected) ? InputControl.Up : InputControl.Down).ConfigureAwait(false);
                }
            }

            Task PressAsync(InputControl control) => game.HandleWorkbenchAsync(terrain, Press(control), token);
        }

        private PowerDevice Device(PowerDeviceKind kind) => World.Power.Devices.First(device => device.Kind == kind);

        private Task UseAsync(PowerDeviceKind kind, bool take = false) => UseAsync(Device(kind).Id, kind, take);

        private async Task UseAsync(uint id, PowerDeviceKind kind, bool take = false)
        {
            await AimAtAsync(id).ConfigureAwait(false);
            var before = World;
            Check(await game.HandlePowerAsync(terrain, _player, take ? Press(InputControl.LeftShift, _keys[GameKey.UseDevice]) : Press(_keys[GameKey.UseDevice]), token).ConfigureAwait(false) &&
                (!ReferenceEquals(before, World) || game._workbench.Device != 0), $"The {kind} did nothing: {game.CurrentNotice}");
        }

        private async Task<uint> PlaceAsync(ConstructionBlockType type, short aside)
        {
            Check(ConstructionAnchor.TryCreate(_player.Position, out var here), "The base has no grid.");
            await CommitAsync(new(game._buildSession, ++_input, World, game._published,
                new(World.Construction.Anchors is [var first, ..] ? first : here, -10, 4, aside, type, 0), 0, false)).ConfigureAwait(false);
            return World.Construction.Blocks[^1].Id;
        }

        private async Task CommitAsync(BuildCommand command)
        {
            var before = World;
            await game.CommitConstructionAsync(terrain, command, token).ConfigureAwait(false);
            Check(!ReferenceEquals(before, World), $"A change of the base was refused: {game.CurrentNotice}");
        }

        private async Task CableAsync(uint from, uint to)
        {
            game._cableFrom = 0;
            await AimAtAsync(from).ConfigureAwait(false);
            Check(Pick(from) is null && game._cableFrom == from, "The first device of a cable was not marked.");
            await AimAtAsync(to).ConfigureAwait(false);
            await CommitAsync(Pick(to) ?? throw new InvalidOperationException("The second device gives no cable.")).ConfigureAwait(false);

            BuildCommand? Pick(uint id)
            {
                using var lease = terrain.TryRead() ?? throw new InvalidOperationException("The terrain cannot be read.");
                return game.PickCable(World, lease.Info, new(id, default, default), null, ++_input);
            }
        }

        /// <summary>Turns the view to a device. In a narrow room another device can hide it, so the player walks around.</summary>
        private async Task AimAtAsync(uint id)
        {
            for (var way = 0; !TryAim(id); way++)
            {
                Check(way < 8, $"The player at {_player.Position} cannot see device {id}.");
                for (var step = 0; step < 60; step++)
                    await WalkAsync(Math.Cos(way * Math.PI / 4), Math.Sin(way * Math.PI / 4)).ConfigureAwait(false);
            }
        }

        private bool TryAim(uint id)
        {
            for (game._pitch = -1.4f; game._pitch < 0.8f; game._pitch += 0.05f)
                for (game._yaw = -MathF.PI; game._yaw < MathF.PI; game._yaw += 0.05f)
                    if (game.AimPowerDevice(terrain, _player, World)?.Id == id)
                        return true;
            return false;
        }

        /// <summary>One request of the inventory list, with its reach, sight and place checks.</summary>
        private async Task InventoryAsync(InventoryAction action, ulong source, ulong destination, InventoryItem item, int quantity)
        {
            while (quantity > 0)
            {
                var stack = World.Items.Carried.First(stack => stack.Item == item);
                var moved = Math.Min(quantity, stack.Quantity);
                quantity -= moved;
                await RequestAsync(action, source, destination, stack.Slot, moved).ConfigureAwait(false);
            }
        }

        private async Task RequestAsync(InventoryAction action, ulong source = 0, ulong destination = 0, ushort slot = 0, int quantity = 1, bool overload = false)
        {
            await game.BeginAsync(token).ConfigureAwait(false);
            var cut = await game.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false);
            var current = World;
            var plan = game.PlanInventory(terrain, current, new(game._inventorySession, 1, current.Items.Revision, game._published.TerrainRevision,
                action, source, destination, slot, (ushort)quantity, overload), out var failure);
            Check(plan is { Status: InventoryChangeStatus.Applied } && game.CommitInventoryRoot(cut, current,
                current with { Items = plan.State, OreApproval = null }, token), $"{action} was refused: {plan?.Status.ToString() ?? failure}");
        }

        // ---- Death and the way back

        /// <summary>One fall that hurts and one that kills. Everything carried and worn stays in one bundle.</summary>
        private async Task DieAsync()
        {
            var alive = World;
            await StepAsync(StandPlan, impact: 18).ConfigureAwait(false);
            Check(World.Life.State is { IsDead: false, IsHealthy: false } && ReferenceEquals(alive.Items, World.Items), $"A fall at {_player.Position} did not hurt or moved items: {World.Life.State} after {alive.Life.State}, water {(planet is { HasSea: true } ? game.WaterDepth(_player.Position) : 0):F2} m, footing {game._footing}.");
            for (var fall = 0; !World.Life.State.IsDead; fall++)
            {
                Check(fall < 60, $"The player at {_player.Position} survives every fall: {game.DescribeLife()}");
                await StepAsync(StandPlan, impact: 60).ConfigureAwait(false);
            }
            VerifyDeath(alive);

            VolumeMovementDraft? StandPlan() => game.PlanWalkingStep(terrain, _player, 0, 0, out _);
        }

        /// <summary>One bundle holds what the living player had, or the player kept it all because no place was near.</summary>
        private void VerifyDeath(CaveInventory alive, bool keeps = false)
        {
            ledger.Belongings = FeatureSoakLedger.ReadBelongings(alive.Items);
            var bundle = World.Life.FindBundle(World.Items);
            if (keeps)
                Check(bundle is null && FeatureSoakLedger.ReadBelongings(World.Items) == ledger.Belongings, "A death far from any ground took items.");
            else
                Check(World.Items is { Carried.IsEmpty: true, Equipped.IsEmpty: true } && bundle is not null &&
                    World.Items.Containers.Length == alive.Items.Containers.Length + 1, "The death left no single bundle.");
            Check(bundle is null || FeatureSoakLedger.List(bundle.Stacks) == ledger.Belongings.All,
                $"The player had {ledger.Belongings.All}, but the bundle holds {FeatureSoakLedger.List(bundle?.Stacks ?? [])}.");
            ledger.Deaths++;
        }

        /// <summary>Moves the player without a way, like the console does.</summary>
        private Task RelocateAsync(PlanetVector place) => RelocateAsync(ReturnPlaces(place));

        private async Task RelocateAsync(IEnumerable<PlanetVector> places)
        {
            await game.DropWalkTerrainAsync().ConfigureAwait(false);
            await game.OpenMovementAsync(terrain, token).ConfigureAwait(false);
            _player = await game.ReturnForProofAsync(terrain, _player, token, places).ConfigureAwait(false);
            await game.OpenMovementAsync(terrain, token).ConfigureAwait(false);
            // The next window comes from the place of the player, like after a walk.
            await LoadAsync(VolumeWorkClass.Movement, terrain.View.Frame, terrain.View.RendererEpoch, _player.Position).ConfigureAwait(false);
        }

        /// <summary>Back at the bed or at the start of the world, then on foot to the bundle.</summary>
        private async Task ReturnAsync(bool direct = false, bool relocate = true)
        {
            var wakes = ledger.BedWakes;
            await WakeAsync().ConfigureAwait(false);
            // From the start no way leads into a closed room.
            relocate |= ledger.BedWakes == wakes;
            Check(await game.ReviveAsync(terrain, token).ConfigureAwait(false), "The player did not recover.");
            await StandAsync().ConfigureAwait(false);
            if ((direct || planet is { HasSea: true }) && World.Life.FindBundle(World.Items) is null)
            {
                Check(FeatureSoakLedger.ReadBelongings(World.Items) == ledger.Belongings, "The way back took items.");
                return;
            }
            var bundle = World.Life.FindBundle(World.Items) ?? throw new InvalidOperationException("The bundle did not survive the way back.");
            if (direct)
                await FetchAsync(bundle, relocate).ConfigureAwait(false);
            else if (planet is { HasSea: true })
                await DiveToAsync(bundle.Position).ConfigureAwait(false);
            else
            {
                await ReachAsync(bundle.Position, 1.5).ConfigureAwait(false);
                // A hole that could not be filled again can lie there.
                _mouth = null;
                await FetchAsync(bundle, relocate: false).ConfigureAwait(false);
            }

            await CollectAsync(bundle).ConfigureAwait(false);
            Check(World.Life.FindBundle(World.Items) is null && (World.Life.State.IsHealthy || planet is { HasSea: true } && !World.Life.State.IsDead) && game.DescribeBundle(_player) is null, "The bundle did not give everything back.");
            var belongings = FeatureSoakLedger.ReadBelongings(World.Items);
            Check(belongings == ledger.Belongings, $"The player came back with {belongings.All} and wears {belongings.Worn}, but had {ledger.Belongings.All} and wore {ledger.Belongings.Worn}.");
        }

        /// <summary>Takes everything out of a bundle in reach and wears it again.</summary>
        private async Task CollectAsync(InventoryContainer bundle)
        {
            // The backpack comes first, because it makes the room for the rest.
            await TakeAndWearAsync(InventoryItem.Backpack).ConfigureAwait(false);
            await RequestAsync(InventoryAction.MoveAll, bundle.Id, overload: true).ConfigureAwait(false);
            foreach (var stack in bundle.Stacks)
                if (World.Items.Carried.Any(carried => carried.Item == stack.Item) && InventoryOperations.Equip(World.Items, Slot(stack.Item)).Status == InventoryChangeStatus.Applied)
                    await RequestAsync(InventoryAction.Equip, slot: Slot(stack.Item)).ConfigureAwait(false);

            async Task TakeAndWearAsync(InventoryItem item)
            {
                if (bundle.Stacks.FirstOrDefault(stack => stack.Item == item) is not { Quantity: > 0 } stack)
                    return;
                await RequestAsync(InventoryAction.Transfer, bundle.Id, slot: stack.Slot).ConfigureAwait(false);
                await RequestAsync(InventoryAction.Equip, slot: Slot(item)).ConfigureAwait(false);
            }

            ushort Slot(InventoryItem item) => World.Items.Carried.First(stack => stack.Item == item).Slot;
        }

        // ---- One cycle in the world with trees

        private async Task PlaySurfaceCycleAsync()
        {
            var angle = ledger.Flights * 0.9;
            for (var step = 0; step < RoamSteps; step++)
            {
                var before = _player.Position;
                await WalkAsync(Math.Cos(angle), Math.Sin(angle)).ConfigureAwait(false);
                if (game.Props!.FindSolid(terrain, game._published, _player.Position) is not null)
                    ledger.Contacts++;
                angle += Length(Subtract(_player.Position, before)) < 0.01 ? Math.PI / 3 : Math.PI / 600;
            }
            await DigAsync().ConfigureAwait(false);
        }

        /// <summary>Digs beside the player, fills the air above and puts both back.</summary>
        private async Task DigAsync()
        {
            var up = Unit(_player.Position);
            var side = Unit(Subtract(East, Scale(up, Dot(East, up))));
            // Deep enough to hold the stone that fills it again. An open pit would trap the player later.
            var ground = game.Descriptor.SampleAt(Add(_player.Position, Subtract(Scale(side, 5), Scale(up, 2.5)))).Vertex;
            var air = game.Descriptor.SampleAt(Add(_player.Position, Scale(up, 12))).Vertex;
            await EditAsync(ground, VolumeBrushOperation.Remove).ConfigureAwait(false);
            if (await EditAsync(air, VolumeBrushOperation.Add).ConfigureAwait(false))
                await EditAsync(air, VolumeBrushOperation.Remove).ConfigureAwait(false);
            Check(await EditAsync(ground, VolumeBrushOperation.Add).ConfigureAwait(false),
                $"The pit at {ground} stays open with {World.Items.Count(InventoryItem.Stone)} stone.");
        }

        // ---- Waypoints, flight and saves

        private async Task ChangeWaypointsAsync(int number)
        {
            var name = $"Place {number}";
            await game.ChangeWaypointsAsync(terrain, new(WaypointAction.Add, null, name), _player.Position, token).ConfigureAwait(false);
            var added = World.Waypoints;
            Check(added.Items[^1] == new Waypoint(_player.Position, name) && added.Target == added.Items.Length - 1, "A waypoint was not set.");
            if (added.Items.Length > WaypointState.Maximum / 2)
                await game.ChangeWaypointsAsync(terrain, new(WaypointAction.Delete, added.Items[0]), _player.Position, token).ConfigureAwait(false);
        }

        /// <summary>A whole flight with the terrain windows, checks and steps of the game. Only the pictures are missing.</summary>
        private async Task FlyAsync()
        {
            var (center, pad, anchor, digest, blocked) = (default(PlanetVector), default(PlanetVector), default(PlanetVector), "", "");
            for (var tries = 0; await FindPadAsync().ConfigureAwait(false) is var status and not TakeoffStatus.Ready; tries++)
            {
                // On a slope or between trees the game asks the player to go somewhere else.
                Check(tries < 40 && status is (TakeoffStatus.OffGround or TakeoffStatus.InWater or TakeoffStatus.NoClearance or TakeoffStatus.NoLevelGround or TakeoffStatus.CorridorObstructed),
                    $"No takeoff at {_player.Position}: {status} {blocked}.");
                ledger.RefusedTakeoffs++;
                for (var step = 0; step < 90; step++)
                    await WalkAsync(Math.Cos(tries * 0.5), Math.Sin(tries * 0.5)).ConfigureAwait(false);
            }
            var before = World;
            var revision = game._published.TerrainRevision;
            var flight = new ProceduralFlight(game.Descriptor.RadiusMeters, pad, _player.Heading, game.OrbitMeters);
            var far = false;
            while (flight.Phase != ProceduralFlightPhase.Landed)
            {
                var next = flight.Propose();
                if (far && Length(next.Position) <= game.FlightBoundary(next.Position))
                {
                    // The orbit used the renderer in between.
                    await LoadAsync(VolumeWorkClass.Recovery, terrain.View.Frame, terrain.View.RendererEpoch + 1, center, LandingFootprint.SupportCells).ConfigureAwait(false);
                    far = false;
                    Check(game.TryFlightPad(terrain, anchor, out var returned, out var again, out blocked) && again == digest &&
                        Length(Subtract(pad, returned)) <= 0.01, $"The landing pad changed during the flight: {blocked}.");
                }
                if (flight.Phase == ProceduralFlightPhase.FinalApproach)
                    next = game.ResolveTouchdown(terrain, flight.State, next, pad, revision);
                flight.Accept(next);
                far |= Length(next.Position) > game.FlightBoundary(next.Position) && flight.Phase < ProceduralFlightPhase.FinalApproach;
                game.PumpNearFlight(terrain);
            }
            _player = await game.PublishLandingAsync(terrain, _player, new(pad, revision, flight.Tick), token).ConfigureAwait(false);
            Check(ReferenceEquals(before.Items, World.Items) && ReferenceEquals(before.Power, World.Power) && ReferenceEquals(before.Construction, World.Construction) &&
                game._published.TerrainRevision == revision, "The flight changed the world.");
            ledger.Flights++;

            async Task<TakeoffStatus> FindPadAsync()
            {
                if (game.CheckLaunchSurface(terrain, _player.Position) is var surface and not TakeoffStatus.Ready)
                    return surface;
                center = LandingFootprint.CoverageCenter(game.Descriptor, _player.Position);
                await LoadAsync(VolumeWorkClass.Movement, terrain.View.Frame, terrain.View.RendererEpoch, center, LandingFootprint.SupportCells).ConfigureAwait(false);
                var result = TakeoffStatus.NoLevelGround;
                foreach (var candidate in LandingFootprint.Anchors(_player))
                    if (game.TryFlightPad(terrain, anchor = candidate, out pad, out digest, out blocked, out result))
                        break;
                return result;
            }
        }

        private async Task<VolumeCheckpoint> SaveAsync()
        {
            ledger.Saves++;
            if (slot is not null)
            {
                var result = await game.SaveAsync(terrain, token).ConfigureAwait(false);
                Check(result is { Status: VolumeSlotStatus.Committed, Checkpoint: not null }, $"A save failed ({result.Status}).");
                return Same(result.Checkpoint!);
            }
            using var cut = await game.CaptureCheckpointAsync(terrain, token).ConfigureAwait(false) ?? throw new InvalidOperationException("The world cannot be captured.");
            var lease = cut.Terrain!;
            var overlay = new byte[lease.EditOverlayBytes];
            var committed = (VolumeWorldRoot)cut.Publication.Root;
            var state = (CaveInventory)committed.State!;
            var bytes = new byte[VolumeCheckpoint.MaximumGameBytes];
            var length = InventoryCheckpoint.Write(state.Items, state.Construction, state.Landing, committed.Player, lease.Info.TerrainRevision,
                game._environmentTick, state.Craft, [], state.Waypoints, state.Power, state.Life, bytes);
            Check(lease.TryWriteEditOverlay(overlay, out var written) && written == overlay.Length && length > 0, "The world does not fit into a save.");
            var (id, lineage) = (Guid.NewGuid(), Guid.NewGuid());
            var file = VolumeCheckpointCodec.Encode(new(new(id, 0, Guid.NewGuid()), lineage, game.Descriptor, cut.Publication.Stamp.Tick,
                lease.Info.TerrainRevision, overlay, bytes.AsSpan(0, length), 1, committed.Player));
            var read = VolumeCheckpointCodec.Decode(file, id, lineage, game.Descriptor);
            Check(read is { Status: VolumeCheckpointStatus.Valid, Checkpoint: not null }, $"A save cannot be read ({read.Status}).");
            return Same(read.Checkpoint!);

            VolumeCheckpoint Same(VolumeCheckpoint checkpoint)
            {
                Check(InventoryCheckpoint.Read(checkpoint, out _, out _, out _, out _, out _, out _, out _, out _, out var life) == SaveGameValidation.Valid &&
                    checkpoint.Player == _player && life.State with { Steps = 0 } == World.Life.State with { Steps = 0 } &&
                    life.FindBundle(World.Items)?.Id == World.Life.FindBundle(World.Items)?.Id &&
                    life.FindBed(World.Construction)?.Id == World.Life.FindBed(World.Construction)?.Id, "A save is not valid.");
                return checkpoint;
            }
        }

        // ---- Keys

        /// <summary>Other keys than the standard, after one round through the settings text.</summary>
        private static KeyBindings ChangedKeys()
        {
            var changed = KeyBindings.Standard.With(GameKey.UseDevice, InputControl.J).With(GameKey.CancelOrder, InputControl.K).With(GameKey.FitModule, InputControl.L);
            using var text = JsonDocument.Parse(JsonSerializer.Serialize(changed.Write()));
            Check(changed.FindConflict() is null && KeyBindings.TryRead(text.RootElement, out var read) && changed.Equals(read), "Changed keys were not kept.");
            return changed;
        }

        private InputSnapshot Press(params InputControl[] controls) =>
            new(++_input, [.. controls.Select(control => new InputEvent(InputEventKind.Pressed, InputDevice.Keyboard, control, _input, 0, default, 0))], [.. controls], null, false);
    }
}
