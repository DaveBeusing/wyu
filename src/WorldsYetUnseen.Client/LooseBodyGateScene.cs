using System.Numerics;
using Groundwork.Voxels;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

/// <summary><c>Sustained</c> keeps 128 rocks active. <c>Wake</c> edits the mesh region that holds 128 of the 1,024 resting rocks.
/// <c>Coverage</c> moves the terrain window away from 64 resting and 64 falling rocks and back again.
/// <c>Protected</c> times terrain edits and window movements while 128 rocks roll on the reference mesh.
/// <c>Rebase</c> is the sustained load while the rendering origin moves away and back.</summary>
internal enum LooseBodyGateScenario { Sustained, Wake, Coverage, Protected, Rebase }

/// <summary>Opt-in WP18 frame-gate selection. Live physics and recorded playback share one route.</summary>
internal static class LooseBodyGate
{
    internal const int DefaultTicks = 10_000, MaximumTicks = 10_000;
    /// <summary><c>live</c> steps the fleet; <c>playback</c> shows the recording without physics.</summary>
    internal static string? Arm { get; } = Environment.GetEnvironmentVariable("WYU_WP18_GATE");
    internal static bool Enabled => !string.IsNullOrEmpty(Arm);

    internal static (bool Playback, string Recording, LooseBodyGateSchedule Schedule) Read()
    {
        if (Arm is not ("live" or "playback")) throw new ArgumentException("WYU_WP18_GATE must be live or playback.");
        var recording = Environment.GetEnvironmentVariable("WYU_WP18_GATE_RECORDING");
        if (string.IsNullOrEmpty(recording)) throw new ArgumentException("WYU_WP18_GATE_RECORDING must name the recording file.");
        int ticks = DefaultTicks;
        if (Environment.GetEnvironmentVariable("WYU_WP18_GATE_TICKS") is { Length: > 0 } text &&
            (!int.TryParse(text, out ticks) || ticks is < 1 or > MaximumTicks))
            throw new ArgumentException($"WYU_WP18_GATE_TICKS must be from 1 to {MaximumTicks}.");
        var scenario = Environment.GetEnvironmentVariable("WYU_WP18_GATE_SCENARIO") switch
        {
            null or "" or "sustained" => LooseBodyGateScenario.Sustained,
            "wake" => LooseBodyGateScenario.Wake,
            "coverage" => LooseBodyGateScenario.Coverage,
            "protected" => LooseBodyGateScenario.Protected,
            "rebase" => LooseBodyGateScenario.Rebase,
            _ => throw new ArgumentException("WYU_WP18_GATE_SCENARIO must be sustained, wake, coverage, protected or rebase.")
        };
        if (scenario == LooseBodyGateScenario.Protected && !ReferenceMesh)
            throw new ArgumentException("The protected scenario needs WYU_WP18_GATE_TERRAIN=reference.");
        return (Arm == "playback", Path.GetFullPath(recording), new(ticks, scenario, ReferenceMesh));
    }

    /// <summary>Terrain work is timed with the WP11 measurement, which needs its own renderer hook and job policy.</summary>
    internal static bool TimesTerrainWork => Enabled && Environment.GetEnvironmentVariable("WYU_WP18_GATE_SCENARIO") == "protected";

    /// <summary>The reference collision mesh replaces the level-of-detail map of the game's terrain and adds a wall.</summary>
    internal static bool ReferenceMesh => Environment.GetEnvironmentVariable("WYU_WP18_GATE_TERRAIN") switch
    {
        null or "" or "game" => false,
        "reference" => true,
        _ => throw new ArgumentException("WYU_WP18_GATE_TERRAIN must be game or reference.")
    };
}

