using Groundwork.Core;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using WorldsYetUnseen.Interface;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    private readonly WorkbenchScreen _workbench = new();
    private (MenuState? State, KeyBindings Keys, string Text) _workbenchShown;

    private void OpenWorkbench(uint id)
    {
        _workbench.Open(id);
        ShowWorkbench();
    }

    private async Task HandleWorkbenchAsync(VolumeStreamingCoordinator terrain, InputSnapshot input, CancellationToken token)
    {
        if (_workbench.Handle(MenuKeys.Read(input), Keys, input.TransitionLoss) is { } command && ReadInventory() is { } current &&
            current.Power.TryGetDevice(_workbench.Device, out var bench))
        {
            var (change, message) = command.Action switch
            {
                WorkbenchAction.Order => DeviceWork.Order(current.Power, current.Items, bench, command.Recipe),
                WorkbenchAction.Take => DeviceWork.Use(current.Power, current.Items, bench, take: true),
                WorkbenchAction.Cancel => DeviceWork.CancelOrder(current.Power, current.Items, bench),
                _ => DeviceWork.FitModule(current.Power, current.Items, command.Recipe),
            };
            _workbench.Tell((await CommitDeviceAsync(terrain, current, change, message, token).ConfigureAwait(false)).Message);
        }
        ShowWorkbench();
    }

    private void ShowWorkbench()
    {
        if (ReadInventory() is not { } current || !current.Power.TryGetDevice(_workbench.Device, out _))
            _workbench.Close();
        else
        {
            var state = _workbench.Show(current.Power, current.Items, Keys, PanelRoom);
            if (!ReferenceEquals(state, _workbenchShown.State) || Keys != _workbenchShown.Keys)
                _workbenchShown = (state, Keys, WorkbenchScreen.Panel(state, Keys));
        }
        if (overlay is not null)
            overlay.Menu = _workbench.Device == 0 ? null : _workbenchShown.Text;
    }

    /// <summary>Commits what a device and the inventory exchange.</summary>
    private async Task<(bool Done, string Message)> CommitDeviceAsync(VolumeStreamingCoordinator terrain, CaveInventory current, PowerChange? change, string message, CancellationToken token)
    {
        if (change is not { } applied)
            return (false, message);
        return await CommitStateAsync(terrain, current, current with { Power = applied.Power, Items = applied.Inventory, OreApproval = null }, token).ConfigureAwait(false)
            ? (true, message) : (false, "The change was held. Nothing changed. Try again.");
    }
}
