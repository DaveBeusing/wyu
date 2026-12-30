using System.Text;
using Groundwork.Core;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    /// <summary>The workbench whose recipes are open, or zero.</summary>
    private uint _workbench;
    private int _workbenchRow;
    private string? _workbenchFeedback;

    private void OpenWorkbench(uint id)
    {
        _workbench = id;
        _workbenchFeedback = null;
        ShowWorkbench();
    }

    private async Task HandleWorkbenchAsync(VolumeStreamingCoordinator terrain, InputSnapshot input, CancellationToken token)
    {
        if (Keys.Pressed(input, GameKey.UseDevice) || PrototypeMenu.Pressed(input, InputControl.Escape))
        {
            _workbench = 0;
            if (overlay is not null)
                overlay.Menu = null;
            return;
        }
        if (ReadInventory() is not { } current || !current.Power.TryGetDevice(_workbench, out var device))
            return;
        if (PrototypeMenu.Pressed(input, InputControl.Up) || PrototypeMenu.Pressed(input, InputControl.Down))
            _workbenchRow = Math.Clamp(_workbenchRow + (PrototypeMenu.Pressed(input, InputControl.Up) ? -1 : 1), 0, WorkbenchRecipes.All.Length - 1);

        (PowerChange? Change, string Message)? action = null;
        if (PrototypeMenu.Pressed(input, InputControl.Enter) || PrototypeMenu.Pressed(input, InputControl.NumpadEnter))
            action = OrderPiece(current, device, WorkbenchRecipes.All[_workbenchRow]);
        else if (Keys.Pressed(input, GameKey.TakePieces))
            action = UsePowerDevice(current, device, take: true);
        else if (Keys.Pressed(input, GameKey.CancelOrder))
            action = CancelOrder(current, device);
        else if (Keys.Pressed(input, GameKey.FitModule))
            action = FitModule(current, WorkbenchRecipes.All[_workbenchRow]);
        if (action is { } chosen)
        {
            _workbenchFeedback = chosen.Change is not { } applied || await CommitPowerAsync(terrain, current,
                current with { Power = applied.Power, Items = applied.Inventory, OreApproval = null }, token).ConfigureAwait(false)
                ? chosen.Message : "The change was held. Nothing changed. Try again.";
        }
        ShowWorkbench();
    }

    private void ShowWorkbench()
    {
        if (overlay is not null && ReadInventory() is { } current && current.Power.TryGetDevice(_workbench, out var device))
            overlay.Menu = WorkbenchMenu(current, device, _workbenchRow, _workbenchFeedback, Keys);
    }

    internal static (PowerChange? Change, string Message) OrderPiece(CaveInventory current, PowerDevice device, WorkbenchRecipe recipe)
    {
        var ordered = WorkbenchOperations.Order(current.Power, current.Items, device.Id, recipe, 1);
        return ordered.Status switch
        {
            PowerChangeStatus.Applied => (ordered, $"{Name(recipe)} ordered."),
            PowerChangeStatus.MissingMaterial => (null, "You do not carry enough material."),
            PowerChangeStatus.OtherRecipe => (null, $"The workbench still holds {Name(device.Recipe).ToLowerInvariant()}. Take or cancel it first."),
            PowerChangeStatus.NothingFits => (null, device.Output == 0 ? $"The workbench holds up to {PowerRules.WorkbenchPieces} pieces."
                : $"The workbench holds up to {PowerRules.WorkbenchPieces} pieces. Take the finished ones first."),
            _ => (null, "Nothing can be ordered now.")
        };
    }

    internal static (PowerChange? Change, string Message) CancelOrder(CaveInventory current, PowerDevice device)
    {
        if (device.Input == 0)
            return (null, "There is no order to cancel.");
        // Cancel what fits without an overload, so that a full order never needs a larger bag.
        for (int pieces = device.Input; pieces > 0; pieces--)
        {
            var canceled = WorkbenchOperations.Cancel(current.Power, current.Items, device.Id, pieces);
            if (canceled.Status == PowerChangeStatus.Applied)
                return (canceled, pieces == device.Input ? "Order canceled. Material returned."
                    : $"{pieces} canceled, material returned. {device.Input - pieces} stay, your load is full.");
            if (canceled.Status is not (PowerChangeStatus.OverloadConfirmation or PowerChangeStatus.CapacityExceeded or PowerChangeStatus.SaveBudget))
                return (null, "The order cannot be canceled now.");
        }
        return (null, "Your load is full. Make room first.");
    }

    /// <summary>Fits the carried module of the selected recipe, or removes the fitted one.</summary>
    internal static (PowerChange? Change, string Message) FitModule(CaveInventory current, WorkbenchRecipe recipe)
    {
        if (!IsModule(recipe, out var module))
            return (null, "Select a module in the list first.");
        var fitted = IsFitted(current.Items, module);
        var stack = (fitted ? current.Items.Equipped : current.Items.Carried).FirstOrDefault(stack => stack.Item == module);
        if (stack.Quantity == 0)
            return (null, $"You carry no {LowerName(module)}.");
        var moved = fitted ? InventoryOperations.Unequip(current.Items, stack.Slot, atWorkbench: true)
            : InventoryOperations.Equip(current.Items, stack.Slot, atWorkbench: true);
        return moved.Status switch
        {
            InventoryChangeStatus.Applied => (new(PowerChangeStatus.Applied, current.Power, moved.State),
                $"{ItemName(module)} {(fitted ? "removed" : "fitted")}. {DescribeModule(module, moved.State)}."),
            InventoryChangeStatus.CapacityExceeded => (null, "No free slot for the module. Make room first."),
            _ => (null, "The module cannot be moved now.")
        };
    }

    internal static string WorkbenchMenu(CaveInventory current, PowerDevice device, int row, string? feedback, KeyBindings keys)
    {
        var text = new StringBuilder("Workbench\n").Append(DescribeOrder(device));
        if (!current.Power.Cables.Any(cable => cable.First == device.Id || cable.Second == device.Id))
            text.Append("\nNot connected to a generator or battery");
        text.Append("\n\n");
        for (var index = 0; index < WorkbenchRecipes.All.Length; index++)
        {
            var recipe = WorkbenchRecipes.All[index];
            WorkbenchRecipes.TryGet(recipe, out var definition);
            text.Append(index == row ? "> " : "  ").Append(Name(recipe))
                .Append(FormattableString.Invariant($" · {definition.Energy / (PowerRules.WorkbenchWatts * 60)} s\n"));
            foreach (var (item, quantity) in definition.Cost)
            {
                var carried = current.Items.Count(item);
                text.Append(FormattableString.Invariant($"    {quantity} {LowerName(item)} · you carry {carried}"))
                    .Append(carried < quantity ? FormattableString.Invariant($", {quantity - carried} missing") : "").Append('\n');
            }
        }
        if (IsModule(WorkbenchRecipes.All[row], out var module))
        {
            text.Append('\n').Append(DescribeModule(module, current.Items));
            var fitted = IsFitted(current.Items, module);
            if (fitted || current.Items.Count(module) != 0)
                text.Append(FormattableString.Invariant($" · {keys.Name(GameKey.FitModule)} {(fitted ? "remove" : "fit")} the module"));
        }
        return text.Append('\n').Append(FormattableString.Invariant($"\nUp/Down select · Enter make one\n{keys.Name(GameKey.TakePieces)} take finished · {keys.Name(GameKey.CancelOrder)} cancel, material returns\n{keys.Name(GameKey.UseDevice)}/Esc close"))
            .Append(feedback is null ? "" : $"\n\n{feedback}").ToString();
    }

    private static bool IsModule(WorkbenchRecipe recipe, out InventoryItem module)
    {
        module = WorkbenchRecipes.TryGet(recipe, out var definition) ? definition.Product : default;
        return InventoryItems.TryGet(module, out var item) && item.NeedsWorkbench;
    }

    private static bool IsFitted(InventoryState items, InventoryItem module) => items.Equipped.Any(stack => stack.Item == module);

    /// <summary>What the multitool can do now in the place of a module.</summary>
    private static string DescribeModule(InventoryItem module, InventoryState items) => module == InventoryItem.DigModule
        ? $"The tool digs {(items.HasDigModule ? "small and large" : "small")} holes"
        : FormattableString.Invariant($"The scanner reaches {OreScanner.ReachOf(items):0} m");

    private static string DescribeOrder(PowerDevice device) => device.Recipe == WorkbenchRecipe.None ? "No order" :
        WorkbenchRecipes.TryGet(device.Recipe, out var definition) && device.Input != 0
            ? FormattableString.Invariant($"{Name(device.Recipe)}: {device.Output} finished · {device.Input} to do · next {100L * device.Energy / definition.Energy} %")
            : FormattableString.Invariant($"{Name(device.Recipe)}: {device.Output} finished");

    private static string Name(WorkbenchRecipe recipe) =>
        WorkbenchRecipes.TryGet(recipe, out var definition) ? ItemName(definition.Product) : "";
}
