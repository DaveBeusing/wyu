using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Client;

/// <summary>Bounded WP18 motion recording. The settled population is stored once and then only the poses that a frame changed.
/// Both arms allocate the same storage before measuring. Frames must be used in order.</summary>
internal sealed class LooseBodyRecording
{
    private const int Version = 4, HeaderBytes = 32, HashBytes = 32;
    // One tick steps every active body and can then recheck sleepers in the places of bodies that just fell asleep.
    private const int MaximumChanges = LooseBodyFleet.MaximumActive + LooseBodyFleet.WakeRechecksPerTick;
    private readonly Pose[] _poses;
    private readonly Row[] _rows;
    private readonly Pose[] _current = new Pose[LooseBodyFleet.Capacity];
    private int _currentCount;

    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    private readonly record struct Pose(double X, double Y, double Z, ulong Generation, Quaternion Orientation, double Radius, long Slot);
    private readonly record struct Row(int Bodies, int Changes);

    internal LooseBodyRecording(LooseBodyGateSchedule schedule, bool projectedContact)
    {
        Schedule = schedule;
        ProjectedContact = projectedContact;
        Frames = schedule.Frames;
        _poses = new Pose[LooseBodyFleet.MaximumSleeping + checked(Frames * MaximumChanges)];
        _rows = new Row[Frames];
    }
    internal LooseBodyGateSchedule Schedule { get; }
    internal int Frames { get; }
    internal bool ProjectedContact { get; }
    private Span<Pose> Settled => _poses.AsSpan(0, LooseBodyFleet.MaximumSleeping);

    internal void CaptureSettled(ReadOnlySpan<LooseBodySnapshot> bodies)
    {
        if (bodies.Length != Settled.Length) throw new InvalidOperationException("Loose-body gate population changed.");
        for (int i = 0; i < bodies.Length; i++) Settled[i] = Read(bodies[i], i);
        Restart();
    }
    internal bool MatchesSettled(ReadOnlySpan<LooseBodySnapshot> bodies)
    {
        Restart();
        return MatchesCurrent(bodies);
    }
    /// <summary>Returns the number of visible bodies before the first frame.</summary>
    internal int ShowSettled(Span<LooseBodySnapshot> bodies)
    {
        Show(Settled, bodies);
        return Settled.Length;
    }

    internal void Capture(int frame, ReadOnlySpan<LooseBodySnapshot> bodies)
    {
        var changes = Changes(frame, MaximumChanges);
        int count = 0;
        Resize(bodies.Length);
        for (int i = 0; i < bodies.Length; i++)
        {
            var pose = Read(bodies[i], i);
            if (pose == _current[i]) continue;
            if (count == changes.Length) throw new InvalidOperationException($"More loose-body gate rocks moved at frame {frame} than one tick can step.");
            changes[count++] = _current[i] = pose;
        }
        _rows[frame] = new(bodies.Length, count);
    }
    /// <summary>Compares every body, so an unexpected change of a resting rock is found as well.</summary>
    internal bool Matches(int frame, ReadOnlySpan<LooseBodySnapshot> bodies)
    {
        var row = _rows[frame];
        Resize(row.Bodies);
        foreach (ref readonly var pose in Changes(frame, row.Changes)) _current[pose.Slot] = pose;
        return MatchesCurrent(bodies);
    }
    /// <summary>Returns the number of visible bodies after replacing only the changed ones.</summary>
    internal int Show(int frame, Span<LooseBodySnapshot> bodies)
    {
        var row = _rows[frame];
        Show(Changes(frame, row.Changes), bodies);
        return row.Bodies;
    }

