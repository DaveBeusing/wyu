using Groundwork.Core;
using Groundwork.Persistence;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using static WorldsYetUnseen.Client.FlightVector;
using static WorldsYetUnseen.Client.LocalEditReusePreviewProof;

namespace WorldsYetUnseen.Client;

internal static partial class GameHost
{
    /// <summary>Scans real published caves before and after mining and filling, without a renderer.</summary>
    internal static void VerifyOreScanner()
    {
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        VolumeExploration.VerifyScanTexts();
        foreach (var profile in new (bool Connected, bool Coal)[] { (false, false), (true, false), (true, true) })
            Console.WriteLine($"PASS: {RunEditProofWorld(world => VolumeExploration.VerifyOreScannerAsync(world, profile.Connected, profile.Coal, cancel.Token))}");
        Console.WriteLine($"PASS: {RunEditProofWorld(world => VolumeExploration.VerifyReferenceScanAsync(world, cancel.Token))}");
        var (mining, saved, middle) = RunEditProofWorld(world => VolumeExploration.VerifySummitSeaMiningAsync(world, cancel.Token));
        Console.WriteLine($"PASS: {mining}");
        Console.WriteLine($"PASS: {RunEditProofWorld(world => VolumeExploration.VerifyMinedSummitSeaAsync(world, saved, middle, cancel.Token), saved.Tick)}");
    }
}

internal sealed partial class VolumeExploration
{
    internal static void VerifyScanTexts()
    {
        var foot = new PlanetVector(4000, 0, 0);
        PlanetVector Look() => new(0, 1, 0);
        var refusals = new[] { VolumeQueryStatus.CoverageUnavailable, VolumeQueryStatus.BudgetExceeded, VolumeQueryStatus.Invalid,
            VolumeQueryStatus.InitialOverlap }.Select(static status => RefusedScanNotice(status, "F")).ToArray();
        Check(refusals.Distinct().Count() == refusals.Length && refusals.All(text => !text.Contains("no rock", StringComparison.Ordinal)),
            "A refused scan hides its reason.");
        Check(DescribeScan(5, default, null, foot, Look) == "Scanner: no ore within 5 m", "An empty scan has the wrong text.");
        Check(DescribeScan(5, new(1, new(3997, 0, 0)), null, foot, Look) == "Scanner: Ember ore 3.0 m\nDirectly below\n1 ore cell within 5 m",
            "Ore below the feet has the wrong text.");
        var side = DescribeScan(5, new(7, new(3998, 0, -3)), null, foot, Look);
        Check(side == "Scanner: Ember ore 3.6 m\nBearing -90° left · 2.0 m below\n7 ore cells within 5 m" ||
            side == "Scanner: Ember ore 3.6 m\nBearing +90° right · 2.0 m below\n7 ore cells within 5 m", $"Ore at the side has the wrong text: {side}");
        Check(DescribeScan(5, new(2, new(4000, 4, 0)), null, foot, Look) == "Scanner: Ember ore 4.0 m\nBearing 0° ahead · level with you\n2 ore cells within 5 m",
            "Ore ahead has the wrong text.");
        const string coalBelow = "Coal 3.0 m\nDirectly below\n1 coal cell within 5 m";
        var below = new OreScan(1, new(3997, 0, 0));
        Check(DescribeScan(10, default, default(OreScan), foot, Look) == "Scanner: no ore or coal within 10 m" &&
            DescribeScan(5, default, below, foot, Look) == $"Scanner: {coalBelow}" &&
            DescribeScan(5, below, below, foot, Look) == $"Scanner: Ember ore 3.0 m\nDirectly below\n1 ore cell within 5 m\n{coalBelow}",
            "A scan of a world with coal has the wrong text.");
    }