/// <summary>Fixed frame schedule shared by both arms. Every period first replaces its respawned bodies in two unmeasured frames.
/// Sustained: frictionless active bodies drift downhill and return to their start. Wake: every cycle starts with one terrain edit
/// and lasts until the woken bodies sleep again; waking lets them creep, so one unmeasured cycle puts them back. Coverage: the
/// terrain window moves away while the respawned bodies still fall, and returns after every covered sleeper was rechecked.
/// On the reference mesh the sustained bodies instead start beside the seam or the wall and roll towards it. Protected: the same
/// rolling bodies, with one edit, a window movement and its return, and the opposite edit in each period. The changes wake
/// sleepers that find no free active place, so the period ends with unmeasured frames without rolling bodies in which every
/// sleeper is rechecked. Rebase: the sustained schedule with four moves of the rendering origin in each period, so its
/// rocks must move exactly as without them.</summary>
internal readonly record struct LooseBodyGateSchedule(int Ticks, LooseBodyGateScenario Scenario = LooseBodyGateScenario.Sustained, bool ReferenceMesh = false)
{
    internal const int RespawnFrames = 240, RespawnGap = 2, WakeFrames = 40, WakeCycles = 8;
    internal const int CoverageLost = 12, CoverageRestored = 540, CoverageFrames = 900;
    internal const int ProtectedFrames = 600, ProtectedWorkGap = 48;
    internal const int RebaseFrames = 60, RebasePhase = 30;
    internal const double RebaseMeters = 24;
    internal const int WakeTicks = LooseBodyFleet.MaximumActive / LooseBodyFleet.WakeRechecksPerTick;
    /// <summary>Sleepers at places that no edit or window movement can take away.</summary>
    internal const int SafeSleepers = LooseBodyFleet.MaximumSleeping - LooseBodyFleet.MaximumActive;
    internal bool Wake => Scenario == LooseBodyGateScenario.Wake;
    internal bool Coverage => Scenario == LooseBodyGateScenario.Coverage;
    internal bool Protected => Scenario == LooseBodyGateScenario.Protected;
    /// <summary>1,024 sleepers and 128 bodies that never sleep.</summary>
    internal bool Rolls => Scenario is LooseBodyGateScenario.Sustained or LooseBodyGateScenario.Protected or LooseBodyGateScenario.Rebase;
    internal bool Rebase => Scenario == LooseBodyGateScenario.Rebase;
    internal int Period => Scenario switch
    {
        LooseBodyGateScenario.Wake => WakeCycles * WakeFrames,
        LooseBodyGateScenario.Coverage => CoverageFrames,
        LooseBodyGateScenario.Protected => ProtectedFrames,
        _ => RespawnFrames
    };
    internal int WarmupFrames => Scenario switch
    {
        LooseBodyGateScenario.Sustained or LooseBodyGateScenario.Rebase => 256,
        // One period per admission cohort.
        LooseBodyGateScenario.Protected => 2 * Period,
        _ => Period
    };
    internal int Frames
    {
        get
        {
            int frame = 0;
            for (int measured = 0; measured < Ticks; frame++)
                if (Measured(frame)) measured++;
            return frame;
        }
    }
    /// <summary>Bodies that are removed and added again at the start of every period. They occupy the last slots.</summary>
    internal int RespawnedBodies => Coverage ? LooseBodyFleet.MaximumActive / 2 : LooseBodyFleet.MaximumActive;
    internal int KeptBodies => (Rolls ? LooseBodyFleet.Capacity : LooseBodyFleet.MaximumSleeping) - RespawnedBodies;
    internal bool EditsTerrain(int frame) => Wake && frame % WakeFrames == 0 && frame % Period != 0 ||
        Protected && frame % Period is ProtectedWorkGap or 4 * ProtectedWorkGap;
    /// <summary>Every second period of the protected scenario starts each terrain change with one refused admission.</summary>
    internal bool RetriesAdmission(int frame) => Protected && frame / Period % 2 == 1;
    /// <summary>Counts the edits before this one, so removal and refill always alternate.</summary>
    internal int EditIndex(int frame) => Protected
        ? frame / Period * 2 + (frame % Period == ProtectedWorkGap ? 0 : 1)
        : frame / (WakeCycles * WakeFrames) * (WakeCycles - 1) + frame % (WakeCycles * WakeFrames) / WakeFrames - 1;
    internal bool MovesWindow(int frame) => Coverage && frame % Period is CoverageLost or CoverageRestored ||
        Protected && frame % Period is 2 * ProtectedWorkGap or 3 * ProtectedWorkGap;
    internal bool WindowAway(int frame) => Coverage && frame % Period is >= CoverageLost and < CoverageRestored ||
        Protected && frame % Period is >= 2 * ProtectedWorkGap and < 3 * ProtectedWorkGap;
    internal bool MovesOrigin(int frame) => Rebase && frame % RebaseFrames == RebasePhase;
    internal bool OriginAway(int frame) => Rebase && frame % (2 * RebaseFrames) is >= RebasePhase and < RebaseFrames + RebasePhase;
    internal bool Removes(int frame) => frame % Period == (Protected ? RespawnFrames : 0);
    internal bool Adds(int frame) => frame % Period == 1;
    internal bool Measured(int frame) => frame >= WarmupFrames && frame % Period >= (Wake ? WakeFrames : RespawnGap) &&
        (!Protected || frame % Period < RespawnFrames);
    internal int BodiesAfter(int frame) => KeptBodies +
        ((Protected ? frame % Period is >= 1 and < RespawnFrames : !Removes(frame)) ? RespawnedBodies : 0);

    /// <summary>Every frame must recheck exactly the expected sleepers; a woken rock must sleep again before the next change.</summary>
    internal bool Accepts(int frame, in LooseBodyFleetStatistics statistics)
    {
        if (statistics.Bodies != BodiesAfter(frame)) return false;
        int phase = frame % Period;
        // The ground does not change, so no sleeper may be rechecked. The original contact path may hold rocks; the script judges that.
        if (Scenario == LooseBodyGateScenario.Sustained)
            return statistics is { Sleeping: LooseBodyFleet.MaximumSleeping, WakeDebt: 0, WakeRechecks: 0 };
        // The ground does not change, so a moved origin may not wake or hold any rock.
        if (Rebase)
            return statistics is { Sleeping: LooseBodyFleet.MaximumSleeping, WakeDebt: 0, WakeRechecks: 0, HeldBodies: 0 };
        if (Protected)
            return phase switch
            {
                // Woken sleepers wait, because the rolling bodies occupy every active place.
                >= 1 and < RespawnFrames => statistics.Sleeping == LooseBodyFleet.MaximumSleeping &&
                    statistics.Active == LooseBodyFleet.MaximumActive && statistics.WakeRechecks == 0 &&
                    // The first edit reaches only the sleepers in its mesh region. A moved window reaches all of them.
                    (phase >= ProtectedWorkGap || statistics.WakeDebt == 0) &&
                    (phase < 2 * ProtectedWorkGap || statistics.WakeDebt == LooseBodyFleet.MaximumSleeping),
                ProtectedFrames - 1 => statistics is { WakeDebt: 0, HeldBodies: 0, Active: 0 },
                _ => statistics.HeldBodies == 0
            };
        if (Coverage)
        {
            // Uncovered bodies stay held: the falling ones as active bodies, the sleeping ones as wake debt.
            int blocked = LooseBodyFleet.MaximumActive - RespawnedBodies;
            return phase switch
            {
                < CoverageLost => statistics is { WakeDebt: 0, HeldBodies: 0 },
                < CoverageRestored - 1 => statistics.HeldBodies >= RespawnedBodies && statistics.HeldBodies <= RespawnedBodies + blocked && statistics.WakeDebt >= blocked,
                CoverageRestored - 1 => statistics.HeldBodies == RespawnedBodies + blocked && statistics.WakeDebt == blocked && statistics.Active == RespawnedBodies,
                CoverageFrames - 1 => statistics is { WakeDebt: 0, HeldBodies: 0, Active: 0 },
                _ => statistics.HeldBodies == 0
            };
        }
        int tick = phase % WakeFrames;
        bool waking = phase >= WakeFrames && tick < WakeTicks;
        int woken = waking ? (tick + 1) * LooseBodyFleet.WakeRechecksPerTick : LooseBodyFleet.MaximumActive;
        return statistics.WakeRechecks == (waking ? LooseBodyFleet.WakeRechecksPerTick : 0) &&
            statistics.WakeDebt == LooseBodyFleet.MaximumActive - woken &&
            (!waking || statistics.Active == woken) &&
            (tick != WakeFrames - 1 || statistics.Active == 0);
    }
}

