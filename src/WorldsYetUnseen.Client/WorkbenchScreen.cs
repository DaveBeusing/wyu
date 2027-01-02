using System.Text;
using Groundwork.Core;
using WorldsYetUnseen.Gameplay;
using WorldsYetUnseen.Interface;
using Icon = WorldsYetUnseen.Interface.Icon;

namespace WorldsYetUnseen.Client;

internal enum WorkbenchAction : byte { Order, Take, Cancel, Fit }

internal readonly record struct WorkbenchCommand(WorkbenchAction Action, WorkbenchRecipe Recipe);

/// <summary>The recipes of one workbench with its order, material and modules. It shows and selects. The host does every command.</summary>
internal sealed class WorkbenchScreen
{
    internal const string PageId = "workbench", Title = "Workbench";
    private const string Recipes = "RECIPES";
    private const string Order = "order", Take = "take", Cancel = "cancel", Fit = "fit";
    private readonly Menu _menu = new();
    private (PowerState? Power, InventoryState? Items, uint Device, string? Selected, string Notice, KeyBindings? Keys) _built;
    private MenuPage? _page;
    private string _notice = "";

    /// <summary>The workbench whose recipes are open, or zero.</summary>
    internal uint Device { get; private set; }

    internal WorkbenchRecipe Selected => _menu.Selected is { } id ? WorkbenchRecipes.All.First(recipe => Id(recipe) == id) : WorkbenchRecipes.All[0];

    internal string Notice => _notice;

    /// <summary>The selected recipe stays the same as last time.</summary>
    internal void Open(uint device) => (Device, _notice) = (device, "");

    internal void Close() => (Device, _page) = (0, null);

    /// <summary>Says what the last command did.</summary>
    internal void Tell(string text) => _notice = text;

    internal MenuState Show(PowerState power, InventoryState items, KeyBindings keys, in InterfacePage room)
    {
        power.TryGetDevice(Device, out var bench);
        var state = _menu.Show(Build(power, items, bench, keys), room);
        // The page depends on the selection, which exists only after the first time.
        return _built.Selected == _menu.Selected ? state : _menu.Show(Build(power, items, bench, keys), room);
    }

    /// <returns>At most one command. Later input belongs to the page that follows.</returns>
    internal WorkbenchCommand? Handle(ReadOnlySpan<MenuEvent> events, KeyBindings keys, bool interrupted = false)
    {
        if (interrupted)
        {
            _menu.Handle([], interrupted: true);
            return null;
        }
        foreach (ref readonly var entry in events)
        {
            var code = entry.Kind == MenuEventKind.Key ? entry.Code : 0;
            // The way out also works when nothing could be shown yet.
            if (code != 0 && code == (int)keys[GameKey.UseDevice] || _page is null && entry is { Kind: MenuEventKind.Key, Key: MenuKey.Escape })
            {
                Close();
                return null;
            }
            if (_page is null)
                continue;
            // The key of something that is not possible now says why.
            var blocked = code == 0 ? null : _page.Actions.FirstOrDefault(action => action.Unavailable is not null && action.Shortcut?.Code == code);
            var focused = _menu.Focused;
            var requests = _menu.Handle([entry]);
            if (_menu.Focused != focused)
                _notice = "";
            if (blocked is not null)
                Tell(blocked.Unavailable!);
            foreach (var request in requests)
            {
                if (request.Kind == MenuRequestKind.Close)
                {
                    Close();
                    return null;
                }
                // Enter or a double click on a recipe makes one.
                var action = _page.Actions.First(action => action.Id == (request.Id == _menu.Selected ? Order : request.Id));
                if (action.Unavailable is { } reason)
                    Tell(reason);
                else
                    return new(action.Id switch { Order => WorkbenchAction.Order, Take => WorkbenchAction.Take, Cancel => WorkbenchAction.Cancel, _ => WorkbenchAction.Fit }, Selected);
            }
        }
        return null;
    }

    private static string Id(WorkbenchRecipe recipe) => FormattableString.Invariant($"r{(int)recipe}");

    private MenuPage Build(PowerState power, InventoryState items, PowerDevice bench, KeyBindings keys)
    {
        var key = (power, items, bench.Id, _menu.Selected, _notice, keys);
        if (_page is not null && _built.Equals(key))
            return _page;
        _built = key;
        var selected = Selected;
        var fits = DeviceWork.IsModule(selected, out var module);
        return _page = new(PageId, Title)
        {
            Back = "Close",
            Heading = DescribePower(power, bench),
            Items = [.. WorkbenchRecipes.All.Select(recipe => Recipe(recipe, items))],
            Gauges = Gauges(bench),
            Actions =
            [
                new(Order, "Make one") { Unavailable = Reason(DeviceWork.Order(power, items, bench, selected)) },
                Action(Take, "Take all", GameKey.TakePieces, DeviceWork.Use(power, items, bench, take: true), "Puts the finished pieces into your pack."),
                Action(Cancel, "Cancel all", GameKey.CancelOrder, DeviceWork.CancelOrder(power, items, bench), "All material returns, also that of the piece in work."),
                Action(Fit, fits && DeviceWork.IsFitted(items, module) ? "Remove module" : "Fit module", GameKey.FitModule, DeviceWork.FitModule(power, items, selected),
                    "A module makes the multitool better."),
            ],
            Notice = _notice,
        };

        MenuButton Action(string id, string label, GameKey key, (PowerChange? Change, string Message) plan, string detail) => new(id, label)
        {
            Shortcut = keys[key] is var control and not InputControl.None ? new((int)control, KeyInput.Name(control)) : null,
            Unavailable = Reason(plan), Detail = detail,
        };

        static string? Reason((PowerChange? Change, string Message) plan) => plan.Change is null ? plan.Message : null;
    }