    /// <summary>Follows the scanner of a new Summit Sea game to its nearest deposit and digs until nothing is left.</summary>
    internal static async Task<(string Result, VolumeCheckpoint Saved, PlanetVector Middle)> VerifySummitSeaMiningAsync(WorldSafetyPorts world, CancellationToken token)
    {
        var planet = new ReferencePlanet(new Guid("87ac32eb-b206-4aa9-8a58-c066e950e678"), 42, ReferenceWorld.SummitSea);
        using var exploration = new VolumeExploration(world, planet, null!, null, null, null, null, freeTestWorld: true);
        using var terrain = exploration.CreateTerrain(restore: false);
        var start = planet.PredictSpawn()!.Value;
        var deposit = new PlanetDeposit[1];
        Check(planet.FindDeposits(start, ReferencePlanet.DepositReachMeters, deposit) == 1, "The start has no deposit nearby.");
        var radius = planet.Descriptor.RadiusMeters;
        var axis = new PlanetVector(deposit[0].X, deposit[0].Y, deposit[0].Z);
        var foot = Scale(axis, radius + planet.GroundHeight(Scale(axis, radius)) + .3);
        var state = new PlanetWalkState(foot, East, default);
        var begin = await exploration.PublishScanTerrainAsync(terrain, foot, token).ConfigureAwait(false);
        var isOre = deposit[0].Material == CavePlanet.Ore;
        var name = isOre ? "Ember ore" : "Coal";

        PlanetVector? Find(PlanetVector from)
        {
            using var lease = terrain.TryRead() ?? throw new InvalidOperationException("Deposit read refused.");
            Check(InventoryOrePreview.TryFindDeposits(lease, planet, from, out var ore, out var coal), "The deposits were not read.");
            return isOre ? ore : coal;
        }

        int Held() => exploration.ReadInventory()!.Items.Count(isOre ? InventoryItem.Ore : InventoryItem.Coal);

        var middle = Find(foot) ?? throw new InvalidOperationException("The scanner does not know the deposit below the player.");
        Check(Find(start) == middle && Length(Subtract(middle, foot)) < 12, "The scanner points elsewhere.");
        var text = exploration.ScanTerrain(terrain, state);
        Check(text.StartsWith("Scanner: ", StringComparison.Ordinal) && text.Contains(name, StringComparison.Ordinal) &&
            !text.Contains("no ore.", StringComparison.Ordinal), $"The scan above a deposit says: {text}");

        // Every natural cell of the deposit, and holes of the module on a grid that covers them.
        var center = planet.Descriptor.SampleAt(middle).Vertex;
        var cells = new List<LatticeCoordinate>();
        for (var x = -12; x <= 12; x++)
        for (var y = -12; y <= 12; y++)
        for (var z = -12; z <= 12; z++)
            if (new LatticeCoordinate(center.X + x, center.Y + y, center.Z + z) is var cell && planet.Field.SampleMaterial(cell) == deposit[0].Material)
                cells.Add(cell);
        const int half = TerrainDigging.ModuleHalfWidth;
        var (holes, mined, pointed) = (0, 0, 0);
        var spent = new List<double>();
        // Holes overlap by one point, because a cell goes only with all eight of its corners.
        foreach (var hole in cells.GroupBy(cell => (X: Slot(cell.X, center.X), Y: Slot(cell.Y, center.Y), Z: Slot(cell.Z, center.Z))).Select(group => group.Key).Order())
        {
            // The load of a real player would end long before. This one stores everything after each hole.
            var full = exploration.ReadInventory()!;
            var cut = await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false);
            Check(exploration.CommitInventoryRoot(cut, full, full with { Items = InventoryState.Starter with { Revision = full.Items.Revision + 1 } }, token),
                "The inventory was not emptied.");
            begin = await exploration.BeginAsync(token).ConfigureAwait(false);
            terrain.BeginTick(begin);
            var before = Held();
            (var changed, begin) = await exploration.EditWithoutRendererAsync(terrain, begin, foot,
                new(center.X + 2 * half * hole.X, center.Y + 2 * half * hole.Y, center.Z + 2 * half * hole.Z), VolumeBrushOperation.Remove, token, halfWidth: half).ConfigureAwait(false);
            Check(changed, "A hole in a deposit was refused.");
            mined += Held() - before;
            holes++;
            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            pointed += Find(foot) == middle ? 1 : 0;
            spent.Add(System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        }
        Check(mined == cells.Count && mined >= 30, $"{mined} of {cells.Count} cells reached the inventory.");
        Check(pointed == holes - 1 && Find(foot) != middle && Find(start) != middle, $"The scanner left the deposit after {pointed} of {holes} holes.");
        // The bytes of a save without its files.
        var (slot, lineage) = (Guid.NewGuid(), Guid.NewGuid());
        var bytes = VolumeCheckpointCodec.Encode(new(new(slot, 0, Guid.NewGuid()), lineage, planet.Descriptor, 1000,
            exploration._published.TerrainRevision, ReadOverlay(terrain), []));
        var read = VolumeCheckpointCodec.Decode(bytes, slot, lineage, planet.Descriptor);
        Check(read is { Status: VolumeCheckpointStatus.Valid, Checkpoint: not null }, $"A world with a mined deposit is not saved ({read.Status}).");
        exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
        terrain.Stop();
        return (FormattableString.Invariant($"{planet.Name}: {holes} holes mined all {mined} cells of a deposit of {name} {deposit[0].DepthCells:0.0} m deep. The scanner pointed there until the last one, in at most {spent.Max():0.0} ms."), read.Checkpoint!, middle);

        static long Slot(long cell, long center) => (long)Math.Floor((cell - center + half) / (2d * half));
    }

