using System.Runtime.InteropServices;
using Groundwork.Rendering.UserInterface;
using WorldsYetUnseen.Interface;

namespace WorldsYetUnseen.Client;

/// <summary>Everything that the interface shows in one frame. Null and default parts are not visible.</summary>
internal readonly record struct InterfaceContent(string? Sidebar = null, PerformanceState? Performance = null, ConsoleState? Console = null,
    bool Reticle = false, InstrumentState Instruments = default, CompassState Compass = default, HudFrame? Hud = null, MenuState? Menu = null, LoadingState? Loading = null);

/// <summary>Draws all visible views into one list for the engine. Without a change it does no work. One instance belongs to one thread at a time.</summary>
internal sealed class InterfaceComposer
{
    private readonly InterfaceDrawing _drawing;
    private readonly CompassView _compass;
    private readonly InstrumentView _instruments;
    private readonly HudView _hud;
    private readonly ReticleView _reticle;
    private readonly PerformanceView _performance;
    private readonly SidebarView _sidebar;
    private readonly ConsoleView _console;
    private readonly MenuView _menu;
    private readonly LoadingView _loading;
    private readonly Dictionary<IInterfaceView, Layer> _layers = [];
    private InterfaceContent _content;
    private InterfacePage _page;

    internal InterfaceComposer(InterfaceArt art)
    {
        _drawing = new(art);
        _compass = new(_drawing);
        _instruments = new(_drawing);
        _hud = new(_drawing);
        _reticle = new(_drawing);
        _performance = new(_drawing);
        _sidebar = new(_drawing);
        _console = new(_drawing);
        _menu = new(_drawing);
        _loading = new(_drawing);
    }

    /// <summary>The last picture, or null while nothing is visible.</summary>
    internal InterfaceList? List { get; private set; }

    /// <summary>How far the open console can scroll.</summary>
    internal ConsoleRoom ConsoleRoom => _console.Room;

    /// <returns>True when <see cref="List"/> is new.</returns>
    internal bool Compose(in InterfaceContent content, in InterfacePage page)
    {
        if (content == _content && page == _page)
            return false;
        _drawing.Begin();
        var count = 0;
        // The console covers the page and takes all keys, so nothing else stays beside it.
        if (content.Console is { } console)
            Add(_console, console, page);
        // There is no world to see yet.
        else if (content.Loading is { } loading)
            Add(_loading, loading, page);
        // A menu stops the game, and its page needs the place of everything else.
        else if (content.Menu is { } menu)
            Add(_menu, menu, page);
        else
        {
            // On a small page the diagnostics need the place of the compass.
            var compass = content.Compass;
            if (content.Performance is { } facts && compass.IsVisible)
            {
                _performance.Update(facts, page);
                var common = _performance.Marks[0].Box.Intersect(CompassView.Area(page));
                if (common is { Width: > 0, Height: > 0 })
                    compass = default;
            }
            // In a small window both need the same place. What the game says to the player stays on top.
            if (content.Performance is { } performance)
                Add(_performance, performance, page);
            Add(_compass, compass, page);
            Add(_instruments, content.Instruments, page);
            if (content.Hud is { } hud)
                Add(_hud, hud, page);
            else
                Add(_reticle, content.Reticle, page);
            if (content.Sidebar is { Length: > 0 } text)
                Add(_sidebar, new(text, compass.IsVisible), page);
        }
        List = count == 0 ? null : _drawing.CreateList();
        (_content, _page) = (content, page);
        return true;

        void Add<TState>(InterfaceView<TState> view, TState state, in InterfacePage page) where TState : IEquatable<TState>
        {
            view.Update(state, page);
            count += view.Marks.Length;
            ref var layer = ref CollectionsMarshal.GetValueRefOrAddDefault(_layers, view, out _);
            // Most pictures change only the compass. Text that stays the same is not set again.
            if (layer.Quads is { } quads && layer.Revision == view.Revision)
            {
                _drawing.Add(quads.AsSpan(0, layer.Count));
                return;
            }
            var start = _drawing.Count;
            _drawing.Add(view.Marks, page.Scale);
            layer.Keep(_drawing.From(start), view.Revision);
        }
    }

    /// <summary>The quads of one view from its last change. A page with another scale is a change too.</summary>
    private struct Layer
    {
        internal InterfaceQuad[]? Quads { get; private set; }
        internal int Count { get; private set; }
        internal int Revision { get; private set; }

        internal void Keep(ReadOnlySpan<InterfaceQuad> quads, int revision)
        {
            if (Quads is null || Quads.Length < quads.Length)
                Quads = new InterfaceQuad[Math.Max(quads.Length, 2 * (Quads?.Length ?? 0))];
            quads.CopyTo(Quads);
            (Count, Revision) = (quads.Length, revision);
        }
    }
}
