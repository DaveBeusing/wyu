using Groundwork.Core;
using Groundwork.Persistence;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using WorldsYetUnseen.Interface;
using static WorldsYetUnseen.Client.LocalEditReusePreviewProof;

namespace WorldsYetUnseen.Client;

internal static partial class GameHost
{
    /// <summary>Reads the display state in real published worlds, without a renderer.</summary>
    internal static void VerifyHud()
    {
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        foreach (var caves in new[] { false, true })
            Console.WriteLine($"PASS: {RunEditProofWorld(world => VolumeExploration.VerifyHudAsync(world, caves, cancel.Token),
                initialState: static id => new CaveInventory(id, InventoryState.Starter))}");
    }
}

internal sealed partial class VolumeExploration
{
    internal static async Task<string> VerifyHudAsync(WorldSafetyPorts world, bool caves, CancellationToken token)
    {
        var planet = new ReferencePlanet(new Guid("87ac32eb-b206-4aa9-8a58-c066e950e678"), 42);
        using var exploration = new VolumeExploration(world, caves ? null : planet, null!, null, null, null, null, freeTestWorld: true)
        {
            UnsavedCave = caves ? new(new Guid("0d6fd1b4-7a55-4a5e-9f0c-3c1f3a0f5a11"), CavePlanet.Seed, true) : null
        };
        using var terrain = exploration.CreateTerrain(restore: false);
        var place = caves ? new PlanetVector(4094, 33, 34) : planet.FindSpawnCandidates().First();
        await exploration.PublishScanTerrainAsync(terrain, place, token).ConfigureAwait(false);
        exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
        var result = await exploration.ProveHudAsync(terrain, new(place, East, default), token).ConfigureAwait(false);
        terrain.Stop();
        return result;
    }

    private async Task<string> ProveHudAsync(VolumeStreamingCoordinator terrain, PlanetWalkState state, CancellationToken token)
    {
        var start = ReadHud(terrain, state, null);
        Check(start.World == PlanetName && start.Hold is null && start.Vitals.Health == new HudVital(100, HudLevel.Normal) &&
            start.Tool == new HudTool(HudToolKind.Dig, 3, cave is null ? "basalt" : null) && start.Load is { Weight: > 0, Level: HudLevel.Normal } &&
            start.Notices.Count == 0, $"The first state is wrong: {start}");
        if (cave is not null)
            Check(start.Guide is { Kind: HudGuideKind.CaveExit, Actions.Count: 3 } && start.Target is { Actions.Count: 3 } &&
                HudText.Sidebar(start)!.StartsWith($"{PlanetName} | Ore 0 | Stone 0\n", StringComparison.Ordinal), $"The cave shows: {HudText.Sidebar(start)}");

        // The state does not depend on a notice, but the text shows the notice first.
        Notice("Scan held while you climb. Press F at the surface.", HudTopic.Scan, HudSeverity.Warning);
        var warned = ReadHud(terrain, state, null);
        Check(warned.Notices is { Count: 1 } && warned.Latest is { Step: "Press F at the surface." } && warned.Target == start.Target &&
            HudText.Sidebar(warned)!.StartsWith("Scan held while you climb. Press F at the surface.", StringComparison.Ordinal), "The notice is not shown.");
        _notices.Clear();

        var held = ReadHud(terrain, state, VolumeQueryStatus.Contact);
        Check(held.Hold == new HudHold(HudHoldKind.Terrain, "Movement held", "Contact") && held.Target is not { Kind: HudTargetKind.Ground },
            "A held step is not shown.");
        ShowHold(new(HudHoldKind.Loading, "Loading planet terrain", "\nname"));
        Check(_hudText == "Loading planet terrain\n\nname", "The loading text is mixed with others.");

        // Between two looks at the terrain, which the engine bounds to five in a second, a frame costs no memory.
        ShowHud(ReadHud(terrain, state, null));
        _nextPowerHint = _nextGroundAim = _nextMouthCheck = long.MaxValue;
        ShowHud(ReadHud(terrain, state, null));
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        for (var frame = 0; frame < 2_000; frame++)
            ShowHud(ReadHud(terrain, state, null));
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Check(allocated < 2_000, $"2000 unchanged frames allocated {allocated} bytes.");
        _nextPowerHint = _nextGroundAim = _nextMouthCheck = 0;

        // An overload holds the player and hides the target.
        var heavy = InventoryState.Empty;
        for (var ore = 1; !heavy.Load.MovementHeld; ore++)
            heavy = InventoryState.Empty with { Carried = [.. Enumerable.Range(0, ore).Select(static slot => new InventoryStack((ushort)slot, InventoryItem.Ore, 1))] };
        Check(await PublishInventoryAsync(ReadInventory()!, heavy with { Revision = ReadInventory()!.Items.Revision + 1 }, token).ConfigureAwait(false), "The fixture cannot carry ore.");
        var heavyHud = ReadHud(terrain, state, null);
        Check(heavyHud is { Hold.Kind: HudHoldKind.Overload, Load.Level: HudLevel.Danger, Target: null } &&
            HudText.Sidebar(heavyHud)!.StartsWith($"Movement held by carried load\n{Keys.Name(GameKey.Inventory)} inventory", StringComparison.Ordinal),
            $"The overload shows: {HudText.Sidebar(heavyHud)}");

        foreach (var outcome in Enum.GetValues<TerrainPublicationOutcome>())
            Check(EditSeverity(outcome) == HudSeverity.Hint == (outcome == TerrainPublicationOutcome.Presented), $"{outcome} has the wrong severity.");
        foreach (var status in Enum.GetValues<VolumeSlotStatus>())
            Check(SaveSeverity(new(new(status), false)) != HudSeverity.Hint, $"The unconfirmed save {status} looks like a success.");
        Check(SaveSeverity(new(new(VolumeSlotStatus.Busy), false, TerrainClosed: true)) == HudSeverity.Error &&
            SaveSeverity(new(new(VolumeSlotStatus.StorageError), false)) == HudSeverity.Error, "A failed save is not an error.");
        return $"{PlanetName}: the display state names target, hold, load and notices; 2000 unchanged frames allocate {allocated} bytes.";
    }
}