    /// <summary>A continued world knows what was mined and gives nothing twice.</summary>
    internal static async Task<string> VerifyMinedSummitSeaAsync(WorldSafetyPorts world, VolumeCheckpoint saved, PlanetVector middle, CancellationToken token)
    {
        var planet = new ReferencePlanet(saved.Planet.WorldId, saved.Planet.Seed, ReferenceWorld.SummitSea);
        using var exploration = new VolumeExploration(world, planet, null!, null, null, null, null, freeTestWorld: true);
        exploration._tick = saved.Tick;
        using var terrain = exploration.CreateTerrain(saved);
        var foot = Scale(Unit(middle), planet.Descriptor.RadiusMeters + planet.GroundHeight(middle) + .3);
        var begin = await exploration.PublishScanTerrainAsync(terrain, foot, token, saved.TerrainRevision).ConfigureAwait(false);
        Check(ReadOverlay(terrain).AsSpan().SequenceEqual(saved.Overlay), "Continue changed the mined ground.");
        using (var lease = terrain.TryRead() ?? throw new InvalidOperationException("Deposit read refused."))
            Check(InventoryOrePreview.TryFindDeposits(lease, planet, foot, out var ore, out var coal) && ore != middle && coal != middle,
                "The scanner points to a deposit that was mined before the save.");
        var before = exploration.ReadInventory()!.Items;
        var center = planet.Descriptor.SampleAt(middle).Vertex;
        foreach (var operation in new[] { VolumeBrushOperation.Add, VolumeBrushOperation.Remove })
        {
            (var changed, begin) = await exploration.EditWithoutRendererAsync(terrain, begin, foot, center, operation, token).ConfigureAwait(false);
            Check(changed, "The mined place was not edited.");
        }
        var after = exploration.ReadInventory()!.Items;
        Check(after.OreCount == before.OreCount && after.Count(InventoryItem.Coal) == before.Count(InventoryItem.Coal), "A mined deposit gave something again.");
        exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
        terrain.Stop();
        return FormattableString.Invariant($"{planet.Name}: a save of {saved.Overlay.Length} bytes of mined ground is read again. The scanner passes the empty place, and filling and digging there gives nothing.");
    }

    private static byte[] ReadOverlay(VolumeStreamingCoordinator terrain)
    {
        using var lease = terrain.TryRead() ?? throw new InvalidOperationException("Overlay read refused.");
        var bytes = new byte[lease.EditOverlayBytes];
        Check(lease.TryWriteEditOverlay(bytes, out var written) && written == bytes.Length, "Overlay capture failed.");
        return bytes;
    }

    internal static async Task<string> VerifyOreScannerAsync(WorldSafetyPorts world, bool connected, bool coal, CancellationToken token)
    {
        using var exploration = new VolumeExploration(world, null, null!, null, null, null, null, freeTestWorld: true)
        {
            UnsavedCave = new(new Guid("0d6fd1b4-7a55-4a5e-9f0c-3c1f3a0f5a11"), CavePlanet.Seed, connected, coal)
        };
        using var terrain = exploration.CreateTerrain(restore: false);
        var result = await exploration.ScanMineAndFillAsync(terrain, token).ConfigureAwait(false);
        terrain.Stop();
        Check(exploration.ScanTerrain(terrain, new(new(4094, 33, 34), CavePlanet.Heading, default)) == TerrainClosedNotice,
            "A scan of closed terrain does not say so.");
        return result;
    }

