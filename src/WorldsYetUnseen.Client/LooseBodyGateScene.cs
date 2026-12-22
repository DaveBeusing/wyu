using System.Numerics;
using Groundwork.Voxels;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

/// <summary><c>Sustained</c> keeps 128 rocks active. <c>Wake</c> edits the mesh region that holds 128 of the 1,024 resting rocks.</summary>
internal enum LooseBodyGateScenario { Sustained, Wake }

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
            _ => throw new ArgumentException("WYU_WP18_GATE_SCENARIO must be sustained or wake.")
        };
        return (Arm == "playback", Path.GetFullPath(recording), new(ticks, scenario));
    }
}

/// <summary>Fixed frame schedule shared by both arms. In the sustained scenario frictionless active bodies drift downhill,
/// so they are replaced at a fixed cadence; the two frames without the full population are never measured. In the wake
/// scenario every cycle starts with one terrain edit and lasts until the woken bodies sleep again. Each wake lets them creep
/// a little downhill, so an unmeasured cycle without an edit first puts them back on their proven places.</summary>
internal readonly record struct LooseBodyGateSchedule(int Ticks, LooseBodyGateScenario Scenario = LooseBodyGateScenario.Sustained)
{
    internal const int RespawnFrames = 240, RespawnGap = 2, WakeFrames = 40, WakeCycles = 8;
    internal const int WakeTicks = LooseBodyFleet.MaximumActive / LooseBodyFleet.WakeRechecksPerTick;
    internal bool Wake => Scenario == LooseBodyGateScenario.Wake;
    private const int WakePeriod = WakeCycles * WakeFrames;
    // The wake warm-up is one whole period.
    internal int WarmupFrames => Wake ? WakePeriod : 256;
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
    /// <summary>Leading bodies that never move. The bodies after them are active or can be woken.</summary>
    internal int StillBodies => Wake ? LooseBodyFleet.MaximumSleeping - LooseBodyFleet.MaximumActive : LooseBodyFleet.MaximumSleeping;
    internal bool EditsTerrain(int frame) => Wake && frame % WakeFrames == 0 && frame % WakePeriod != 0;
    /// <summary>Counts the edits before this one, so removal and refill always alternate.</summary>
    internal static int EditIndex(int frame) => frame / WakePeriod * (WakeCycles - 1) + frame % WakePeriod / WakeFrames - 1;
    private int MovingPeriod => Wake ? WakePeriod : RespawnFrames;
    internal bool RemovesMoving(int frame) => frame % MovingPeriod == 0;
    internal bool AddsMoving(int frame) => frame % MovingPeriod == 1;
    internal bool Measured(int frame) => frame >= WarmupFrames && frame % MovingPeriod >= (Wake ? WakeFrames : RespawnGap);
    internal int MovingBodiesAfter(int frame) => RemovesMoving(frame) ? 0 : LooseBodyFleet.MaximumActive;

    /// <summary>Every frame must recheck exactly the expected sleepers; a woken rock must sleep again before the next edit.</summary>
    internal bool Accepts(int frame, in LooseBodyFleetStatistics statistics)
    {
        if (statistics.Bodies != StillBodies + MovingBodiesAfter(frame)) return false;
        if (!Wake) return statistics.Active == MovingBodiesAfter(frame);
        int phase = frame % WakeFrames;
        bool restored = frame % WakePeriod < WakeFrames, waking = !restored && phase < WakeTicks;
        int woken = waking ? (phase + 1) * LooseBodyFleet.WakeRechecksPerTick : LooseBodyFleet.MaximumActive;
        return statistics.WakeRechecks == (waking ? LooseBodyFleet.WakeRechecksPerTick : 0) &&
            statistics.WakeDebt == LooseBodyFleet.MaximumActive - woken &&
            (!waking || statistics.Active == woken) &&
            (phase != WakeFrames - 1 || statistics.Active == 0);
    }
}

