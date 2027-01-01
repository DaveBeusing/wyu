namespace WorldsYetUnseen.Client;

/// <summary>A hint confirms or explains. A warning names something that did not work or needs care. An error means that
/// something failed or that health is lost.</summary>
internal enum HudSeverity { Hint, Warning, Error }

/// <summary>What a notice is about. A newer notice replaces an older one about the same thing.</summary>
internal enum HudTopic { General, Terrain, Scan, Movement, Save, Autosave, Life, Device, Power, Build, Flight }

/// <param name="Number">Counts all notices. A higher one is newer.</param>
/// <param name="Text">The whole notice.</param>
/// <param name="Reason">The text without the next step.</param>
/// <param name="Step">What the player can do, or null.</param>
/// <param name="Until">Time in milliseconds at which it ends.</param>
internal sealed record HudNotice(long Number, HudTopic Topic, HudSeverity Severity, string Text, string Reason, string? Step, long Until);

/// <summary>The active notices, at most one for each topic. The caller gives the time in milliseconds.</summary>
internal sealed class HudNotices
{
    internal const int Shown = 3;
    internal const int LifetimeMilliseconds = 4_500;
    internal const string NoStep = "";
    private readonly HudNotice?[] _active = new HudNotice?[Enum.GetValues<HudTopic>().Length];
    private HudNotice? _latest;
    private HudList<HudNotice> _ranked;
    private long _rankedUntil = long.MaxValue;
    private long _number;

    internal HudNotice? Latest(long now) => _latest is { } latest && now < latest.Until ? latest : null;

    /// <summary>Adds a notice. Repeating the newest one changes nothing, also not its end. Repeating an older one makes it the newest.</summary>
    /// <param name="step">What the player can do, as the end of the text. Without this value it is the last sentence or line of a
    /// warning or an error, and <see cref="NoStep"/> says that there is none. Words that do not end the text count as none.</param>
    internal void Raise(string text, HudTopic topic, HudSeverity severity, long now, string? step = null)
    {
        if (Latest(now) is { } latest && latest.Text == text)
            return;
        for (var index = 0; index < _active.Length; index++)
            if (_active[index]?.Text == text)
                _active[index] = null;
        var split = step is null ? severity == HudSeverity.Hint ? 0 : FindStep(text)
            : step.Length > 0 && text.EndsWith(step, StringComparison.Ordinal) ? text.Length - step.Length : 0;
        _latest = _active[(int)topic] = new(++_number, topic, severity, text, split == 0 ? text : text[..split].TrimEnd(),
            split == 0 ? null : text[split..], now + LifetimeMilliseconds);
        Rank(now);
    }

    /// <summary>The most important notices first, and of equal ones the newest first.</summary>
    internal HudList<HudNotice> Read(long now)
    {
        if (now >= _rankedUntil)
            Rank(now);
        return _ranked;
    }

    internal void Clear()
    {
        Array.Clear(_active);
        _latest = null;
        _ranked = default;
        _rankedUntil = long.MaxValue;
    }

    private void Rank(long now)
    {
        _rankedUntil = long.MaxValue;
        for (var index = 0; index < _active.Length; index++)
        {
            if (_active[index] is not { } notice)
                continue;
            if (now >= notice.Until)
                _active[index] = null;
            else
                _rankedUntil = Math.Min(_rankedUntil, notice.Until);
        }
        _ranked = new([.. _active.OfType<HudNotice>().OrderByDescending(static notice => notice.Severity)
            .ThenByDescending(static notice => notice.Number).Take(Shown)]);
    }

    /// <summary>Start of the last sentence or line, or 0 when there is only one.</summary>
    private static int FindStep(string text)
    {
        for (var index = text.Length - 2; index > 0; index--)
            if (text[index] == '\n' || text[index] == ' ' && text[index - 1] == '.')
                return index + 1;
        return 0;
    }
}
