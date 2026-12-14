using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace WorldsYetUnseen.Client;

internal readonly record struct WorldInspectionExportResult(string FileName, string Sha256);

internal static class WorldInspectionExport
{
    internal static WorldInspectionExportResult Write(string profileDirectory, WorldInspectionSnapshot snapshot, string route)
    {
        var bytes = WorldInspection.Serialize(snapshot, route);
        var hash = WorldInspection.Hash(bytes);
        var filename = $"inspect-{route}-{hash}.json";
        WriteBytes(Path.Combine(profileDirectory, "Reports"), filename, bytes);
        return new(filename, hash);
    }

    internal static void WriteBytes(string directory, string filename, byte[] bytes)
    {
        if (bytes.Length is < 1 or > WorldInspection.MaximumFixtureBytes || filename.Length is < 1 or > 128 ||
            filename.StartsWith('.') || filename.Contains("..", StringComparison.Ordinal) ||
            !filename.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '.'))
            throw new ArgumentException("Invalid bounded fixture publication.");
        using var root = new WorldInspectionExportDirectory(directory);
        if (root.Matches(filename, bytes)) return;
        using var candidate = root.Create("inspection-" + Guid.NewGuid().ToString("N") + ".tmp");
        var published = false;
        try
        {
            candidate.Write(bytes); candidate.Flush(flushToDisk: true);
            try { root.Publish(candidate, filename); published = true; }
            catch (IOException) when (root.Matches(filename, bytes)) { }
        }
        finally
        {
            // Delete only the candidate we still own, by handle. Never a replaced path.
            if (!published) WorldInspectionExportDirectory.Discard(candidate);
        }
    }
}

// A narrow local-NTFS export owner. Directory handles pin the namespace; the
// candidate is published by handle without replacement, mirroring persistence.
internal sealed partial class WorldInspectionExportDirectory : IDisposable
{
    private const uint OpenReparsePoint = 0x00200000, BackupSemantics = 0x02000000;
    private readonly List<SafeFileHandle> _pins = [];
    private readonly string _root;

    internal WorldInspectionExportDirectory(string directory)
    {
        if (string.IsNullOrEmpty(directory) || directory.Length is < 3 or > 32767 ||
            !char.IsAsciiLetter(directory[0]) || directory[1] != ':' || directory[2] is not ('\\' or '/') ||
            directory.AsSpan(2).Contains(':') || !Path.IsPathFullyQualified(directory) || !OperatingSystem.IsWindows())
            throw new InvalidDataException("Fixture export requires an absolute local NTFS directory.");
        _root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        var drive = new DriveInfo(Path.GetPathRoot(_root)!);
        if (drive.DriveType is DriveType.Network or DriveType.Unknown or DriveType.NoRootDirectory || drive.DriveFormat != "NTFS")
            throw new InvalidDataException("Fixture export requires local NTFS.");
        try
        {
            var chain = new Stack<DirectoryInfo>();
            for (var current = new DirectoryInfo(_root); current is not null; current = current.Parent)
            {
                if (chain.Count == 64) throw new InvalidDataException("Fixture directory is too deep.");
                chain.Push(current);
            }
            foreach (var part in chain)
            {
                // The already pinned parent cannot be replaced while its child is created/opened.
                Directory.CreateDirectory(part.FullName);
                // Deny write as well as delete: an existing directory can become a junction in place.
                var pin = Open(part.FullName, 0x80 | 0x20, 1, 3, 0);
                _pins.Add(pin); Verify(pin, directory: true);
            }
        }
        catch { Dispose(); throw; }
    }

    internal FileStream Create(string filename)
    {
        var handle = Open(Path.Combine(_root, filename), 0xC0010000, 0, 1, 0x80000000);
        try { Verify(handle, directory: false); return new FileStream(handle, FileAccess.ReadWrite); }
        catch { handle.Dispose(); throw; }
    }

    internal bool Matches(string filename, ReadOnlySpan<byte> expected)
    {
        var handle = OpenOptional(Path.Combine(_root, filename));
        if (handle is null) return false;
        using (handle)
        {
            Verify(handle, directory: false);
            using var file = new FileStream(handle, FileAccess.Read);
            if (file.Length != expected.Length) throw new IOException("Existing fixture differs; it was retained.");
            Span<byte> actual = stackalloc byte[WorldInspection.MaximumFixtureBytes];
            var length = 0;
            while (length < expected.Length)
            {
                var read = file.Read(actual.Slice(length, expected.Length - length));
                if (read == 0) break;
                length += read;
            }
            if (length != expected.Length || !actual[..length].SequenceEqual(expected) || file.ReadByte() != -1)
                throw new IOException("Existing fixture differs; it was retained.");
            return true;
        }
    }

