using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Client;

/// <summary>Bounded WP18 motion recording. Still sleepers are stored once and the moving poses once per frame.
/// Both arms allocate the same storage before measuring.</summary>
internal sealed class LooseBodyRecording
{
    private const int Version = 2, HeaderBytes = 28, HashBytes = 32;
    private const int Moving = LooseBodyFleet.MaximumActive;
    private readonly Pose[] _poses;

    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    private readonly record struct Pose(double X, double Y, double Z, ulong Generation, Quaternion Orientation, double Radius);

    internal LooseBodyRecording(LooseBodyGateSchedule schedule, bool projectedContact)
    {
        Schedule = schedule;
        ProjectedContact = projectedContact;
        Frames = schedule.Frames;
        _poses = new Pose[Still + checked(Frames * Moving)];
    }
    internal LooseBodyGateSchedule Schedule { get; }
    internal int Frames { get; }
    internal bool ProjectedContact { get; }

    private int Still => Schedule.StillBodies;

    internal void CaptureSleepers(ReadOnlySpan<LooseBodySnapshot> bodies) => Capture(bodies, _poses.AsSpan(0, Still), 0);
    internal void CaptureMoving(int frame, ReadOnlySpan<LooseBodySnapshot> bodies) => Capture(Tail(frame, bodies), Row(frame), Still);

    internal bool MatchesSleepers(ReadOnlySpan<LooseBodySnapshot> bodies) => Matches(bodies, _poses.AsSpan(0, Still), 0);
    internal bool MatchesMoving(int frame, ReadOnlySpan<LooseBodySnapshot> bodies) => Matches(Tail(frame, bodies), Row(frame), Still);

    internal void ShowSleepers(Span<LooseBodySnapshot> bodies) => Show(_poses.AsSpan(0, Still), bodies, 0);
    /// <summary>Returns the number of visible bodies after replacing only the moving tail.</summary>
    internal int ShowMoving(int frame, Span<LooseBodySnapshot> bodies)
    {
        var row = Row(frame);
        Show(row, bodies[Still..], Still);
        return Still + row.Length;
    }

    internal void Save(string path)
    {
        var bytes = MemoryMarshal.AsBytes(_poses.AsSpan());
        Span<byte> header = stackalloc byte[HeaderBytes];
        WriteHeader(header, Schedule, ProjectedContact);
        using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        file.Write(header);
        file.Write(bytes);
        file.Write(Hash(header, bytes));
    }
    internal static LooseBodyRecording Load(string path, LooseBodyGateSchedule schedule, bool projectedContact)
    {
        using var file = File.OpenRead(path);
        var recording = new LooseBodyRecording(schedule, projectedContact);
        var bytes = MemoryMarshal.AsBytes(recording._poses.AsSpan());
        if (file.Length != HeaderBytes + (long)bytes.Length + HashBytes)
            throw new InvalidDataException("The loose-body recording does not match the requested schedule.");
        Span<byte> header = stackalloc byte[HeaderBytes], expected = stackalloc byte[HeaderBytes], hash = stackalloc byte[HashBytes];
        WriteHeader(expected, schedule, projectedContact);
        file.ReadExactly(header);
        file.ReadExactly(bytes);
        file.ReadExactly(hash);
        if (!header.SequenceEqual(expected) || !hash.SequenceEqual(Hash(header, bytes)))
            throw new InvalidDataException("The loose-body recording is damaged or belongs to another scenario or contact path.");
        return recording;
    }

    private Span<Pose> Row(int frame)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)frame, (uint)Frames, nameof(frame));
        return _poses.AsSpan(Still + frame * Moving, Schedule.MovingBodiesAfter(frame));
    }
    private ReadOnlySpan<LooseBodySnapshot> Tail(int frame, ReadOnlySpan<LooseBodySnapshot> bodies)
    {
        if (bodies.Length != Still + Schedule.MovingBodiesAfter(frame))
            throw new InvalidOperationException($"Loose-body gate population is {bodies.Length} at frame {frame}.");
        return bodies[Still..];
    }
    private static Pose Read(in LooseBodySnapshot body, int slot)
    {
        if (body.Id.Slot != slot) throw new InvalidOperationException("Loose-body gate slots changed.");
        var position = body.State.Position;
        return new(position.X, position.Y, position.Z, body.Id.Generation, body.State.Orientation, body.Settings.Radius);
    }
    private static void Capture(ReadOnlySpan<LooseBodySnapshot> bodies, Span<Pose> poses, int slot)
    {
        if (bodies.Length != poses.Length) throw new InvalidOperationException("Loose-body gate population changed.");
        for (int i = 0; i < poses.Length; i++) poses[i] = Read(bodies[i], slot + i);
    }
    private static bool Matches(ReadOnlySpan<LooseBodySnapshot> bodies, ReadOnlySpan<Pose> poses, int slot)
    {
        if (bodies.Length != poses.Length) return false;
        for (int i = 0; i < poses.Length; i++)
            if (Read(bodies[i], slot + i) != poses[i]) return false;
        return true;
    }
    private static void Show(ReadOnlySpan<Pose> poses, Span<LooseBodySnapshot> bodies, int slot)
    {
        for (int i = 0; i < poses.Length; i++)
        {
            ref readonly var pose = ref poses[i];
            bodies[i] = new(new(slot + i, pose.Generation), new(new(pose.X, pose.Y, pose.Z), pose.Orientation, default, default),
                new(pose.Radius, 0, 0), 0, false, VolumeQueryStatus.Clear);
        }
    }
    private static void WriteHeader(Span<byte> header, LooseBodyGateSchedule schedule, bool projectedContact)
    {
        "WYUWP18R"u8.CopyTo(header);
        MemoryMarshal.Write(header[8..], Version);
        MemoryMarshal.Write(header[12..], schedule.Ticks);
        MemoryMarshal.Write(header[16..], projectedContact ? 1 : 0);
        MemoryMarshal.Write(header[20..], Unsafe.SizeOf<Pose>());
        MemoryMarshal.Write(header[24..], (int)schedule.Scenario);
    }
    private static byte[] Hash(ReadOnlySpan<byte> header, ReadOnlySpan<byte> poses)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(header);
        hash.AppendData(poses);
        return hash.GetHashAndReset();
    }
}
