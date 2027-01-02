using WorldsYetUnseen.Interface;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    /// <summary>Shows the instruments of the next frame.</summary>
    private void ShowInstruments(in InstrumentState state)
    {
        if (overlay is null)
            return;
        overlay.Mirror = InstrumentText.Sidebar(state);
        overlay.Interface?.SetInstruments(state);
        overlay.Interface?.Publish();
    }

    private void HideInstruments()
    {
        if (overlay is null)
            return;
        overlay.Mirror = null;
        overlay.Interface?.SetInstruments(default);
        overlay.Interface?.Publish();
    }

    /// <summary>Takes the instruments away when their vehicle is left, also after an error.</summary>
    private readonly struct InstrumentScope(AlphaOverlay? overlay) : IDisposable
    {
        public void Dispose() => overlay?.Interface?.SetInstruments(default);
    }
}
