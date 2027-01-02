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
}