    internal unsafe void Publish(FileStream file, string filename)
    {
        var rootOffset = IntPtr.Size;
        var lengthOffset = rootOffset + IntPtr.Size;
        var nameOffset = lengthOffset + sizeof(uint);
        var data = new byte[nameOffset + sizeof(char) * filename.Length];
        // A basename with null RootDirectory renames within the source directory.
        MemoryMarshal.Write(data.AsSpan(lengthOffset), sizeof(char) * filename.Length);
        MemoryMarshal.AsBytes(filename.AsSpan()).CopyTo(data.AsSpan(nameOffset));
        fixed (byte* pointer = data)
        {
            var status = SetInformation(file.SafeFileHandle, out _, pointer, (uint)data.Length, 10);
            if (status != 0) throw new IOException("Fixture publication failed.", Marshal.GetExceptionForHR(unchecked((int)(status | 0x10000000))));
        }
        GC.KeepAlive(_pins);
    }

    internal static void Discard(FileStream file)
    {
        var disposition = new Disposition { DeleteFile = 1 };
        if (!SetDisposition(file.SafeFileHandle, 4, ref disposition, 1))
            throw new IOException("Owned temporary fixture could not be removed.", Marshal.GetLastPInvokeError());
    }

    public void Dispose() { for (var i = _pins.Count - 1; i >= 0; i--) _pins[i].Dispose(); _pins.Clear(); }
    private static SafeFileHandle? OpenOptional(string path)
    {
        var handle = CreateFile(path, 0x80000000, 1, IntPtr.Zero, 3, OpenReparsePoint | BackupSemantics, IntPtr.Zero);
        if (!handle.IsInvalid) return handle;
        var error = Marshal.GetLastPInvokeError(); handle.Dispose();
        if (error is 2 or 3) return null;
        throw new IOException("Fixture access failed.", unchecked((int)(0x80070000u | (uint)error)));
    }
    private static SafeFileHandle Open(string path, uint access, uint share, uint disposition, uint flags)
    {
        var handle = CreateFile(path, access, share, IntPtr.Zero, disposition, OpenReparsePoint | BackupSemantics | flags, IntPtr.Zero);
        if (!handle.IsInvalid) return handle;
        var error = Marshal.GetLastPInvokeError(); handle.Dispose();
        throw new IOException("Fixture access failed.", unchecked((int)(0x80070000u | (uint)error)));
    }
    private static void Verify(SafeFileHandle handle, bool directory)
    {
        if (!GetInformation(handle, 9, out var info, 8) || (info.Attributes & 0x400) != 0 ||
            ((info.Attributes & 0x10) != 0) != directory) throw new InvalidDataException("Unexpected export file type.");
        if (!directory && (!GetStandard(handle, 1, out var standard, 24) || standard.Links != 1))
            throw new InvalidDataException("Fixture files must have one directory entry.");
    }
    [StructLayout(LayoutKind.Sequential)] private struct AttributeInformation { public uint Attributes, ReparseTag; }
    [StructLayout(LayoutKind.Sequential)] private struct Standard { public long AllocationSize, EndOfFile; public uint Links; public byte DeletePending, Directory; }
    [StructLayout(LayoutKind.Sequential)] private struct IoStatus { public IntPtr Status, Information; }
    [StructLayout(LayoutKind.Sequential)] private struct Disposition { public byte DeleteFile; }
    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);
    [LibraryImport("kernel32.dll", EntryPoint = "GetFileInformationByHandleEx", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)] private static partial bool GetInformation(SafeFileHandle handle, int kind, out AttributeInformation info, uint size);
    [LibraryImport("kernel32.dll", EntryPoint = "GetFileInformationByHandleEx", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)] private static partial bool GetStandard(SafeFileHandle handle, int kind, out Standard info, uint size);
    [LibraryImport("kernel32.dll", EntryPoint = "SetFileInformationByHandle", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)] private static partial bool SetDisposition(SafeFileHandle handle, int kind, ref Disposition info, uint size);
    [LibraryImport("ntdll.dll", EntryPoint = "NtSetInformationFile")]
    private static unsafe partial int SetInformation(SafeFileHandle handle, out IoStatus status, void* info, uint size, int kind);
}