/// <summary>Builds and maintains 1,024 physically settled sleepers on published terrain, with 128 spinning active bodies
/// or with 128 sleepers inside the one mesh region that the edits change.</summary>
internal sealed class LooseBodyGateScene(LooseBodyFleet fleet, VolumeStreamingCoordinator terrain, PlanetVector center, PlanetVector right, PlanetVector forward,
    double spacing, int columns, LooseBodyGateSchedule schedule)
{
    // A woken rock must sleep again within one cycle, so slow settlers are not accepted in the edited region.
    private const int SettleTicks = 300, WakeableSettleTicks = 60, MaximumRounds = 64;
    private const double Radius = 0.18, SettledDrop = 0.3, ProbeReach = 12;
    // Sleepers this close to the edited region could be woken by its two-cell halo.
    private const double RegionGap = 4, EditClearance = 6;
    // Ground resistance only holds a rolling rock below about 3 degrees; steeper ground keeps it creeping.
    private static readonly double LevelCosine = Math.Cos(2 * Math.PI / 180);
    private readonly PlanetVector _up = Unit(center);
    private readonly List<PlanetVector> _level = [], _wakeable = [], _settled = [];
    private LatticeCoordinate _editCenter;
    private ushort _editMaterial;
    internal LooseBodySnapshot[] Snapshots { get; } = new LooseBodySnapshot[LooseBodyFleet.Capacity];
    internal int Count { get; private set; }
    internal int LevelPlaces => _level.Count;
    internal int WakeablePlaces => _wakeable.Count;

    /// <summary>Searches the 40 m square in front of the player for ground that can hold a sleeping rock.
    /// The wake scenario needs level ground in two mesh regions and searches 64 m around the same center.</summary>
    internal static LooseBodyGateScene ForPlayer(LooseBodyFleet fleet, VolumeStreamingCoordinator terrain, PlanetVector foot, PlanetVector heading,
        LooseBodyGateSchedule schedule)
    {
        var up = Unit(foot);
        var forward = Unit(Subtract(heading, Scale(up, Dot(heading, up))));
        return new(fleet, terrain, FlightVector.Add(foot, Scale(forward, 21.5)), Unit(CraftPose.Cross(up, forward)), forward,
            spacing: schedule.Wake ? 0.8 : 0.25, columns: schedule.Wake ? 80 : 160, schedule);
    }

    /// <summary>Drops batches onto level ground and keeps only bodies that really come to rest. Once level places run out,
    /// proven resting places are reused with a small offset; loose bodies do not collide with each other.</summary>
    internal async ValueTask SettleAsync(Func<ValueTask<bool>> step)
    {
        await SettleGroupAsync(_level, 0, schedule.StillBodies, SettleTicks, step).ConfigureAwait(false);
        if (schedule.Wake)
            await SettleGroupAsync(_wakeable, schedule.StillBodies, LooseBodyFleet.MaximumSleeping, WakeableSettleTicks, step).ConfigureAwait(false);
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
        LooseBodyGateSchedule.EditIndex(frame) % 2 == 0
            ? (_editCenter, VolumeBrushOperation.Remove, (ushort)0)
            : (_editCenter, VolumeBrushOperation.Add, _editMaterial);

    internal void Queue(int frame)
    {
        if (schedule.RemovesMoving(frame))
        {
            for (int i = schedule.StillBodies; i < Count; i++)
                if (!fleet.TryQueueRemove(Snapshots[i].Id)) throw new InvalidOperationException("Moving gate body could not be removed.");
        }
        else if (schedule.AddsMoving(frame))
        {
            for (int i = 0; i < LooseBodyFleet.MaximumActive; i++)
                if (schedule.Wake) Add(_settled[i], default, new(Radius, 1, 0));
                else Add(Add3(_settled[i * _settled.Count / LooseBodyFleet.MaximumActive], _up, SettledDrop), _up, new(Radius, 0, 0));
        }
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
        int limit = schedule.Wake ? columns * columns : LooseBodyFleet.MaximumSleeping;
        var levels = new List<double>();
        for (int i = 0; i < columns * columns && _level.Count < limit; i++)
        {
            if (!TryFindGround(lease, (i % columns - (columns - 1) / 2d) * spacing, (i / columns - (columns - 1) / 2d) * spacing, out var hit)) continue;
            var up = Unit(hit.Position);
            double cosine = Dot(hit.Normal, up);
            if (cosine < LevelCosine) continue;
            _level.Add(Add3(hit.Position, up, Radius + 0.02));
            levels.Add(cosine);
        }
        if (_level.Count == 0) throw new InvalidOperationException("The gate terrain has no level place for a sleeping rock.");
        if (!schedule.Wake) return;
        // Rocks still creep on most of these places. The flattest ones hold them, and are reused for the rest.
        var flattest = _level.Zip(levels).OrderByDescending(place => place.Second).Select(place => place.First).ToArray();
        _level.Clear();
        _level.AddRange(flattest);
        SplitByMeshRegion(lease);
    }

    /// <summary>An edit wakes every sleeper at its changed mesh region. The region with the second most level places
    /// is edited; all other sleepers keep a clear distance from it.</summary>
    private void SplitByMeshRegion(VolumeStreamingLease lease)
    {
        var minimum = lease.Info.Minimum;
        var regions = _level.GroupBy(place => Region(place, minimum)).OrderByDescending(region => region.Count()).ToArray();
        if (regions.Length < 2) throw new InvalidOperationException("The gate terrain needs level places in two mesh regions.");
        var edited = regions[1].Key;
        _wakeable.AddRange(regions[1].Take(LooseBodyFleet.MaximumActive));
        _level.RemoveAll(place => Distance(place, edited, minimum) < RegionGap);
        if (_level.Count == 0) throw new InvalidOperationException("The gate terrain has no level place away from the edited region.");
        if (_level.Count > LooseBodyFleet.MaximumActive) _level.RemoveRange(LooseBodyFleet.MaximumActive, _level.Count - LooseBodyFleet.MaximumActive);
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
            (_editCenter, _editMaterial) = (ground, hit.Material);
            return;
        }
        throw new InvalidOperationException("The gate terrain has no place for an edit away from the sleeping rocks.");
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
    private void Add(PlanetVector position, PlanetVector spin, LooseSphereSettings settings)
    {
        if (!fleet.TryQueueAdd(new(position, Quaternion.Identity, default, spin), settings, out _))
            throw new InvalidOperationException("Loose-body gate population was refused.");
    }
    private static async ValueTask RequireStepAsync(Func<ValueTask<bool>> step)
    {
        if (!await step().ConfigureAwait(false)) throw new InvalidOperationException("Loose-body gate step was not committed.");
    }
}
