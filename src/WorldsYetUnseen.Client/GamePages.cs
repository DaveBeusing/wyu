using Groundwork.Core;
using WorldsYetUnseen.Interface;

namespace WorldsYetUnseen.Client;

/// <summary>Draws the page of a menu inside the picture of the game.</summary>
internal interface IPageView
{
    bool HasFailed { get; }
    InterfacePage Page { get; }
    void SetMenu(MenuState? state);
    void Publish();
}

/// <summary>Input and picture of the pages that open inside a world: pack, workbench and waypoints. The interface of the game
/// draws them and gives them the mouse. Without it, or after it failed, they stay words in the side panel with keys only.</summary>
/// <param name="panel">Shows words in the side panel. Null gives the place back to the game.</param>
/// <param name="mirror">Keeps the words of a drawn page readable for scripts.</param>
/// <param name="typing">Turns the typed characters of the window on and off.</param>
internal sealed class GamePages(IPageView? drawn, Action<string?> panel, Action<string?> mirror, Action<bool> typing)
{
    // The side panel has no mouse. Its room only sets how far Page Up and Page Down go.
    private static readonly InterfacePage PanelRoom = InterfacePage.Fit(1920, 1080);
    private readonly MenuEvents _events = new();
    private (MenuState State, bool IsDrawn)? _shown;
    private bool _typing;

    private IPageView? Drawn => drawn is { HasFailed: false } ? drawn : null;

    /// <summary>The place that the next page fills.</summary>
    internal InterfacePage Room => Drawn?.Page ?? PanelRoom;

    /// <param name="text">True while the page asks for a text.</param>
    internal MenuEvent[] Read(InputSnapshot input, bool text = false) => Drawn is null ? MenuKeys.Read(input, text) : _events.Read(input);

    /// <summary>True when input was lost, so that nothing of it counts. Only a drawn page has held buttons that a lost focus ends.</summary>
    internal bool IsInterrupted(InputSnapshot input) => Drawn is null ? input.TransitionLoss : MenuEvents.IsInterrupted(input);

    internal void Show(MenuState state, string words, bool text = false)
    {
        var target = Drawn;
        if (_typing != (text && target is not null))
            typing(_typing = !_typing);
        // A notice may have taken the place of the words since the last call, so they are always set again.
        var unchanged = _shown is { } shown && ReferenceEquals(shown.State, state) && shown.IsDrawn;
        _shown = (state, target is not null);
        if (target is null)
        {
            panel(words);
            return;
        }
        mirror(words);
        if (unchanged)
            return;
        target.SetMenu(state);
        target.Publish();
    }

    /// <summary>Gives the picture back to the game. Does nothing when no page is open.</summary>
    internal void Close()
    {
        if (_shown is null)
            return;
        _shown = null;
        if (_typing)
            typing(_typing = false);
        panel(null);
        drawn?.SetMenu(null);
        drawn?.Publish();
    }
}
