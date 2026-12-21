using System.Numerics;
using Groundwork.Voxels;
using static WorldsYetUnseen.Client.FlightVector;

namespace WorldsYetUnseen.Client;

/// <summary>Opt-in WP18 frame-gate selection. Live physics and recorded playback share one route.</summary>
internal static class LooseBodyGate
{
    internal const int DefaultTicks = 10_000, MaximumTicks = 10_000;
    /// <summary><c>live</c> steps the fleet; <c>playback</c> shows the recording without physics.</summary>
    internal static string? Arm { get; } = Environment.GetEnvironmentVariable("WYU_WP18_GATE");
    internal static bool Enabled => !string.IsNullOrEmpty(Arm);

    internal static (bool Playback, string Recording, int Ticks) Read()
    {
        if (Arm is not ("live" or "playback")) throw new ArgumentException("WYU_WP18_GATE must be live or playback.");
        var recording = Environment.GetEnvironmentVariable("WYU_WP18_GATE_RECORDING");
        if (string.IsNullOrEmpty(recording)) throw new ArgumentException("WYU_WP18_GATE_RECORDING must name the recording file.");
        int ticks = DefaultTicks;
        if (Environment.GetEnvironmentVariable("WYU_WP18_GATE_TICKS") is { Length: > 0 } text &&
            (!int.TryParse(text, out ticks) || ticks is < 1 or > MaximumTicks))
            throw new ArgumentException($"WYU_WP18_GATE_TICKS must be from 1 to {MaximumTicks}.");
        return (Arm == "playback", Path.GetFullPath(recording), ticks);
    }
}

/// <summary>Fixed frame schedule shared by both arms. Frictionless active bodies drift downhill, so they are
/// replaced at a fixed cadence; the two frames without the full population are never measured.</summary>
internal readonly record struct LooseBodyGateSchedule(int Ticks)
{
    internal const int WarmupFrames = 256, RespawnFrames = 240, RespawnGap = 2;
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
    internal static bool RemovesActive(int frame) => frame % RespawnFrames == 0;
    internal static bool AddsActive(int frame) => frame % RespawnFrames == 1;
    internal static bool Measured(int frame) => frame >= WarmupFrames && frame % RespawnFrames >= RespawnGap;
    internal static int ActiveAfter(int frame) => RemovesActive(frame) ? 0 : LooseBodyFleet.MaximumActive;
}

