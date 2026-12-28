namespace WorldsYetUnseen.Client;

// Owns successful publication, not just successful painting. Called once per overlay tick.
internal sealed class ConsolePublication<T>(Func<T, bool> draw, Func<T, int> publishText,
    Func<int> getLastError, Action show, Action<int> reportFailure) where T : struct, IEquatable<T>
{
    private T? _published;
    private bool _visible;
    private bool _failureReported;

    internal bool IsVisible => _visible;

    internal void Update(T layout)
    {
        if (_published is T published && published.Equals(layout))
            return;
        // A failed attempt can already have changed the pixels. Even returning to the
        // previous successful value must paint and publish again.
        _published = null;
        if (!draw(layout))
            return;
        if (publishText(layout) == 0)
        {
            // Read immediately, before reporting or another native operation. A successful
            // native BOOL does not make any leftover last-error value meaningful.
            var error = getLastError();
            if (!_failureReported)
            {
                _failureReported = true;
                reportFailure(error);
            }
            return;
        }
        if (!_visible)
        {
            show();
            _visible = true;
        }
        _published = layout;
        _failureReported = false;
    }

    internal void Reset()
    {
        _published = null;
        _visible = false;
        _failureReported = false;
    }
}