    internal static async Task<string> VerifyReferenceScanAsync(WorldSafetyPorts world, CancellationToken token)
    {
        var planet = new ReferencePlanet(new Guid("87ac32eb-b206-4aa9-8a58-c066e950e678"), 42);
        using var exploration = new VolumeExploration(world, planet, null!, null, null, null, null, freeTestWorld: true);
        using var terrain = exploration.CreateTerrain(restore: false);
        var state = new PlanetWalkState(planet.FindSpawnCandidates().First(), East, default);
        Check(exploration.ScanTerrain(terrain, state) == exploration.ScanHeldNotice, "A scan without terrain does not hold.");
        await exploration.PublishScanTerrainAsync(terrain, state.Position, token).ConfigureAwait(false);
        exploration._pitch = -1.2f;
        var below = exploration.ScanTerrain(terrain, state);
        exploration._pitch = 1.2f;
        var above = exploration.ScanTerrain(terrain, state);
        Check(below.StartsWith("Scanner: basalt\n", StringComparison.Ordinal) || below.StartsWith("Scanner: ochre stone\n", StringComparison.Ordinal),
            $"The ground was not identified: {below}");
        Check(above.StartsWith("Scanner: no rock", StringComparison.Ordinal) && above.Contains("no ore", StringComparison.Ordinal),
            $"The sky was identified: {above}");
        exploration.Finish(await exploration.SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
        terrain.Stop();
        return $"{ReferencePlanet.DisplayName} scan names the ground and says that this world has no ore.";
    }

    private async Task<string> ScanMineAndFillAsync(VolumeStreamingCoordinator terrain, CancellationToken token)
    {
        // Both places are open cave with the deposit in reach. The coal seam is nearer to the cave mouth.
        var state = new PlanetWalkState(cave!.HasCoal ? new(4126, 25, 27) : new(4094, 33, 34), CavePlanet.Heading, default);
        var deposit = cave.HasCoal ? CavePlanet.Coal : CavePlanet.Ore;
        var name = cave.HasCoal ? "coal" : "ore";
        Check(ScanTerrain(terrain, state) == ScanHeldNotice, "A scan without terrain reports a result.");
        var begin = await PublishScanTerrainAsync(terrain, state.Position, token).ConfigureAwait(false);

        var root = _ports.Committed.Read().Root;
        var before = Scan(state.Position);
        Check(before == Expected(state.Position) && before is { Cells: > 0, Nearest: not null }, $"The scan differs from the natural cave: {before}.");
        var wide = Scan(state.Position, OreScanner.ModuleReachMeters);
        Check(wide == Expected(state.Position, OreScanner.ModuleReachMeters) && wide.Cells > before.Cells && wide.Nearest == before.Nearest,
            $"The scanner module differs from the natural cave: {wide}.");
        var times = $"{Measure(OreScanner.ReachMeters)} ms, with the module {Measure(OreScanner.ModuleReachMeters)} ms";
        Check(ScanTerrain(terrain, state).Contains(cave.HasCoal ? "Coal " : "Scanner: Ember ore ", StringComparison.Ordinal) &&
            ReferenceEquals(root, _ports.Committed.Read().Root), "A scan failed or changed the world.");
        using (var lease = terrain.TryRead() ?? throw new InvalidOperationException("Scan fixture read refused."))
            Check(!InventoryOrePreview.TryScan(lease, cave!.Field, state.Position with { Y = state.Position.Y + 400 }, OreScanner.ReachMeters, out _, out _),
                "Terrain that is not loaded was scanned.");

        var ore = before.Nearest!.Value;
        var center = Descriptor.SampleAt(new(ore.X - .5, ore.Y - .5, ore.Z - .5)).Vertex;
        // Through the player's open cave down to its floor, so that the edit fixture keeps a collision witness.
        var (rayStart, rayEnd) = (state.Position with { X = state.Position.X + 1 }, state.Position with { X = state.Position.X - 60 });
        (_, begin) = await ExecuteLocalEditCpuStep(terrain, reuse: true, begin, state.Position, center,
            VolumeBrushOperation.Remove, false, rayStart, rayEnd, token).ConfigureAwait(false);
        var mined = Scan(state.Position);
        Check(mined.Cells < before.Cells && mined.Nearest != before.Nearest, $"Mined ore is still shown: {before} became {mined}.");
        (_, begin) = await ExecuteLocalEditCpuStep(terrain, reuse: true, begin, state.Position, center,
            VolumeBrushOperation.Add, false, rayStart, rayEnd, token).ConfigureAwait(false);
        var filled = Scan(state.Position);
        // The brush replaces the material of every cell it touches, so ore beside the hole is gone as well. Mining agrees.
        Check(filled.Cells <= mined.Cells && filled.Nearest is { } left && !Touched(left), $"Filled terrain counts as ore: {mined} became {filled}.");
        using (var lease = terrain.TryRead() ?? throw new InvalidOperationException("Scan fixture read refused."))
            Check(InventoryOrePreview.TryCount(lease, cave!.Field, center, out var deposits) && deposits.IsEmpty, "Filled terrain can be mined for ore.");
        var large = await MineLargeAsync().ConfigureAwait(false);
        Finish(await SealAsync(BarrierKind.CommitResults, token).ConfigureAwait(false));
        return $"{PlanetName} scan finds {before.Cells} {name} cells, {mined.Cells} after mining the nearest and {filled.Cells} after filling the hole. Median/max time: {times}. A large hole mined the {large} cells of its preview.";

        // The preview of a dig module names exactly what its hole mines.
        async Task<int> MineLargeAsync()
        {
            foreach (var side in new[] { 6, -6, 9, -9 })
            {
                var middle = center with { Z = center.Z + side };
                MinedDeposits count;
                using (var lease = terrain.TryRead() ?? throw new InvalidOperationException("Scan fixture read refused."))
                    Check(InventoryOrePreview.TryCount(lease, cave!.Field, middle, out count, TerrainDigging.ModuleHalfWidth), "A large hole has no preview.");
                var held = ReadInventory()!.Items;
                if (count.IsEmpty || InventoryOperations.Acquire(held, count.Amounts).Status != InventoryChangeStatus.Applied)
                    continue;
                (var changed, begin) = await EditWithoutRendererAsync(terrain, begin, state.Position, middle, VolumeBrushOperation.Remove, token,
                    halfWidth: TerrainDigging.ModuleHalfWidth).ConfigureAwait(false);
                var mine = ReadInventory()!.Items;
                Check(changed && mine.OreCount - held.OreCount == count.Ore && mine.Count(InventoryItem.Coal) - held.Count(InventoryItem.Coal) == count.Coal,
                    $"A large hole mined other cells than its preview {count}.");
                return count.Ore + count.Coal;
            }
            throw new InvalidOperationException("The fixture has no place for a large hole.");
        }

        bool Touched(PlanetVector middle) => Math.Abs(middle.X - center.X) < 2 && Math.Abs(middle.Y - center.Y) < 2 && Math.Abs(middle.Z - center.Z) < 2;

        string Measure(double reach)
        {
            var samples = new double[21];
            for (var i = 0; i < samples.Length; i++)
            {
                var started = System.Diagnostics.Stopwatch.GetTimestamp();
                Scan(state.Position, reach);
                samples[i] = System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            }
            Array.Sort(samples);
            return FormattableString.Invariant($"{samples[10]:0.0}/{samples[^1]:0.0}");
        }

        OreScan Scan(PlanetVector foot, double reach = OreScanner.ReachMeters)
        {
            using var lease = terrain.TryRead() ?? throw new InvalidOperationException("Scan read refused.");
            Check(InventoryOrePreview.TryScan(lease, cave!.Field, foot, reach, out var ore, out var coal), "A loaded place was not scanned.");
            return deposit == CavePlanet.Coal ? coal : ore;
        }

        OreScan Expected(PlanetVector foot, double reach = OreScanner.ReachMeters)
        {
            var found = new OreScan[1];
            OreScanner.Scan(Descriptor, foot, reach, cell =>
            {
                var rock = false;
                for (var corner = 0; corner < 8; corner++)
                    rock |= Field.SampleDensity(new(cell.X + (corner & 1), cell.Y + (corner >> 1 & 1), cell.Z + (corner >> 2))) < 0;
                return rock && Field.SampleMaterial(cell) == deposit ? 0 : -1;
            }, found);
            return found[0];
        }
    }

    private async Task<BarrierStamp> PublishScanTerrainAsync(VolumeStreamingCoordinator terrain, PlanetVector position, CancellationToken token,
        ulong revision = 1, int supportCells = 8)
    {
        var selection = SelectTerrain(position, East, supportCells: supportCells);
        Check(terrain.View.Frame.TryRebase(position, out var frame), "Scan fixture frame refused.");
        var view = terrain.ChangeView(frame, 1);
        Check(terrain.ConfirmMask(view), "Scan fixture mask refused.");
        Check(terrain.TryStage(VolumeWorkClass.Movement, selection, _published.TerrainRevision, revision, MeshBytes, Charge(selection), Field, out var staged) ==
            VolumeAdmission.Accepted && staged is not null, "Scan fixture terrain refused.");
        using var work = staged!;
        Check(await ExecuteTerrainAsync(work, token).ConfigureAwait(false), "Scan fixture terrain failed.");
        return await PublishLocalEditCpuWork(terrain, work, view, token).ConfigureAwait(false);
    }
}
