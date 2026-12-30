namespace WorldsYetUnseen.PlayCheck;

/// <summary>Notices when a person uses the computer, so a run can stop at once.
/// A mouse jiggler is tolerated: at most 8 pixels, about once a minute.</summary>
internal sealed class InputGuard
{
    internal const int JigglePixels = 8;
    private const long JiggleSpacing = 55_000, PulseLength = 400;
    private const int PulseEvents = 5;
    private uint _seen;
    private (int X, int Y) _quiet;
    private long _pulse = long.MinValue / 2;
    private int _events;

    internal InputGuard(uint lastInput, (int X, int Y) cursor) => (_seen, _quiet) = (lastInput, cursor);

    internal string? Foreign { get; private set; }

    /// <param name="now">Milliseconds of a steady clock.</param>
    /// <param name="lastInput">Tick of the last input that Windows saw.</param>
    /// <param name="keyDown">A key or mouse button is held on the device.</param>
    /// <param name="own">This tool moved or clicked the mouse a moment ago.</param>
    /// <param name="centred">The cursor is where the game puts it while the player looks around.</param>
    internal void Observe(long now, uint lastInput, bool keyDown, (int X, int Y) cursor, bool own, bool centred)
    {
        if (Foreign is not null)
            return;
        if (own)
        {
            (_seen, _quiet) = (lastInput, cursor);
            return;
        }
        if (keyDown)
            Foreign = "key or button";
        else if (lastInput == _seen)
            _quiet = cursor;
        else
        {
            _seen = lastInput;
            if (!centred && (Math.Abs(cursor.X - _quiet.X) > JigglePixels || Math.Abs(cursor.Y - _quiet.Y) > JigglePixels))
                Foreign = "large mouse movement";
            else if (now - _pulse <= PulseLength)
                Foreign = ++_events > PulseEvents ? "long mouse movement" : null;
            else if (now - _pulse < JiggleSpacing)
                Foreign = "repeated mouse movement";
            else
                (_pulse, _events) = (now, 1);
        }
    }
}
