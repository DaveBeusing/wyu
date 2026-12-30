using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace WorldsYetUnseen.Client;

// Read-only namespace guard matching the owning persistence layer's NTFS rules.
// Pins omit delete sharing, so a checked ancestor cannot be replaced while used.
internal sealed partial class WorldCatalogueDirectory : IDisposable
{
    private const uint OpenReparsePoint = 0x00200000;
    private const uint BackupSemantics = 0x02000000;
    private const int MaximumDirectoryDepth = 64;
    private readonly List<SafeFileHandle> _pins = [];
    internal string Root { get; }

    internal WorldCatalogueDirectory(string root)
    {
        if (string.IsNullOrEmpty(root) || root.Length > 32767 || root.Length < 3 ||
            !char.IsAsciiLetter(root[0]) || root[1] != ':' || root[2] is not ('\\' or '/') ||
            root.AsSpan(2).Contains(':') || !Path.IsPathFullyQualified(root))
            throw new InvalidDataException("A local absolute world namespace is required.");
        Root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        if (!string.Equals(Path.GetFileName(Root), "v2", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The world namespace must be v2.");
        if (!OperatingSystem.IsWindows())
            throw new InvalidDataException("The world namespace requires local NTFS.");
        var drive = new DriveInfo(Path.GetPathRoot(Root)!);
        if (drive.DriveType is DriveType.Network or DriveType.Unknown or DriveType.NoRootDirectory ||
            drive.DriveFormat != "NTFS")
            throw new InvalidDataException("The world namespace requires local NTFS.");
        try
        {
            var chain = new Stack<DirectoryInfo>();
            for (var current = new DirectoryInfo(Root); current is not null; current = current.Parent)
            {
                if (chain.Count == MaximumDirectoryDepth)
                    throw new InvalidDataException("The world namespace is too deep.");
                chain.Push(current);
            }
            foreach (var part in chain)
            {
                var pin = Open(part.FullName, 0x80 | 0x20, 3);
                _pins.Add(pin);
                Verify(pin, directory: true);
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    internal FileStream OpenManifest(Guid id) => OpenFile($"{id:N}.wyu");
    internal FileStream OpenName(Guid id) => OpenFile($"{id:N}.name");

    private FileStream OpenFile(string name)
    {
        var handle = Open(Path.Combine(Root, name), 0x80000000, 1);
        try
        {
            Verify(handle, directory: false);
            return new FileStream(handle, FileAccess.Read);
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        for (var i = _pins.Count - 1; i >= 0; i--) _pins[i].Dispose();
        _pins.Clear();
    }

    private static SafeFileHandle Open(string path, uint access, uint share)
    {
        var handle = CreateFile(path, access, share, IntPtr.Zero, 3,
            OpenReparsePoint | BackupSemantics, IntPtr.Zero);
        if (!handle.IsInvalid) return handle;
        var error = Win32Error();
        handle.Dispose();
        throw error;
    }

    private static void Verify(SafeFileHandle handle, bool directory)
    {
        if (!GetInformation(handle, 9, out var info, 8)) throw Win32Error();
        if ((info.Attributes & 0x400) != 0 || ((info.Attributes & 0x10) != 0) != directory)
            throw new InvalidDataException("Unexpected reparse point or file type.");
        if (!directory)
        {
            if (!GetStandardInformation(handle, 1, out var standard, 24)) throw Win32Error();
            if (standard.Links != 1)
                throw new InvalidDataException("World catalogue files must have a single directory entry.");
        }
    }

    private static Exception Win32Error()
    {
        var error = Marshal.GetLastPInvokeError();
        return error switch
        {
            2 => new FileNotFoundException("World namespace entry is missing."),
            3 => new DirectoryNotFoundException("World namespace directory is missing."),
            5 => new UnauthorizedAccessException("World namespace access is unavailable."),
            _ => new IOException("World namespace access failed.", unchecked((int)(0x80070000u | (uint)error))),
        };
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AttributeInformation { public uint Attributes, ReparseTag; }
    [StructLayout(LayoutKind.Sequential)]
    private struct StandardInformation
    {
        public long AllocationSize, EndOfFile;
        public uint Links;
        public byte DeletePending, Directory;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security,
        uint disposition, uint flags, IntPtr template);
    [LibraryImport("kernel32.dll", EntryPoint = "GetFileInformationByHandleEx", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetInformation(SafeFileHandle handle, int kind, out AttributeInformation info, uint size);
    [LibraryImport("kernel32.dll", EntryPoint = "GetFileInformationByHandleEx", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetStandardInformation(SafeFileHandle handle, int kind, out StandardInformation info, uint size);
}
