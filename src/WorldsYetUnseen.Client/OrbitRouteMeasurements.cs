using System.Diagnostics;
using System.Globalization;

namespace WorldsYetUnseen.Client;

// Keep the flight loop free of measurement output. These QPC windows end at
// the observed renderer receipt and can be joined to separately collected ETW.
internal sealed class OrbitRouteMeasurements(Guid world, ulong revision, ProceduralGlobe.MeshMode mode, int heldFrames = 0)
{
    internal static readonly bool Enabled = Environment.GetEnvironmentVariable("WYU_ORBIT_ROUTE_MEASURE") == "1";

    // A scripted batch processes at least twelve simulation steps unless it
    // reaches a flight-stage or renderer boundary. The flight caps at 30,000 ticks.
    private readonly int _heldFrames = heldFrames;
    private readonly Frame[] _frames = new Frame[heldFrames == 0 ? 4096 : heldFrames * 3];
    private int _count;

    internal static int ReadHeldFrames()
    {
        var value = Environment.GetEnvironmentVariable("WYU_ORBIT_ROUTE_HOLD_FRAMES");
        if (value is null or "" or "0")
            return 0;
        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var frames) || frames is < 400 or > 1000)
            throw new InvalidOperationException("WYU_ORBIT_ROUTE_HOLD_FRAMES must be a count between 400 and 1000.");
        return frames;
    }

    internal void Record(ProceduralFlightPhase phase, int tick, ulong sequence, ulong presented, ulong epoch,
        int groups, bool horizon, bool textured, long submitted, long observed, string? site = null)
    {
        if (_count == _frames.Length || sequence == 0 || presented != sequence || epoch == 0 ||
            submitted <= 0 || observed < submitted || (_heldFrames != 0) != (site is not null) ||
            (_count > 0 && (sequence <= _frames[_count - 1].Sequence || submitted < _frames[_count - 1].Observed)))
            throw new InvalidOperationException("The scripted orbital route did not capture an ordered exact Present receipt.");

        _frames[_count++] = new(phase, tick, sequence, epoch, groups, horizon, textured, submitted, observed, site);
    }

    internal void Write()
    {
        if (_count == 0)
            throw new InvalidOperationException("No scripted orbital route Present receipts were captured.");

        var pid = Environment.ProcessId;
        var meshMode = mode.ToString().ToLowerInvariant();
        var kind = _heldFrames == 0 ? "ROUTE" : "HOLD";
        if (_heldFrames != 0 && _count != _frames.Length)
            throw new InvalidOperationException("The scripted orbital route missed a stationary sampling site.");
        Console.WriteLine(_heldFrames == 0
            ? FormattableString.Invariant($"ORBIT ROUTE BEGIN {pid} {Stopwatch.Frequency} {world:D} {revision} {meshMode}")
            : FormattableString.Invariant($"ORBIT HOLD BEGIN {pid} {Stopwatch.Frequency} {world:D} {revision} {meshMode} {_heldFrames}"));
        foreach (ref readonly var frame in _frames.AsSpan(0, _count))
        {
            var phase = frame.Site ?? (frame.Phase switch
            {
                ProceduralFlightPhase.Ascent or ProceduralFlightPhase.Injection => "ascent",
                ProceduralFlightPhase.Orbit => "orbit",
                ProceduralFlightPhase.Brake or ProceduralFlightPhase.Descent => "return",
                ProceduralFlightPhase.FinalApproach or ProceduralFlightPhase.Landed => "landing",
                _ => throw new InvalidOperationException("Unknown procedural flight phase."),
            });
            Console.WriteLine(FormattableString.Invariant(
                $"ORBIT {kind} FRAME {pid} {phase} {frame.Tick} {frame.Sequence} {frame.Epoch} {frame.Groups} {(frame.Horizon ? 1 : 0)} {(frame.Textured ? 1 : 0)} {frame.Submitted} {frame.Observed}"));
        }
        Console.WriteLine(FormattableString.Invariant($"ORBIT {kind} END {pid} {_count}"));
    }

    private readonly record struct Frame(ProceduralFlightPhase Phase, int Tick, ulong Sequence, ulong Epoch,
        int Groups, bool Horizon, bool Textured, long Submitted, long Observed, string? Site);
}