    private static MenuButton Recipe(WorkbenchRecipe recipe, InventoryState items)
    {
        WorkbenchRecipes.TryGet(recipe, out var definition);
        var time = FormattableString.Invariant($"{definition.Energy / (PowerRules.WorkbenchWatts * 60)} s");
        var detail = new StringBuilder();
        var missing = new List<string>();
        foreach (var (item, quantity) in definition.Cost)
        {
            var (name, carried) = (DeviceWork.LowerName(item), items.Count(item));
            detail.Append(FormattableString.Invariant($"{quantity} {name} · you carry {carried}"));
            if (carried < quantity)
            {
                detail.Append(FormattableString.Invariant($", {quantity - carried} missing"));
                missing.Add(FormattableString.Invariant($"{quantity - carried} {name}"));
            }
            detail.Append('\n');
        }
        detail.Append("Takes ").Append(time).Append(" with full power");
        if (DeviceWork.IsModule(recipe, out var module))
            detail.Append('\n').Append(DeviceWork.DescribeModule(module, items));
        return new(Id(recipe), DeviceWork.Name(recipe))
        {
            Icon = PackText.Icon(definition.Product), Value = missing.Count == 0 ? time : $"{string.Join(", ", missing)} missing",
            Detail = detail.ToString(), NeedsDoubleClick = true, Verb = "Make one",
        };
    }

    private static ValueList<MenuGauge> Gauges(PowerDevice bench)
    {
        if (bench.Recipe == WorkbenchRecipe.None)
            return [new("ORDER", "No order", 0, 0) { IsProgress = true }];
        const float Most = PowerRules.WorkbenchPieces;
        var pieces = new MenuGauge(DeviceWork.Name(bench.Recipe).ToUpperInvariant(), $"{bench.Output} finished{(bench.Input == 0 ? "" : $" · {bench.Input} to do")}",
            bench.Output / Most, (bench.Output + bench.Input) / Most) { IsProgress = true };
        var progress = DeviceWork.Progress(bench);
        return bench.Input == 0 ? [pieces] : [pieces, new("NEXT PIECE", $"{progress} %", progress / 100f, progress / 100f) { IsProgress = true }];
    }

    private static MenuHeading DescribePower(PowerState power, PowerDevice bench)
    {
        if (!DeviceWork.IsConnected(power, bench.Id))
            return new(Recipes, "Not connected to a generator or battery") { IsWarning = true };
        var reading = PowerGrid.Read(power);
        var flow = reading.Devices.First(device => device.Id == bench.Id);
        var network = reading.Networks.First(network => network.Id == flow.Network);
        return network.IsShort ? new(Recipes, $"POWER SHORTAGE: {DeviceWork.Kilowatts(network.Demand - network.Supplied)} kW missing") { IsWarning = true }
            : new(Recipes, $"Uses {DeviceWork.Kilowatts(-flow.Watts)} of {DeviceWork.Kilowatts(PowerRules.WorkbenchWatts)} kW");
    }

    /// <summary>The short text of the present panel, until the game draws the interface itself.</summary>
    internal static string Panel(MenuState state, KeyBindings keys)
    {
        ArgumentNullException.ThrowIfNull(state);
        var page = state.Page;
        var text = new StringBuilder(Title).Append('\n');
        foreach (var gauge in page.Gauges)
            text.Append(gauge.Label == "ORDER" ? "" : $"{gauge.Label} ").Append(gauge.Text).Append('\n');
        text.Append(page.Heading!.Note).Append("\n\n");
        for (var index = 0; index < page.Items.Count; index++)
        {
            var row = (MenuButton)page.Items[index];
            text.Append(index == state.Row ? "> " : "  ").Append(row.Label).Append(" · ").Append(row.Value).Append('\n');
            if (index == state.Row)
                text.Append("    ").Append(row.Detail.Replace("\n", "\n    ", StringComparison.Ordinal)).Append('\n');
        }
        text.Append('\n');
        if (state.Region == MenuRegion.Actions)
            text.Append("Enter: ").Append(state.Focused!.Label).Append('\n');
        foreach (var action in page.Actions)
            if (action is { Unavailable: null, Shortcut: { } shortcut })
                text.Append(shortcut.Name).Append(' ').Append(action.Label).Append('\n');
        text.Append("Up/Down select · Enter ").Append(state.Region == MenuRegion.Actions ? "use" : "make one").Append('\n').Append(keys.Name(GameKey.UseDevice)).Append("/Esc close");
        if (page.Notice.Length > 0)
            text.Append("\n\n").Append(page.Notice);
        return text.ToString();
    }
}
