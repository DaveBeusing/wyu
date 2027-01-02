using System.Diagnostics;
using Groundwork.Rendering.D3D12;
using Groundwork.Rendering.UserInterface;
using WorldsYetUnseen.Interface;

namespace WorldsYetUnseen.Client;

/// <summary>Draws the interface inside the picture of the game. Any thread may set its parts. The thread of the panels publishes
/// them about 30 times a second, and the game does it itself before a frame that must fit its camera.</summary>
internal sealed class GameInterface : IPageView
{
    /// <summary>Keeps the earlier text panels over the window.</summary>
    internal const string PanelsArgument = "--text-panels";
    // It asked for this interface before that became the standard. Shortcuts may still have it.
    private const string FormerArgument = "--game-interface";
    private readonly Lock _gate = new();
    private readonly InterfaceComposer _composer;
    private readonly AlphaDiagnostics? _diagnostics;
    private InterfaceContent _content;
    private InterfacePage _page;
    private D3D12Renderer? _renderer;
    private InterfaceSettings _look = InterfaceSettings.Standard;
    private bool _drawing;
    private bool _failed;

    private GameInterface(InterfaceComposer composer, AlphaDiagnostics? diagnostics) => (_composer, _diagnostics) = (composer, diagnostics);

    /// <summary>True in the game. Proofs leave it out, so their measurements stay comparable, and so does a player who wants the
    /// panels.</summary>
    internal static bool Requested { get; set; }

    /// <summary>Removes the arguments of the interface, so that the modes of the game see only their own.</summary>
    /// <returns>Whether the player wants the text panels.</returns>
    internal static bool TakePanelsArgument(ref string[] args)
    {
        var panels = args.Contains(PanelsArgument, StringComparer.Ordinal);
        args = [.. args.Where(static value => value is not (PanelsArgument or FormerArgument))];
        return panels;
    }

    /// <returns>Null when the player wants the panels or when its fonts cannot be read. The present panels then stay.</returns>
    internal static GameInterface? TryCreate(AlphaDiagnostics? diagnostics)
    {
        if (!Requested)
            return null;
        try
        {
            using var stream = typeof(GameInterface).Assembly.GetManifestResourceStream("Interface.gwui")
                ?? throw new InvalidDataException("The fonts of the interface are missing.");
            var file = new byte[stream.Length];
            stream.ReadExactly(file);
            var art = InterfaceArt.Read(file);
            _ = Task.Run(() => WarmUp(art, diagnostics));
            return new(new(art), diagnostics);
        }
        catch (Exception error) when (error is InvalidDataException or IOException)
        {
            Report(diagnostics, error.Message);
            return null;
        }
    }

    // Only the time of the first drawings depends on it. A fault in a screen shows again when the game draws it.
    private static void WarmUp(InterfaceArt art, AlphaDiagnostics? diagnostics)
    {
        try { InterfaceWarmUp.Run(art); }
        catch (Exception error) { diagnostics?.Write("interface-warm-up", error.ToString()); }
    }

    /// <summary>True from the first renderer on, also between two renderers, where the window keeps its last picture. False
    /// after a failure.</summary>
    internal bool IsDrawing => Volatile.Read(ref _drawing);

    /// <summary>True after a failure or a refusal. The present panels stay for the rest of the session.</summary>
    public bool HasFailed { get { lock (_gate) return _failed; } }

    internal ConsoleRoom ConsoleRoom
    {
        get { lock (_gate) return _composer.ConsoleRoom; }
    }

    /// <summary>Shows the words of another screen in place of the display on foot.</summary>
    internal void SetSidebar(string? text) { lock (_gate) _content = _content with { Sidebar = text, Hud = null }; }

