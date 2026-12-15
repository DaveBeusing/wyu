using System.Globalization;
using System.Text;
using System.Text.Json;
using Groundwork.Voxels;

namespace WorldsYetUnseen.Client;

internal static class WalkingBudgetReceiptProof
{
    internal static void Verify()
    {
        float yaw = (float)(3 * Math.PI / 4);
        var vector = new WalkingBudgetVector(15.998884655538738, 4104.213067580181, 15.998884655538738);
        var view = new WalkingBudgetView(2, 3, new(8, 4104, 8), 4);
        var stamp = new WalkingBudgetStamp(1, 25, 1, 49, 24);
        var data = new WalkingBudgetReceiptData(vector, new(-0d, double.Epsilon, -1e-200), new(1, 0, 0),
            1, 0, yaw, BitConverter.SingleToInt32Bits(yaw), yaw, BitConverter.SingleToInt32Bits(yaw),
            1, Math.Cos(yaw), Math.Sin(yaw), 1, Math.Cos(yaw), Math.Sin(yaw), 2_000_000, 64, stamp, stamp, 25, 24,
            true, new Guid("00112233-4455-6677-8899-aabbccddeeff"), new Guid("10213243-5465-7687-98a9-bacbdcedfe0f"),
            42, 1, 1, 1, new string('a', 64), 4096, 1, new(-1, 127, -1), 4, 64, 47, 64,
            view, 5, 6, view, true, true, true, true, 5, 6);
        using var output = new StringWriter(CultureInfo.InvariantCulture) { NewLine = "\n" };
        bool attempted = false;
        foreach (var status in Enum.GetValues<VolumeQueryStatus>())
            if (status != VolumeQueryStatus.BudgetExceeded)
                Check(!Emit(ref attempted, true, status, data, output), "Nonbudget status emitted a receipt.");
        Check(!Emit(ref attempted, false, VolumeQueryStatus.BudgetExceeded, data, output) &&
            !attempted && output.ToString().Length == 0, "Non-preview capture was not inert.");
        Check(Emit(ref attempted, true, VolumeQueryStatus.BudgetExceeded, data, output), "Eligible receipt was lost.");
        string line = output.ToString();
        Check(!Emit(ref attempted, true, VolumeQueryStatus.BudgetExceeded, data, output) && output.ToString() == line,
            "Repeated budget refusal emitted another receipt.");
        Check(line.StartsWith(WalkingBudgetReceipt.Prefix, StringComparison.Ordinal) &&
            line.Count(value => value == '\n') == 1 && Encoding.UTF8.GetByteCount(line) <= WalkingBudgetReceipt.MaximumLineBytes &&
            !line.Contains('\\') && !line.Contains('/'), "Receipt was unbounded, multiline or contained paths.");
        using (var document = JsonDocument.Parse(line[WalkingBudgetReceipt.Prefix.Length..]))
        {
            var json = document.RootElement;
            Bits(vector.X, json.GetProperty("Position").GetProperty("X").GetDouble());
            Bits(vector.Y, json.GetProperty("Position").GetProperty("Y").GetDouble());
            Bits(vector.Z, json.GetProperty("Position").GetProperty("Z").GetDouble());
            Bits(-0d, json.GetProperty("Velocity").GetProperty("X").GetDouble());
            Bits(double.Epsilon, json.GetProperty("Velocity").GetProperty("Y").GetDouble());
            Bits(-1e-200, json.GetProperty("Velocity").GetProperty("Z").GetDouble());
            Bits(data.FinalForward, json.GetProperty("FinalForward").GetDouble());
            Bits(data.FinalRight, json.GetProperty("FinalRight").GetDouble());
            Check(BitConverter.SingleToInt32Bits(json.GetProperty("Yaw").GetSingle()) == data.YawBits &&
                json.GetProperty("YawBits").GetInt32() == data.YawBits, "Camera yaw lost its exact float bits.");
        }
        using var extremes = new StringWriter(CultureInfo.InvariantCulture);
        Check(WalkingBudgetReceipt.TryWrite(data with { Position = new(double.MaxValue, double.MinValue, double.Epsilon),
            Seed = ulong.MaxValue, SelectionMinimum = new(long.MinValue, long.MaxValue, 0) }, extremes) &&
            Encoding.UTF8.GetByteCount(extremes.ToString()) <= WalkingBudgetReceipt.MaximumLineBytes,
            "Extreme finite scalars exceeded the closed record bound.");
        Check(!WalkingBudgetReceipt.TryWrite(data with { Speed = double.NaN }, output) &&
            !WalkingBudgetReceipt.TryWrite(data with { Yaw = float.PositiveInfinity }, output) &&
            !WalkingBudgetReceipt.TryWrite(data with { ParameterSha256 = "C:/private/path" }, output),
            "Nonfinite or non-hash input reached output.");
        attempted = false;
        using var broken = new BrokenWriter();
        Check(!Emit(ref attempted, true, VolumeQueryStatus.BudgetExceeded, data, broken) && attempted &&
            !Emit(ref attempted, true, VolumeQueryStatus.BudgetExceeded, data, output),
            "Output failure escaped or allowed another lifetime attempt.");
    }

    private static bool Emit(ref bool attempted, bool optedIn, VolumeQueryStatus status,
        in WalkingBudgetReceiptData data, TextWriter output) =>
        WalkingBudgetReceipt.TryClaim(ref attempted, optedIn, status) && WalkingBudgetReceipt.TryWrite(data, output);
    private static void Bits(double expected, double actual) =>
        Check(BitConverter.DoubleToInt64Bits(expected) == BitConverter.DoubleToInt64Bits(actual), "Receipt double bits changed.");
    private static void Check(bool success, string message) { if (!success) throw new InvalidOperationException(message); }
    private sealed class BrokenWriter : TextWriter
    {
        public override Encoding Encoding => Encoding.UTF8;
        public override void WriteLine(string? value) => throw new IOException("Owned stdout failure fixture.");
    }
}