    internal void Save(string path)
    {
        var bytes = MemoryMarshal.AsBytes(_poses.AsSpan());
        var rows = MemoryMarshal.AsBytes(_rows.AsSpan());
        Span<byte> header = stackalloc byte[HeaderBytes];
        WriteHeader(header, Schedule, ProjectedContact);
        using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        file.Write(header);
        file.Write(rows);
        file.Write(bytes);
        file.Write(Hash(header, rows, bytes));
    }
    internal static LooseBodyRecording Load(string path, LooseBodyGateSchedule schedule, bool projectedContact)
    {
        using var file = File.OpenRead(path);
        var recording = new LooseBodyRecording(schedule, projectedContact);
        var bytes = MemoryMarshal.AsBytes(recording._poses.AsSpan());
        var rows = MemoryMarshal.AsBytes(recording._rows.AsSpan());
        if (file.Length != HeaderBytes + rows.Length + (long)bytes.Length + HashBytes)
            throw new InvalidDataException("The loose-body recording does not match the requested schedule.");
        Span<byte> header = stackalloc byte[HeaderBytes], expected = stackalloc byte[HeaderBytes], hash = stackalloc byte[HashBytes];
        WriteHeader(expected, schedule, projectedContact);
        file.ReadExactly(header);
        file.ReadExactly(rows);
        file.ReadExactly(bytes);
        file.ReadExactly(hash);
        if (!header.SequenceEqual(expected) || !hash.SequenceEqual(Hash(header, rows, bytes)))
            throw new InvalidDataException("The loose-body recording is damaged or belongs to another scenario, terrain or contact path.");
        return recording;
    }

    private Span<Pose> Changes(int frame, int count) =>
        _poses.AsSpan(LooseBodyFleet.MaximumSleeping + frame * MaximumChanges, count);
    private void Restart()
    {
        Settled.CopyTo(_current);
        _currentCount = Settled.Length;
    }
    // A removed body leaves no pose behind, so its successor in the same slot always counts as a change.
    private void Resize(int count)
    {
        if (count < _currentCount) Array.Clear(_current, count, _currentCount - count);
        _currentCount = count;
    }
    private bool MatchesCurrent(ReadOnlySpan<LooseBodySnapshot> bodies)
    {
        if (bodies.Length != _currentCount) return false;
        for (int i = 0; i < bodies.Length; i++)
            if (Read(bodies[i], i) != _current[i]) return false;
        return true;
    }
    private static Pose Read(in LooseBodySnapshot body, int slot)
    {
        if (body.Id.Slot != slot) throw new InvalidOperationException("Loose-body gate slots changed.");
        var position = body.State.Position;
        return new(position.X, position.Y, position.Z, body.Id.Generation, body.State.Orientation, body.Settings.Radius, slot);
    }
    private static void Show(ReadOnlySpan<Pose> poses, Span<LooseBodySnapshot> bodies)
    {
        foreach (ref readonly var pose in poses)
            bodies[(int)pose.Slot] = new(new((int)pose.Slot, pose.Generation), new(new(pose.X, pose.Y, pose.Z), pose.Orientation, default, default),
                new(pose.Radius, 0, 0), 0, false, VolumeQueryStatus.Clear);
    }
    private static void WriteHeader(Span<byte> header, LooseBodyGateSchedule schedule, bool projectedContact)
    {
        "WYUWP18R"u8.CopyTo(header);
        MemoryMarshal.Write(header[8..], Version);
        MemoryMarshal.Write(header[12..], schedule.Ticks);
        MemoryMarshal.Write(header[16..], projectedContact ? 1 : 0);
        MemoryMarshal.Write(header[20..], Unsafe.SizeOf<Pose>());
        MemoryMarshal.Write(header[24..], (int)schedule.Scenario);
        MemoryMarshal.Write(header[28..], schedule.ReferenceMesh ? 1 : 0);
    }
    private static byte[] Hash(ReadOnlySpan<byte> header, ReadOnlySpan<byte> rows, ReadOnlySpan<byte> poses)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(header);
        hash.AppendData(rows);
        hash.AppendData(poses);
        return hash.GetHashAndReset();
    }
}
