using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;

// Owns only the authenticated installation's files and directory path identities.
// Directory handles share reads/writes; they deny renames/deletes, not unrelated file writes.
public sealed class NativeOrbitPayloadLease : IDisposable
{
    private const uint GenericRead = 0x80000000, ReadAttributes = 0x80;
    private const uint ShareRead = 1, ShareWrite = 2, OpenExisting = 3;
    private const uint BackupSemantics = 0x02000000, OpenReparsePoint = 0x00200000;
    private readonly List<SafeFileHandle> directories = new List<SafeFileHandle>();
    private readonly List<FileStream> files = new List<FileStream>();
    private readonly HashSet<string> directoryPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> identities = new List<string>();
    public bool Released { get; private set; }
    public int FileCount { get { return files.Count; } }
    public int DirectoryCount { get { return directories.Count; } }
    public string[] DirectoryIdentities { get { return identities.ToArray(); } }
    private NativeOrbitPayloadLease() { }

    public static NativeOrbitPayloadLease Acquire(string root, string[] paths, string[] expectedSha256)
    {
        if (!OperatingSystem.IsWindows() || !Environment.Is64BitProcess)
            throw new PlatformNotSupportedException("Installed payload leases require Windows x64.");
        if (paths == null || expectedSha256 == null || paths.Length < 1 || paths.Length > 4096 || paths.Length != expectedSha256.Length)
            throw new ArgumentException("Bounded exact installed file/hash lists are required.");
        root = LocalPath(root);
        var lease = new NativeOrbitPayloadLease();
        try
        {
            lease.HoldDirectoryPath(root);
            string prefix = Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar;
            var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < paths.Length; i++)
            {
                string path = LocalPath(paths[i]);
                if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || !unique.Add(path))
                    throw new ArgumentException("Installed lease file escapes the root or is duplicated.");
                byte[] expected = Convert.FromHexString(expectedSha256[i]);
                if (expected.Length != 32) throw new ArgumentException("Invalid installed SHA256.");
                lease.HoldDirectoryPath(Path.GetDirectoryName(path));
                SafeFileHandle handle = Open(path, GenericRead, ShareRead);
                try
                {
                    var info = Inspect(handle);
                    if ((info.Attributes & (0x10u | 0x400u)) != 0)
                        throw new IOException("Installed file is a directory or reparse point.");
                    var stream = new FileStream(handle, FileAccess.Read);
                    handle = null; // FileStream now owns the safe handle, until lease disposal.
                    lease.files.Add(stream);
                    byte[] actual = SHA256.HashData(stream);
                    if (!CryptographicOperations.FixedTimeEquals(actual, expected))
                        throw new IOException("Installed file changed before its launch lease: " + path);
                }
                finally { if (handle != null) handle.Dispose(); }
            }
            return lease;
        }
        catch { lease.Dispose(); throw; }
    }

    private static string LocalPath(string path)
    {
        if (String.IsNullOrEmpty(path) || !Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal))
            throw new ArgumentException("Local absolute lease path required.");
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    }

    private void HoldDirectoryPath(string path)
    {
        var pending = new Stack<string>();
        for (var item = new DirectoryInfo(path); item != null; item = item.Parent)
            if (!directoryPaths.Contains(item.FullName)) pending.Push(item.FullName);
        while (pending.Count != 0)
        {
            string directory = pending.Pop();
            if (!directoryPaths.Add(directory)) continue;
            if (directories.Count >= 8192) throw new IOException("Installed directory lease bound exceeded.");
            var handle = Open(directory, ReadAttributes, ShareRead | ShareWrite);
            try
            {
                var info = Inspect(handle);
                if ((info.Attributes & 0x10u) == 0 || (info.Attributes & 0x400u) != 0)
                    throw new IOException("Installed path contains a non-directory or reparse point.");
                identities.Add(directory + "|" + info.VolumeSerial.ToString("X8") + ":" + info.IndexHigh.ToString("X8") + info.IndexLow.ToString("X8"));
                directories.Add(handle);
                handle = null;
            }
            finally { if (handle != null) handle.Dispose(); }
        }
    }

    private static SafeFileHandle Open(string path, uint access, uint share)
    {
        var handle = CreateFileW(path, access, share, IntPtr.Zero, OpenExisting, BackupSemantics | OpenReparsePoint, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            int error = Marshal.GetLastWin32Error(); handle.Dispose();
            throw new Win32Exception(error, "Cannot retain installed payload/path identity: " + path);
        }
        return handle;
    }
    private static FileInformation Inspect(SafeFileHandle handle)
    {
        FileInformation result;
        if (!GetFileInformationByHandle(handle, out result)) throw new Win32Exception(Marshal.GetLastWin32Error());
        return result;
    }
    public void Dispose()
    {
        if (Released) return;
        Exception failure = null;
        foreach (var stream in files) { try { stream.Dispose(); } catch (Exception error) { if (failure == null) failure = error; } }
        for (int i = directories.Count - 1; i >= 0; i--)
            try { directories[i].Dispose(); } catch (Exception error) { if (failure == null) failure = error; }
        if (failure != null) throw new IOException("Installed payload lease release failed.", failure);
        Released = true;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct FileInformation
    {
        public uint Attributes, CreatedLow, CreatedHigh, AccessedLow, AccessedHigh, WrittenLow, WrittenHigh;
        public uint VolumeSerial, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle file, out FileInformation information);
}