/// <summary>Builds and maintains 1,024 physically settled sleepers on published terrain, with 128 spinning active bodies
/// or with 128 of the sleepers in one mesh region that edits change or that loses its coverage.</summary>
internal sealed class LooseBodyGateScene(LooseBodyFleet fleet, VolumeStreamingCoordinator terrain, PlanetVector center, PlanetVector right, PlanetVector forward,
    double spacing, int columns, LooseBodyGateSchedule schedule)
{
    // A woken rock must sleep again within one cycle, so slow settlers are not accepted in the edited region.
    private const int SettleTicks = 300, WakeableSettleTicks = 60, MaximumRounds = 64;
    private const double Radius = 0.18, SettledDrop = 0.3, ProbeReach = 12, LevelReach = 0.3;
    // Sleepers this close to the edited region could be woken by its two-cell halo.
    private const double RegionGap = 4, EditClearance = 6, AwayRise = 26, PathClearance = 24;
    // Ground resistance only holds a rolling rock below about 3 degrees; steeper ground keeps it creeping.
    private static readonly double LevelCosine = Math.Cos(2 * Math.PI / 180);
    private readonly PlanetVector _up = Unit(center);
    private readonly List<PlanetVector> _level = [], _wakeable = [], _settled = [];
    private readonly List<(PlanetVector Position, PlanetVector Velocity)> _paths = [];
    private PlanetVector _foot;
    private LatticeCoordinate _editCenter;
    private ushort _editMaterial;
    private readonly LooseBodySnapshot[] _lost = new LooseBodySnapshot[LooseBodyFleet.MaximumActive];
    /// <summary>Center of a terrain window that covers the safe sleepers but not the others.</summary>
    internal PlanetVector AwayCenter { get; private set; }
    internal PlanetVector HomeCenter => _foot;
    private readonly PlanetVector _homeOrigin = terrain.View.Frame.Origin;
    /// <summary>The next rendering origin: 24 m to the side of the first one, or that one again.</summary>
    internal PlanetLocalFrame Origin(int frame) => terrain.View.Frame.TryRebase(
        schedule.OriginAway(frame) ? Add3(_homeOrigin, right, LooseBodyGateSchedule.RebaseMeters) : _homeOrigin, out var next)
        ? next : throw new InvalidOperationException($"The rendering origin did not move at frame {frame}.");
    internal LooseBodySnapshot[] Snapshots { get; } = new LooseBodySnapshot[LooseBodyFleet.Capacity];
    internal int Count { get; private set; }
    internal int LevelPlaces => _level.Count;
    internal int WakeablePlaces => _wakeable.Count;

    /// <summary>Searches the 40 m square in front of the player for ground that can hold a sleeping rock.
    /// The other scenarios need level ground in two mesh regions and search a wider square.</summary>
    internal static LooseBodyGateScene ForPlayer(LooseBodyFleet fleet, VolumeStreamingCoordinator terrain, PlanetVector foot, PlanetVector heading,
        LooseBodyGateSchedule schedule)
    {
        var up = Unit(foot);
        var forward = Unit(Subtract(heading, Scale(up, Dot(heading, up))));
        return new(fleet, terrain, FlightVector.Add(foot, Scale(forward, schedule.Coverage ? 48 : 21.5)), Unit(CraftPose.Cross(up, forward)), forward,
            spacing: schedule.Scenario switch { LooseBodyGateScenario.Wake => 0.8, LooseBodyGateScenario.Coverage => 1.2, _ => schedule.ReferenceMesh ? 0.8 : 0.25 },
            columns: schedule is { Rolls: true, ReferenceMesh: false } ? 160 : 80, schedule) { _foot = foot };
    }

    /// <summary>Drops batches onto level ground and keeps only bodies that really come to rest. Once level places run out,
    /// proven resting places are reused with a small offset; the rocks of this gate do not collide with each other.</summary>
    internal async ValueTask SettleAsync(Func<ValueTask<bool>> step)
    {
        if (schedule.Rolls)
            await SettleGroupAsync(_level, 0, LooseBodyFleet.MaximumSleeping, schedule.Protected ? WakeableSettleTicks : SettleTicks, step).ConfigureAwait(false);
        else
        {
            // Moving the window changes every mesh region, so then the safe sleepers wake as well.
            await SettleGroupAsync(_level, 0, LooseBodyGateSchedule.SafeSleepers, schedule.Coverage ? WakeableSettleTicks : SettleTicks, step).ConfigureAwait(false);
            await SettleGroupAsync(_wakeable, LooseBodyGateSchedule.SafeSleepers, LooseBodyFleet.MaximumSleeping, WakeableSettleTicks, step).ConfigureAwait(false);
        }
        Refresh();
        // Lowest free slots are assigned first, so the sleepers form one fixed prefix of every later snapshot.
        if (Count != LooseBodyFleet.MaximumSleeping || Snapshots[Count - 1].Id.Slot != Count - 1 || fleet.Statistics.WakeDebt != 0)
            throw new InvalidOperationException("Loose-body gate sleepers are not a stable prefix.");
    }

    private async ValueTask SettleGroupAsync(List<PlanetVector> places, int first, int total, int settleTicks, Func<ValueTask<bool>> step)
    {
        int candidate = 0;
        for (int round = 0; fleet.Statistics.Sleeping < total; round++)
        {
            if (round == MaximumRounds) throw new InvalidOperationException("Loose-body gate sleepers did not settle.");
            int missing = Math.Min(LooseBodyFleet.MaximumActive, total - fleet.Statistics.Sleeping);
            // Places are proven only after a round, so a batch never mixes first use and reuse.
            if (candidate < places.Count) missing = Math.Min(missing, places.Count - candidate);
            for (int i = 0; i < missing; i++, candidate++)
                Add(DropPosition(places, candidate), default, new(Radius, 1, 0));
            int ticks = 0;
            do await RequireStepAsync(step).ConfigureAwait(false);
            while (fleet.Statistics.Active != 0 && ++ticks < settleTicks);
            Refresh();
            _settled.Clear();
            for (int i = first; i < Count; i++)
            {
                if (Snapshots[i].State.Sleeping) _settled.Add(Snapshots[i].State.Position);
                else if (!fleet.TryQueueRemove(Snapshots[i].Id)) throw new InvalidOperationException("Unsettled gate body could not be removed.");
            }
            if (fleet.Statistics.Active != 0) await RequireStepAsync(step).ConfigureAwait(false);
        }
    }

    /// <summary>Alternates removal and refill of the same small brush. The ground below every rock stays unchanged,
    /// so woken rocks recheck real new geometry and come to rest again.</summary>
    internal (LatticeCoordinate Center, VolumeBrushOperation Operation, ushort Material) Edit(int frame) =>
        schedule.EditIndex(frame) % 2 == 0
            ? (_editCenter, VolumeBrushOperation.Remove, (ushort)0)
            : (_editCenter, VolumeBrushOperation.Add, _editMaterial);

    internal void Queue(int frame)
    {
        if (schedule.Removes(frame))
        {
            for (int i = schedule.KeptBodies; i < Count; i++)
                if (!fleet.TryQueueRemove(Snapshots[i].Id)) throw new InvalidOperationException("Respawned gate body could not be removed.");
        }
        else if (schedule.Adds(frame))
        {
            for (int i = 0; i < schedule.RespawnedBodies; i++)
            {
                if (_paths.Count != 0) Add(_paths[i].Position, _up, new(Radius, 0, 0), _paths[i].Velocity);
                else if (schedule.Rolls)
                    Add(Add3(_settled[i * _settled.Count / LooseBodyFleet.MaximumActive], _up, SettledDrop), _up, new(Radius, 0, 0));
                else if (schedule.Wake) Add(_settled[i], default, new(Radius, 1, 0));
                else Add(Add3(_settled[schedule.KeptBodies - LooseBodyGateSchedule.SafeSleepers + i], _up, SettledDrop), default, new(Radius, 1, 0));
            }
        }
    }

    /// <summary>Checks one committed frame. Without coverage every affected body must keep its exact state and say why.</summary>
    internal void Require(int frame)
    {
        if (!schedule.Accepts(frame, fleet.Statistics)) throw new InvalidOperationException($"Gate population at frame {frame}: {fleet.Statistics}");
        if (!schedule.Coverage) return;
        int phase = frame % schedule.Period;
        var affected = Snapshots.AsSpan(LooseBodyGateSchedule.SafeSleepers, Count - LooseBodyGateSchedule.SafeSleepers);
        if (phase == LooseBodyGateSchedule.CoverageLost - 1) affected.CopyTo(_lost);
        if (!schedule.WindowAway(frame)) return;
        for (int i = 0; i < affected.Length; i++)
        {
            ref readonly var body = ref affected[i];
            // A sleeper reports its reason once it was tried; a full active set can delay that by a few ticks.
            bool reason = body.LastStatus == VolumeQueryStatus.CoverageUnavailable ||
                body.WakePending && phase < LooseBodyGateSchedule.CoverageRestored - 1;
            if (body.Id != _lost[i].Id || body.State != _lost[i].State || body.WakePending != body.State.Sleeping || !reason)
                throw new InvalidOperationException($"An uncovered rock was not held at frame {frame}: {body}");
        }
        foreach (ref readonly var body in Snapshots.AsSpan(0, LooseBodyGateSchedule.SafeSleepers))
            if (body.LastStatus is not (VolumeQueryStatus.Clear or VolumeQueryStatus.Contact))
                throw new InvalidOperationException($"A covered rock was held at frame {frame}: {body}");
    }

    internal void Refresh()
    {
        if (!fleet.CopySnapshot(fleet.Publication, Snapshots, out int count))
            throw new InvalidOperationException("No committed loose-body publication is available.");
        Count = count;
    }

    /// <summary>Selects the resting places and the edit from published terrain only, so both arms agree without physics.</summary>
    internal void FindPlaces()
    {
        using var lease = terrain.TryRead() ?? throw new InvalidOperationException("Loose-body gate terrain is not published.");
        bool sustained = schedule.Rolls;
        int limit = sustained && !schedule.ReferenceMesh ? LooseBodyFleet.MaximumSleeping : columns * columns;
        var levels = new List<double>();
        var levelCells = LevelCells(lease);
        for (int i = 0; i < columns * columns && _level.Count < limit; i++)
        {
            double x = (i % columns - (columns - 1) / 2d) * spacing, y = (i / columns - (columns - 1) / 2d) * spacing;
            var place = Offset(center, x, y, 0);
            if (!levelCells.Contains(((long)Math.Floor(place.X), (long)Math.Floor(place.Z))) || !TryFindGround(lease, x, y, out var hit)) continue;
            var up = Unit(hit.Position);
            double cosine = Dot(hit.Normal, up);
            // Beside the seam and on the wall a level triangle can end within a few centimeters of a steeper one.
            if (schedule.ReferenceMesh)
                for (int side = 0; side < 4 && cosine >= LevelCosine; side++)
                    cosine = Math.Min(cosine, TryFindGround(lease, x + (side < 2 ? side * 2 - 1 : 0) * LevelReach, y + (side < 2 ? 0 : side * 2 - 5) * LevelReach, out var near)
                        ? Dot(near.Normal, up) : -1);
            if (cosine < LevelCosine) continue;
            _level.Add(Add3(hit.Position, up, Radius + 0.02));
            levels.Add(cosine);
        }
        if (_level.Count == 0) throw new InvalidOperationException("The gate terrain has no level place for a sleeping rock.");
        if (sustained && !schedule.ReferenceMesh) return;
        // Rocks still creep on most of these places. The flattest ones hold them, and are reused for the rest.
        var flattest = _level.Zip(levels).OrderByDescending(place => place.Second).Select(place => place.First).ToArray();
        _level.Clear();
        _level.AddRange(flattest);
        if (!sustained)
        {
            SplitByMeshRegion(lease);
            return;
        }
        if (_level.Count > LooseBodyFleet.MaximumActive) _level.RemoveRange(LooseBodyFleet.MaximumActive, _level.Count - LooseBodyFleet.MaximumActive);
        FindReferencePaths(lease);
        if (!schedule.Protected) return;
        // The same movement as in the WP11 measurement: upwards by almost one brick, so the ground stays covered.
        AwayCenter = Add3(_foot, _up, AwayRise);
        ChooseProtectedEdit(lease);
    }

    /// <summary>Starts 48 rocks on each side of the seam and rolls them across it, and rolls 32 into the wall.</summary>
    private void FindReferencePaths(VolumeStreamingLease lease)
    {
        Span<VolumeRayHit> hits = stackalloc VolumeRayHit[8];
        foreach (var (x, z, eastward, southward) in LooseBodyReferenceMesh.Paths())
        {
            var place = new PlanetVector(x, center.Y, z);
            var ray = lease.Raycast(Add3(place, _up, ProbeReach), Add3(place, _up, -ProbeReach), hits);
            if (ray.Status != VolumeQueryStatus.Contact) throw new InvalidOperationException("A reference path has no ground.");
            _paths.Add((Add3(hits[0].Position, _up, Radius + 0.05), new(eastward, 0, -southward)));
        }
        if (_paths.Count != LooseBodyFleet.MaximumActive) throw new InvalidOperationException("The reference mesh needs a path for every active rock.");
    }

    /// <summary>The region with the second most level places is edited or loses its coverage. An edit wakes every sleeper
    /// at its changed mesh region, so all other sleepers keep a clear distance from it.</summary>
    private void SplitByMeshRegion(VolumeStreamingLease lease)
    {
        var minimum = lease.Info.Minimum;
        // The seams between levels of detail move with the window as well.
        if (schedule.Coverage) _level.RemoveAll(place => Depth(place, minimum) < RegionGap);
        var regions = _level.GroupBy(place => Region(place, minimum)).OrderByDescending(region => region.Count()).ToArray();
        // Moving the window changes the level of detail near the player, and the ground with it. Rocks there would settle
        // at new heights, so the coverage scenario stays in regions that keep their level of detail.
        // Of the two best ones, the region next to the player stays covered.
        // The reference mesh never changes its level of detail, so it chooses among all regions below.
        if (schedule.Coverage && !schedule.ReferenceMesh)
        {
            var player = Region(_foot, minimum);
            regions = [.. regions.Where(region => region.Key != player).Take(2).OrderBy(region => Math.Abs(region.Key.X - player.X) +
                Math.Abs(region.Key.Y - player.Y) + Math.Abs(region.Key.Z - player.Z))];
        }
        if (schedule.ReferenceMesh) regions = LooseBodyReferenceMesh.OrderRegions(regions, region => region.Key, schedule.Coverage ? Region(_foot, minimum) : null);
        if (regions.Length < 2) throw new InvalidOperationException("The gate terrain needs level places in two mesh regions.");
        var affected = regions[1].Key;
        // The reference mesh has fewer level places, and every wake lets a rock creep on. From the four flattest ones no rock
        // reaches steeper ground within the longest run.
        _wakeable.AddRange(regions[1].Take(schedule.ReferenceMesh ? LooseBodyFleet.MaximumActive / 32 : LooseBodyFleet.MaximumActive));
        _level.RemoveAll(place => Distance(place, affected, minimum) < RegionGap);
        if (schedule.Coverage) ChooseAwayWindow(regions[0].Key, affected, minimum);
        if (_level.Count == 0) throw new InvalidOperationException("The gate terrain has no level place away from the affected region.");
        if (_level.Count > LooseBodyFleet.MaximumActive) _level.RemoveRange(LooseBodyFleet.MaximumActive, _level.Count - LooseBodyFleet.MaximumActive);
        if (schedule.Wake) ChooseEdit(lease, affected, minimum);
    }

    /// <summary>Moves the window by one mesh region towards the safe sleepers, so the player's own ground stays covered.</summary>
    private void ChooseAwayWindow(LatticeBrick safe, LatticeBrick affected, LatticeBrick minimum)
    {
        var step = new LatticeBrick(safe.X - affected.X, safe.Y - affected.Y, safe.Z - affected.Z);
        var player = Region(_foot, minimum);
        if (Math.Abs(step.X) + Math.Abs(step.Y) + Math.Abs(step.Z) != 1 || Side(player) != Side(safe))
            throw new InvalidOperationException("The gate terrain has no neighbouring mesh region that can lose its coverage.");
        _level.RemoveAll(place => Region(place, minimum) != safe);
        const double Meters = 2 * PlanetDescriptor.BrickEdge;
        AwayCenter = FlightVector.Add(_foot, new(step.X * Meters, step.Y * Meters, step.Z * Meters));
        long Side(LatticeBrick region) => region.X * step.X + region.Y * step.Y + region.Z * step.Z;
    }

    /// <summary>Edits refine their bricks, so the edit stays in the detailed half and out of reach of the rolling rocks.</summary>
    private void ChooseProtectedEdit(VolumeStreamingLease lease)
    {
        var minimum = lease.Info.Minimum;
        var player = Region(_foot, minimum);
        for (int z = 0; z < 2; z++)
            if (TryChooseEdit(lease, new(0, player.Y, z), minimum)) return;
        throw new InvalidOperationException("The reference mesh has no place for an edit away from the rocks.");
    }

    private void ChooseEdit(VolumeStreamingLease lease, LatticeBrick edited, LatticeBrick minimum)
    {
        if (!TryChooseEdit(lease, edited, minimum))
            throw new InvalidOperationException("The gate terrain has no place for an edit away from the sleeping rocks.");
    }

    private bool TryChooseEdit(VolumeStreamingLease lease, LatticeBrick edited, LatticeBrick minimum)
    {
        const int Reach = 7;
        const double Step = 8;
        for (int i = 0; i < (2 * Reach + 1) * (2 * Reach + 1); i++)
        {
            if (!TryFindGround(lease, (i % (2 * Reach + 1) - Reach) * Step, (i / (2 * Reach + 1) - Reach) * Step, out var hit)) continue;
            var ground = new LatticeCoordinate((long)Math.Round(hit.Position.X), (long)Math.Round(hit.Position.Y), (long)Math.Round(hit.Position.Z));
            var brush = new VolumeBrushIntent(1, 1, 1, new(ground.X - 1, ground.Y - 1, ground.Z - 1), new(ground.X + 1, ground.Y + 1, ground.Z + 1),
                VolumeBrushOperation.Remove);
            if (!VolumeStreamingCoordinator.TryGetEditDependencies(brush, out var bricks) ||
                Region(bricks.Minimum, minimum) != edited || Region(bricks.Maximum, minimum) != edited) continue;
            if (_wakeable.Any(place => Length(Subtract(place, hit.Position)) < EditClearance)) continue;
            if (schedule.Protected && (_level.Any(place => Length(Subtract(place, hit.Position)) < EditClearance) ||
                _paths.Any(path => Length(Subtract(path.Position, hit.Position)) < PathClearance))) continue;
            (_editCenter, _editMaterial) = (ground, hit.Material);
            return true;
        }
        return false;
    }

    // A collision mesh covers 2 x 2 x 2 bricks, counted from the published window's lowest brick.
    private static LatticeBrick Region(LatticeBrick brick, LatticeBrick minimum) =>
        new((brick.X - minimum.X) >> 1, (brick.Y - minimum.Y) >> 1, (brick.Z - minimum.Z) >> 1);
    private static LatticeBrick Region(PlanetVector place, LatticeBrick minimum) =>
        Region(new LatticeBrick(Brick(place.X), Brick(place.Y), Brick(place.Z)), minimum);
    private static long Brick(double value) => (long)Math.Floor(value / PlanetDescriptor.BrickEdge);
    /// <summary>Largest axis distance from a region's box; zero inside.</summary>
    private static double Distance(PlanetVector place, LatticeBrick region, LatticeBrick minimum)
    {
        return Math.Max(Axis(place.X, region.X, minimum.X), Math.Max(Axis(place.Y, region.Y, minimum.Y), Axis(place.Z, region.Z, minimum.Z)));
        static double Axis(double value, long region, long minimum)
        {
            double low = (minimum + 2 * region) * (double)PlanetDescriptor.BrickEdge, high = low + 2 * PlanetDescriptor.BrickEdge;
            return Math.Max(0, Math.Max(low - value, value - high));
        }
    }
    /// <summary>Smallest axis distance to a face of the containing region.</summary>
    private static double Depth(PlanetVector place, LatticeBrick minimum)
    {
        return Math.Min(Axis(place.X, minimum.X), Math.Min(Axis(place.Y, minimum.Y), Axis(place.Z, minimum.Z)));
        static double Axis(double value, long minimum)
        {
            const double Size = 2 * PlanetDescriptor.BrickEdge;
            double offset = value - minimum * (double)PlanetDescriptor.BrickEdge;
            offset -= Math.Floor(offset / Size) * Size;
            return Math.Min(offset, Size - offset);
        }
    }
    /// <summary>Square meters around the pole axis that a level triangle can reach. A ray tests the whole mesh, so other places are skipped.</summary>
    private static HashSet<(long X, long Z)> LevelCells(VolumeStreamingLease lease)
    {
        const double Slack = 0.25, CosineSlack = 0.001;
        var cells = new HashSet<(long, long)>();
        foreach (var mesh in lease.Meshes)
        foreach (ref readonly var triangle in mesh.Triangles)
        {
            var (a, b, c) = (triangle.A.Position, triangle.B.Position, triangle.C.Position);
            var face = Vector3.Cross(b - a, c - a);
            var up = Unit(new PlanetVector(mesh.Origin.X + a.X, mesh.Origin.Y + a.Y, mesh.Origin.Z + a.Z));
            if ((face.X * up.X + face.Y * up.Y + face.Z * up.Z) / face.Length() < LevelCosine - CosineSlack) continue;
            Vector3 low = Vector3.Min(a, Vector3.Min(b, c)), high = Vector3.Max(a, Vector3.Max(b, c));
            for (long x = Cell(low.X, mesh.Origin.X, -Slack); x <= Cell(high.X, mesh.Origin.X, Slack); x++)
            for (long z = Cell(low.Z, mesh.Origin.Z, -Slack); z <= Cell(high.Z, mesh.Origin.Z, Slack); z++) cells.Add((x, z));
        }
        return cells;
        static long Cell(double value, long origin, double slack) => origin + (long)Math.Floor(value + slack);
    }
    private bool TryFindGround(VolumeStreamingLease lease, double x, double y, out VolumeRayHit hit)
    {
        Span<VolumeRayHit> hits = stackalloc VolumeRayHit[8];
        var place = Offset(center, x, y, 0);
        var ray = lease.Raycast(Add3(place, _up, ProbeReach), Add3(place, _up, -ProbeReach), hits);
        bool found = ray.Status == VolumeQueryStatus.Contact && ray.Count > 0;
        hit = found ? hits[0] : default;
        return found;
    }

    private PlanetVector DropPosition(List<PlanetVector> places, int candidate)
    {
        if (candidate < places.Count) return places[candidate];
        if (_settled.Count == 0) throw new InvalidOperationException("No gate body came to rest on this terrain.");
        int reuse = candidate - places.Count;
        // A fixed 5 x 5 offset pattern keeps reused places distinct without leaving the proven patch.
        return Offset(_settled[reuse % _settled.Count], (reuse % 5 - 2) * 0.03, (reuse / 5 % 5 - 2) * 0.03, SettledDrop);
    }
    private PlanetVector Offset(PlanetVector origin, double x, double y, double z) =>
        Add3(Add3(Add3(origin, right, x), forward, y), _up, z);
    private static PlanetVector Add3(PlanetVector origin, PlanetVector axis, double distance) => FlightVector.Add(origin, Scale(axis, distance));
    private void Add(PlanetVector position, PlanetVector spin, LooseSphereSettings settings, PlanetVector velocity = default)
    {
        if (!fleet.TryQueueAdd(new(position, Quaternion.Identity, velocity, spin), settings, out _))
            throw new InvalidOperationException("Loose-body gate population was refused.");
    }
    private static async ValueTask RequireStepAsync(Func<ValueTask<bool>> step)
    {
        if (!await step().ConfigureAwait(false)) throw new InvalidOperationException("Loose-body gate step was not committed.");
    }
}