    internal void SetHud(in HudFrame frame) { lock (_gate) _content = _content with { Hud = frame, Sidebar = null }; }
    /// <summary>A page of a menu, or null to show the game again.</summary>
    public void SetMenu(MenuState? state) { lock (_gate) _content = _content with { Menu = state }; }
    /// <summary>Covers the window until a world is there, or null to show it.</summary>
    internal void SetLoading(LoadingState? state) { lock (_gate) _content = _content with { Loading = state }; }
    internal void SetReticle(bool visible) { lock (_gate) _content = _content with { Reticle = visible }; }
    internal void SetConsole(ConsoleState? state) { lock (_gate) _content = _content with { Console = state }; }
    internal void SetCompass(in CompassState state) { lock (_gate) _content = _content with { Compass = state }; }

    /// <summary>The look from the settings. It shows with the next <see cref="Update"/>.</summary>
    internal InterfaceSettings Look
    {
        get => Volatile.Read(ref _look);
        set => Volatile.Write(ref _look, value);
    }

    /// <summary>The page of the last picture, which the places of the mouse belong to. Before the first one, a usual window.</summary>
    public InterfacePage Page
    {
        get { lock (_gate) return _page == default ? InterfacePage.Fit(1280, 720) : _page; }
    }

    /// <summary>Instruments take the place of the compass and of the display on foot.</summary>
    internal void SetInstruments(in InstrumentState state)
    {
        lock (_gate)
            _content = _content with { Instruments = state, Compass = default, Sidebar = null, Hud = null };
    }

    /// <summary>A new renderer shows the present interface from its first frame on.</summary>
    internal void Attach(D3D12Renderer renderer)
    {
        lock (_gate)
        {
            if (_failed)
                return;
            _renderer = renderer;
            Compose();
            _renderer?.SetUserInterface(_composer.List);
            Volatile.Write(ref _drawing, !_failed);
        }
    }

    internal void Detach()
    {
        lock (_gate)
            _renderer = null;
    }

    /// <summary>Takes over the size of the window and the diagnostics, and publishes.</summary>
    /// <param name="displayScale">Windows scaling, 1 for 100 %.</param>
    internal void Update(int width, int height, float displayScale, string? performance, InterfaceCost? cost)
    {
        var look = Look;
        var page = InterfacePage.Fit(width, height, displayScale, look.Size / 100f, look.HighContrast, look.Opacity);
        lock (_gate)
        {
            _page = page;
            var known = _content.Performance;
            if (performance != known?.Text || performance is not null && cost != known?.Interface)
                _content = _content with { Performance = performance is null ? null : new(performance, cost) };
            Publish();
        }
    }

    public void Publish()
    {
        lock (_gate)
        {
            if (_renderer is not { } renderer)
                return;
            if (renderer.UserInterfaceUnavailable)
                Fail("The graphics device cannot draw the interface.");
            else if (Compose())
                renderer.SetUserInterface(_composer.List);
        }
    }

    private bool Compose()
    {
        // The size of the window is not known before the first update.
        if (_page == default)
            return false;
        try
        {
            _content = InterfaceScreens.Latest(_content);
            var started = Stopwatch.GetTimestamp();
            var changed = _composer.Compose(_content, _page);
            if (changed)
                InterfaceTimes.Requested?.Add(started, _composer.List?.Count ?? 0, InterfaceScreens.HasScreen(_content));
            return changed;
        }
        catch (Exception error)
        {
            // A fault of the interface must never stop the game. The present panels return.
            Fail(error.ToString());
            return false;
        }
    }

    /// <summary>Keeps the present panels for the whole session.</summary>
    internal void Refuse(string reason)
    {
        lock (_gate)
            Fail(reason);
    }

    private void Fail(string reason)
    {
        _failed = true;
        _renderer?.SetUserInterface(null);
        _renderer = null;
        Volatile.Write(ref _drawing, false);
        Report(_diagnostics, reason);
    }

    private static void Report(AlphaDiagnostics? diagnostics, string reason)
    {
        diagnostics?.Write("interface-fallback", reason);
        Console.Error.WriteLine($"The game shows its separate panels instead of the new interface. {reason}");
    }
}