/// <summary>Builds and maintains 1,024 physically settled sleepers and 128 spinning active bodies on published terrain.</summary>
internal sealed class LooseBodyGateScene(LooseBodyFleet fleet, VolumeStreamingCoordinator terrain, PlanetVector center, PlanetVector right, PlanetVector forward,
    double spacing, int columns)
{
    private const int SettleTicks = 300, MaximumRounds = 64;
    private const double Radius = 0.18, SettledDrop = 0.3, ProbeReach = 12;
    // Ground resistance only holds a rolling rock below about 3 degrees; steeper ground keeps it creeping.
    private static readonly double LevelCosine = Math.Cos(2 * Math.PI / 180);
    private readonly PlanetVector _up = Unit(center);
    private readonly List<PlanetVector> _level = [], _settled = [];
    internal LooseBodySnapshot[] Snapshots { get; } = new LooseBodySnapshot[LooseBodyFleet.Capacity];
    internal int Count { get; private set; }
    internal int LevelPlaces => _level.Count;

    /// <summary>Searches the 40 m square in front of the player for ground that can hold a sleeping rock.</summary>
    internal static LooseBodyGateScene ForPlayer(LooseBodyFleet fleet, VolumeStreamingCoordinator terrain, PlanetVector foot, PlanetVector heading)
    {
        var up = Unit(foot);
        var forward = Unit(Subtract(heading, Scale(up, Dot(heading, up))));
        return new(fleet, terrain, FlightVector.Add(foot, Scale(forward, 21.5)), Unit(CraftPose.Cross(up, forward)), forward, spacing: 0.25, columns: 160);
    }

    /// <summary>Drops batches onto level ground and keeps only bodies that really come to rest. Once level places run out,
    /// proven resting places are reused with a small offset; loose bodies do not collide with each other.</summary>
    internal async ValueTask SettleAsync(Func<ValueTask<bool>> step)
    {
        FindLevelPlaces();
        int candidate = 0;
        for (int round = 0; fleet.Statistics.Sleeping < LooseBodyFleet.MaximumSleeping; round++)
        {
            if (round == MaximumRounds) throw new InvalidOperationException("Loose-body gate sleepers did not settle.");
            int missing = Math.Min(LooseBodyFleet.MaximumActive, LooseBodyFleet.MaximumSleeping - fleet.Statistics.Sleeping);
            // Places are proven only after a round, so a batch never mixes first use and reuse.
            if (candidate < _level.Count) missing = Math.Min(missing, _level.Count - candidate);
            for (int i = 0; i < missing; i++, candidate++)
                Add(DropPosition(candidate), default, new(Radius, 1, 0));
            int ticks = 0;
            do await RequireStepAsync(step).ConfigureAwait(false);
            while (fleet.Statistics.Active != 0 && ++ticks < SettleTicks);
            Refresh();
            _settled.Clear();
            for (int i = 0; i < Count; i++)
            {
                if (Snapshots[i].State.Sleeping) _settled.Add(Snapshots[i].State.Position);
                else if (!fleet.TryQueueRemove(Snapshots[i].Id)) throw new InvalidOperationException("Unsettled gate body could not be removed.");
            }
            if (fleet.Statistics.Active != 0) await RequireStepAsync(step).ConfigureAwait(false);
        }
        Refresh();
        // Lowest free slots are assigned first, so the sleepers form one fixed prefix of every later snapshot.
        if (Count != LooseBodyFleet.MaximumSleeping || Snapshots[Count - 1].Id.Slot != Count - 1 || fleet.Statistics.WakeDebt != 0)
            throw new InvalidOperationException("Loose-body gate sleepers are not a stable prefix.");
    }

    internal void Queue(int frame)
    {
        if (LooseBodyGateSchedule.RemovesActive(frame))
        {
            for (int i = LooseBodyFleet.MaximumSleeping; i < Count; i++)
                if (!fleet.TryQueueRemove(Snapshots[i].Id)) throw new InvalidOperationException("Active gate body could not be removed.");
        }
        else if (LooseBodyGateSchedule.AddsActive(frame))
        {
            for (int i = 0; i < LooseBodyFleet.MaximumActive; i++)
                Add(Add3(_settled[i * _settled.Count / LooseBodyFleet.MaximumActive], _up, SettledDrop), _up, new(Radius, 0, 0));
        }
    }

    internal void Refresh()
    {
        if (!fleet.CopySnapshot(fleet.Publication, Snapshots, out int count))
            throw new InvalidOperationException("No committed loose-body publication is available.");
        Count = count;
    }

    private void FindLevelPlaces()
    {
        using var lease = terrain.TryRead() ?? throw new InvalidOperationException("Loose-body gate terrain is not published.");
        Span<VolumeRayHit> hits = stackalloc VolumeRayHit[8];
        for (int i = 0; i < columns * columns && _level.Count < LooseBodyFleet.MaximumSleeping; i++)
        {
            var place = Offset(center, (i % columns - (columns - 1) / 2d) * spacing, (i / columns - (columns - 1) / 2d) * spacing, 0);
            var ray = lease.Raycast(Add3(place, _up, ProbeReach), Add3(place, _up, -ProbeReach), hits);
            if (ray.Status != VolumeQueryStatus.Contact || ray.Count == 0) continue;
            var ground = hits[0].Position;
            var up = Unit(ground);
            if (Dot(hits[0].Normal, up) >= LevelCosine) _level.Add(Add3(ground, up, Radius + 0.02));
        }
        if (_level.Count == 0) throw new InvalidOperationException("The gate terrain has no level place for a sleeping rock.");
    }

    private PlanetVector DropPosition(int candidate)
    {
        if (candidate < _level.Count) return _level[candidate];
        if (_settled.Count == 0) throw new InvalidOperationException("No gate body came to rest on this terrain.");
        int reuse = candidate - _level.Count;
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
