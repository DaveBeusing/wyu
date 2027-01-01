using Groundwork.Rendering;
using Groundwork.Rendering.D3D12;

namespace WorldsYetUnseen.Client;

// The renderer fades in every new cell. A tree that changes between the near placement and the hills gets a new cell
// too, and so does ground that was placed again after an edit. Those props were just visible, so they must not fade.
internal sealed partial class ReferenceProps
{
    // Together with the reveal of a landing (0.66 s) every prop is complete within one second.
    internal static readonly D3D12PropFade GameFade = new(TimeSpan.FromMilliseconds(250), 0.15f);
    private static readonly bool ReportsPeakDraws = Environment.GetEnvironmentVariable("WYU_WP16_DRAW_PEAK") == "1";

    /// <summary>How props appear and disappear. The default shows and hides them at once.</summary>
    internal D3D12PropFade Fade { get; init; }

    // Near cells whose props were staged and not given up since. An edit hides them only until their next sample.
    private readonly HashSet<PropCellKey> _nearShown = [];
    // Hill groups that take over props of near cells which the window has just left.
    private readonly HashSet<PropCellKey> _leavingNear = [];
    private int _peakDraws, _peakShadowInstances;

    private void ForgetShown()
    {
        _nearShown.Clear();
        _leavingNear.Clear();
    }

    private void LeaveNear(PropCellKey[] coverage)
    {
        var kept = coverage.ToHashSet();
        foreach (var key in _nearShown)
        {
            if (kept.Contains(key))
                continue;
            _nearShown.Remove(key);
            if (distant)
                _leavingNear.Add(DistantGroup(key));
        }
    }

    private void ShowNear(PropCellKey key, bool shown)
    {
        if (shown)
            _nearShown.Add(key);
        else
            _nearShown.Remove(key);
    }

    private bool FadesInNear(PropCellKey key) => !_nearShown.Contains(key) && !StandsOnHills(key);

    private bool StandsOnHills(PropCellKey key)
    {
        if (!distant || !_distantStaged.TryGetValue(DistantGroup(key), out var group))
            return false;
        var member = DistantMember(key);
        foreach (ref readonly var prop in group.Placements.AsSpan())
            if (prop.Ordinal / Candidates == member)
                return true;
        return false;
    }

    // The edge of the window can cross a cell. Its props pass to the hills while the near cell stays in use.
    private bool StoodNear(DistantCell group)
    {
        foreach (ref readonly var prop in group.Placements.AsSpan())
            if (_nearShown.Contains(DistantMemberCell(group.Key, prop.Ordinal / Candidates)))
                return true;
        return false;
    }

    // Fading cells need their own draws. The renderer drops the fade above 2,048 fading runs.
    private void ReportPeakDraws()
    {
        if (!ReportsPeakDraws)
            return;
        var frame = Read();
        if (frame.ShadowInstances > _peakShadowInstances)
        {
            _peakShadowInstances = frame.ShadowInstances;
            Console.WriteLine($"WP16 most prop shadows so far: {frame.ShadowInstances} in {frame.ShadowDraws} draws.");
        }
        if (frame.Draws <= _peakDraws)
            return;
        _peakDraws = frame.Draws;
        Console.WriteLine($"WP16 most prop draws so far: {frame.Draws} for {frame.Instances} props, landing={_reveal is not null}.");
    }
}
