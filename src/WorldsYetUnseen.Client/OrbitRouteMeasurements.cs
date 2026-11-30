using System.Diagnostics;

namespace WorldsYetUnseen.Client;

// Keep the flight loop free of measurement output. These QPC windows end at
// the observed renderer receipt and can be joined to separately collected ETW.
internal sealed class OrbitRouteMeasurements(Guid world, ulong revision, ProceduralGlobe.MeshMode mode)
{
    internal static readonly bool Enabled = Environment.GetEnvironmentVariable("WYU_ORBIT_ROUTE_MEASURE") == "1";

    // A scripted batch processes at least twelve simulation steps unless it
    // reaches a flight-stage or renderer boundary. The flight caps at 30,000 ticks.
    private readonly Frame[] _frames = new Frame[4096];
    private int _count;

    internal void Record(ProceduralFlightPhase phase, int tick, ulong sequence, ulong presented, ulong epoch,
        int groups, bool horizon, bool textured, long submitted, long observed)
    {
        if (_count == _frames.Length || sequence == 0 || presented != sequence || epoch == 0 ||
            submitted <= 0 || observed < submitted ||
            (_count > 0 && (sequence <= _frames[_count - 1].Sequence || submitted < _frames[_count - 1].Observed)))
            throw new InvalidOperationException("The scripted orbital route did not capture an ordered exact Present receipt.");

        _frames[_count++] = new(phase, tick, sequence, epoch, groups, horizon, textured, submitted, observed);
    }

    internal void Write()
    {
        if (_count == 0)
            throw new InvalidOperationException("No scripted orbital route Present receipts were captured.");

        var pid = Environment.ProcessId;
        Console.WriteLine(FormattableString.Invariant(
            $"ORBIT ROUTE BEGIN {pid} {Stopwatch.Frequency} {world:D} {revision} {mode.ToString().ToLowerInvariant()}"));
        foreach (ref readonly var frame in _frames.AsSpan(0, _count))
        {
            var phase = frame.Phase switch
            {
                ProceduralFlightPhase.Ascent or ProceduralFlightPhase.Injection => "ascent",
                ProceduralFlightPhase.Orbit => "orbit",
                ProceduralFlightPhase.Brake or ProceduralFlightPhase.Descent => "return",
                ProceduralFlightPhase.FinalApproach or ProceduralFlightPhase.Landed => "landing",
                _ => throw new InvalidOperationException("Unknown procedural flight phase."),
            };
            Console.WriteLine(FormattableString.Invariant(
                $"ORBIT ROUTE FRAME {pid} {phase} {frame.Tick} {frame.Sequence} {frame.Epoch} {frame.Groups} {(frame.Horizon ? 1 : 0)} {(frame.Textured ? 1 : 0)} {frame.Submitted} {frame.Observed}"));
        }
        Console.WriteLine(FormattableString.Invariant($"ORBIT ROUTE END {pid} {_count}"));
    }

    private readonly record struct Frame(ProceduralFlightPhase Phase, int Tick, ulong Sequence, ulong Epoch,
        int Groups, bool Horizon, bool Textured, long Submitted, long Observed);
}
