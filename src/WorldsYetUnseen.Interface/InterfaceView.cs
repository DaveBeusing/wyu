using System.Text;

namespace WorldsYetUnseen.Interface;

/// <summary>A view without its type of state, for hosts, previews and tests.</summary>
public interface IInterfaceView
{
    /// <summary>Everything to draw, in units of the last page.</summary>
    ReadOnlySpan<Mark> Marks { get; }

    /// <summary>The same content as plain text, one fact per line and an empty line between sections. Scripts read it, and so do the present panels.</summary>
    string Mirror { get; }

    /// <summary>Grows with every change, so a host knows when to send the marks again.</summary>
    int Revision { get; }
}

/// <summary>
/// Turns an immutable state into marks and text. The same state on the same page does no work and allocates nothing.
/// </summary>
/// <typeparam name="TState">A record, or another type that compares by value.</typeparam>
public abstract class InterfaceView<TState>(ITextMeasure measure) : IInterfaceView where TState : IEquatable<TState>
{
    private readonly Sketch _sketch = new(measure);
    private readonly StringBuilder _text = new();
    private TState? _state;
    private InterfacePage _page;
    private bool _drawn;
    private string? _mirror;

    public ReadOnlySpan<Mark> Marks => _sketch.Marks;
    // A view that moves with the camera changes in every frame, but few ask for its text.
    public string Mirror
    {
        get
        {
            if (_mirror is not null || !_drawn)
                return _mirror ?? "";
            _text.Clear();
            Describe(_state!, _text);
            return _mirror = _text.ToString().TrimEnd();
        }
    }

    public int Revision { get; private set; }

    /// <returns>False when nothing changed.</returns>
    public bool Update(TState state, in InterfacePage page)
    {
        // ThrowIfNull would box a struct in every frame.
        if (state is null)
            throw new ArgumentNullException(nameof(state));
        var sameState = _drawn && state.Equals(_state);
        if (sameState && page == _page)
            return false;
        // An error in a view must not leave its half drawing behind as if it were current.
        _drawn = false;
        _sketch.Clear();
        Draw(state, page, _sketch);
        if (!sameState)
            _mirror = null;
        (_state, _page, _drawn) = (state, page, true);
        Revision++;
        return true;
    }

    protected abstract void Draw(TState state, in InterfacePage page, Sketch sketch);

    /// <summary>Writes the content without places and colors. Everything that a color says must be in words here.</summary>
    protected abstract void Describe(TState state, StringBuilder text);
}
