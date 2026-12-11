using System.Numerics;
using Groundwork.Persistence;
using Groundwork.Voxels;
using static System.Buffers.Binary.BinaryPrimitives;

namespace WorldsYetUnseen.Client;

/// <summary>Bounded versioned game data. No native handles, origin-relative coordinates or proposal identities.</summary>
internal static class LooseBodyCheckpoint
{
    internal const int MaximumBodies = 32;
    internal const int HeaderBytes = 16, RecordBytes = 152, Limit = HeaderBytes + MaximumBodies * RecordBytes;
    internal static int Write(ReadOnlySpan<LooseBodySnapshot> bodies, Span<byte> destination)
    {
        var size = HeaderBytes + bodies.Length * RecordBytes;
        if (bodies.Length > MaximumBodies || destination.Length < size || !Valid(bodies)) return -1;
        destination[..size].Clear(); "WYULOOSE"u8.CopyTo(destination);
        WriteUInt16LittleEndian(destination[8..], 1); WriteUInt16LittleEndian(destination[10..], (ushort)bodies.Length);
        for (int i = 0; i < bodies.Length; i++)
        {
            var body = bodies[i]; var bytes = destination.Slice(HeaderBytes + i * RecordBytes, RecordBytes);
            WriteInt32LittleEndian(bytes, body.Id.Slot); WriteUInt64LittleEndian(bytes[8..], body.Id.Generation);
            Vector(bytes[16..], body.State.Position);
            WriteSingleLittleEndian(bytes[40..], body.State.Orientation.X); WriteSingleLittleEndian(bytes[44..], body.State.Orientation.Y);
            WriteSingleLittleEndian(bytes[48..], body.State.Orientation.Z); WriteSingleLittleEndian(bytes[52..], body.State.Orientation.W);
            Vector(bytes[56..], body.State.Velocity); Vector(bytes[80..], body.State.AngularVelocity);
            WriteInt32LittleEndian(bytes[104..], body.State.RestTicks);
            WriteDoubleLittleEndian(bytes[112..], body.Settings.Radius); WriteDoubleLittleEndian(bytes[120..], body.Settings.Friction);
            WriteDoubleLittleEndian(bytes[128..], body.Settings.Restitution); WriteUInt64LittleEndian(bytes[136..], body.RequiredTerrainRevision);
            bytes[144] = body.WakePending ? (byte)1 : (byte)0; bytes[145] = (byte)body.LastStatus;
        }
        return size;
    }
    internal static SaveGameValidation Read(ReadOnlySpan<byte> bytes, out LooseBodySnapshot[]? bodies)
    {
        bodies = null;
        if (bytes.Length < HeaderBytes) return SaveGameValidation.Malformed;
        if (!bytes.StartsWith("WYULOOSE"u8) || ReadUInt16LittleEndian(bytes[8..]) != 1) return SaveGameValidation.Unsupported;
        var count = ReadUInt16LittleEndian(bytes[10..]);
        if (count > MaximumBodies || bytes.Length != HeaderBytes + count * RecordBytes || ReadUInt32LittleEndian(bytes[12..]) != 0)
            return SaveGameValidation.Malformed;
        // Validate every record into bounded caller storage before allocating the returned checkpoint array.
        Span<LooseBodySnapshot> scratch = stackalloc LooseBodySnapshot[MaximumBodies];
        for (int i = 0; i < count; i++)
        {
            var record = bytes.Slice(HeaderBytes + i * RecordBytes, RecordBytes);
            if (ReadUInt32LittleEndian(record[4..]) != 0 || ReadUInt32LittleEndian(record[108..]) != 0 ||
                record[144] > 1 || record[146..].ContainsAnyExcept((byte)0)) return SaveGameValidation.Malformed;
            scratch[i] = new(new(ReadInt32LittleEndian(record), ReadUInt64LittleEndian(record[8..])),
                new(Vector(record[16..]), new(ReadSingleLittleEndian(record[40..]), ReadSingleLittleEndian(record[44..]),
                    ReadSingleLittleEndian(record[48..]), ReadSingleLittleEndian(record[52..])), Vector(record[56..]), Vector(record[80..]), ReadInt32LittleEndian(record[104..])),
                new(ReadDoubleLittleEndian(record[112..]), ReadDoubleLittleEndian(record[120..]), ReadDoubleLittleEndian(record[128..])),
                ReadUInt64LittleEndian(record[136..]), record[144] == 1, (VolumeQueryStatus)record[145]);
        }
        if (!Valid(scratch[..count])) return SaveGameValidation.Malformed;
        bodies = scratch[..count].ToArray(); return SaveGameValidation.Valid;
    }
    private static bool Valid(ReadOnlySpan<LooseBodySnapshot> bodies)
    {
        for (int i = 0; i < bodies.Length; i++)
        {
            var b = bodies[i];
            if (b.Id.Slot is < 0 or >= LooseBodyFleet.Capacity || b.Id.Generation == 0 ||
                !Finite(b.State.Position) || !Finite(b.State.Velocity) || !Finite(b.State.AngularVelocity) ||
                !double.IsFinite(FlightVector.Length(b.State.Velocity)) ||
                !double.IsFinite(FlightVector.Length(b.State.Position)) || FlightVector.Length(b.State.Position) <= 0 ||
                FlightVector.Length(b.State.AngularVelocity) > float.MaxValue ||
                !float.IsFinite(b.State.Orientation.LengthSquared()) || Math.Abs(b.State.Orientation.LengthSquared() - 1) > 1e-5 ||
                b.State.RestTicks is < 0 or > LooseSpherePhysics.TicksToSleep || !double.IsFinite(b.Settings.Radius) || b.Settings.Radius <= 0 ||
                b.Settings.Friction is not (>= 0 and <= 1) || b.Settings.Restitution is not (>= 0 and <= 1) || !Enum.IsDefined(b.LastStatus)) return false;
            for (int j = 0; j < i; j++) if (bodies[j].Id.Slot == b.Id.Slot) return false;
        }
        return true;
    }
    private static bool Finite(PlanetVector v) => double.IsFinite(v.X) && double.IsFinite(v.Y) && double.IsFinite(v.Z);
    private static PlanetVector Vector(ReadOnlySpan<byte> bytes) => new(ReadDoubleLittleEndian(bytes), ReadDoubleLittleEndian(bytes[8..]), ReadDoubleLittleEndian(bytes[16..]));
    private static void Vector(Span<byte> bytes, PlanetVector v)
    { WriteDoubleLittleEndian(bytes, v.X); WriteDoubleLittleEndian(bytes[8..], v.Y); WriteDoubleLittleEndian(bytes[16..], v.Z); }
}
