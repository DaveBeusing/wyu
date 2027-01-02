using Groundwork.Rendering.D3D12;
using Groundwork.Rendering.UserInterface;
using WorldsYetUnseen.Interface;

namespace WorldsYetUnseen.Client;

/// <summary>Draws the interface inside the picture of the game. Any thread may set its parts. The thread of the panels publishes
/// them about 30 times a second, and the game does it itself before a frame that must fit its camera.</summary>
internal sealed class GameInterface
{
    internal const string Argument = "--game-interface";
    private readonly Lock _gate = new();
    private readonly InterfaceComposer _composer;
    private readonly AlphaDiagnostics? _diagnostics;
    private InterfaceContent _content;
    private InterfacePage _page;
    private D3D12Renderer? _renderer;
    private bool _drawing;
    private bool _failed;
    private bool _silent;

    private GameInterface(InterfaceComposer composer, AlphaDiagnostics? diagnostics) => (_composer, _diagnostics) = (composer, diagnostics);

    internal static bool Requested { get; set; }

    /// <returns>Null when nobody asked for it or when its fonts cannot be read. The present panels then stay.</returns>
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
            return new(new(InterfaceArt.Read(file)), diagnostics);
        }
        catch (Exception error) when (error is InvalidDataException or IOException)
        {
            Report(diagnostics, error.Message);
            return null;
        }
    }

    /// <summary>True from the first renderer on, also between two renderers, where the window keeps its last picture. False
    /// after a failure.</summary>
    internal bool IsDrawing => Volatile.Read(ref _drawing);

    internal ConsoleRoom ConsoleRoom
    {
        get { lock (_gate) return _composer.ConsoleRoom; }
    }

    /// <summary>Shows the words of another screen in place of the display on foot.</summary>
    internal void SetSidebar(string? text) { lock (_gate) _content = _content with { Sidebar = text, Hud = null }; }

    internal void SetHud(in HudFrame frame) { lock (_gate) _content = _content with { Hud = frame, Sidebar = null }; }
    internal void SetReticle(bool visible) { lock (_gate) _content = _content with { Reticle = visible }; }
    internal void SetConsole(ConsoleState? state) { lock (_gate) _content = _content with { Console = state }; }
    internal void SetCompass(in CompassState state) { lock (_gate) _content = _content with { Compass = state }; }

    /// <summary>Draws nothing, for pictures of the world alone.</summary>
    internal void SetSilent(bool silent)
    {
        lock (_gate)
            _silent = silent;
        Publish();
    }

    /// <summary>Instruments take the place of the compass and of the display on foot.</summary>
    internal void SetInstruments(in InstrumentState state)
    {
        lock (_gate)
            _content = state == default ? _content with { Instruments = default } : _content with { Instruments = state, Compass = default, Sidebar = null, Hud = null };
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
    internal void Update(in InterfacePage page, string? performance, InterfaceCost? cost)
    {
        lock (_gate)
        {
            _page = page;
            var known = _content.Performance;
            if (performance != known?.Text || performance is not null && cost != known?.Interface)
                _content = _content with { Performance = performance is null ? null : new(performance, cost) };
            Publish();
        }
    }

    internal void Publish()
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
            return _composer.Compose(_silent ? default : _content, _page);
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
