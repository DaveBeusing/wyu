using WorldsYetUnseen.Interface;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    /// <summary>The instruments of the last frame. Empty on foot.</summary>
    private InstrumentState _instruments;

    private void ShowInstruments(in InstrumentState state)
    {
        _instruments = state;
        if (overlay is not null)
            overlay.Menu = InstrumentText.Sidebar(state);
    }

    /// <summary>Takes the instruments away when their vehicle is left, also after an error.</summary>
    private readonly struct InstrumentScope(VolumeExploration owner) : IDisposable
    {
        public void Dispose() => owner._instruments = default;
    }
}
