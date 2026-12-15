using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace WorldsYetUnseen.Client;

// The mutation runs on another thread after the real export namespace is pinned.
// Positive controls require this machine to permit the same owned junction mutation.
internal static partial class WorldInspectionNamespaceProof
{
    internal static void Verify(string output, byte[] bytes)
    {
        var root = Path.Combine(output, "namespace-mutation");
        Positive(Path.Combine(root, "unpinned"), null);
        Positive(Path.Combine(root, "old-share3"), 3);
        var candidate = Path.Combine(root, "candidate");
        var reports = Path.Combine(candidate, "Reports");
        var outside = Path.Combine(candidate, "Outside");
        Directory.CreateDirectory(reports); Directory.CreateDirectory(outside);
        using (var pins = new WorldInspectionExportDirectory(reports))
        {
            var result = Task.Run(() => Mutate(reports, outside)).GetAwaiter().GetResult();
            Check(result == "writer-denied:32", "Pinned directory allowed an in-place namespace writer: " + result);
            // Verify denying directory writes still permits real child creation/publication.
            using (var file = pins.Create("fixture.tmp"))
            {
                file.Write(bytes); file.Flush(flushToDisk: true); pins.Publish(file, "fixture.json");
            }
            Check(File.ReadAllBytes(Path.Combine(reports, "fixture.json")).AsSpan().SequenceEqual(bytes), "Pinned export could not publish child bytes.");
            Check(!File.Exists(Path.Combine(outside, "fixture.json")) && !File.Exists(Path.Combine(outside, "probe.txt")), "Export escaped its pinned directory.");
        }
        Console.WriteLine("PASS: concurrent namespace writer denied32; unpinned/share3 mutation controls succeeded; pinned child publication retained.");
    }

    private static void Positive(string root, uint? share)
    {
        var reports = Path.Combine(root, "Reports"); var outside = Path.Combine(root, "Outside");
        Directory.CreateDirectory(reports); Directory.CreateDirectory(outside);
        using var pin = share.HasValue ? Open(reports, 0xA0, share.Value) : null;
        Check(pin is null || !pin.IsInvalid, "Positive namespace pin could not open.");
        var result = Task.Run(() => Mutate(reports, outside)).GetAwaiter().GetResult();
        Check(result == "mutated" && File.ReadAllText(Path.Combine(outside, "probe.txt")) == "owned-control",
            "Namespace mutation positive control was unavailable: " + result);
    }

    private static string Mutate(string directory, string target)
    {
        using var writer = Open(directory, 0x40000000, 7);
        if (writer.IsInvalid) return "writer-denied:" + Marshal.GetLastPInvokeError().ToString(System.Globalization.CultureInfo.InvariantCulture);
        var substitute = Encoding.Unicode.GetBytes("\\??\\" + target);
        var print = Encoding.Unicode.GetBytes(target);
        var buffer = new byte[16 + substitute.Length + 2 + print.Length + 2];
        BitConverter.TryWriteBytes(buffer, 0xA0000003u);
        BitConverter.TryWriteBytes(buffer.AsSpan(4), checked((ushort)(buffer.Length - 8)));
        BitConverter.TryWriteBytes(buffer.AsSpan(10), checked((ushort)substitute.Length));
        BitConverter.TryWriteBytes(buffer.AsSpan(12), checked((ushort)(substitute.Length + 2)));
        BitConverter.TryWriteBytes(buffer.AsSpan(14), checked((ushort)print.Length));
        substitute.CopyTo(buffer, 16); print.CopyTo(buffer, 18 + substitute.Length);
        if (!Control(writer, 0x000900A4, buffer, buffer.Length, IntPtr.Zero, 0, out _, IntPtr.Zero))
            return "mutation-denied:" + Marshal.GetLastPInvokeError().ToString(System.Globalization.CultureInfo.InvariantCulture);
        File.WriteAllText(Path.Combine(directory, "probe.txt"), "owned-control");
        return "mutated";
    }

    private static SafeFileHandle Open(string directory, uint access, uint share) =>
        CreateFile(directory, access, share, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero);
    private static void Check(bool success, string message) { if (!success) throw new InvalidOperationException(message); }
    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);
    [LibraryImport("kernel32.dll", EntryPoint = "DeviceIoControl", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool Control(SafeFileHandle handle, uint code, byte[] input, int inputLength, IntPtr output, int outputLength, out int returned, IntPtr overlapped);
}
