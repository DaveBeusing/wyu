using System.Collections.Immutable;
using System.Text;
using Groundwork.Core;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using WorldsYetUnseen.Interface;
using static WorldsYetUnseen.Client.FlightVector;
using Icon = WorldsYetUnseen.Interface.Icon;

namespace WorldsYetUnseen.Client;

internal enum InventoryAction { Transfer, MoveAll, Equip, Unequip, Drop, PlaceChest, Dismantle, Relieve }

internal enum PackOrder : byte { Place, Name, Weight, Amount }

/// <summary>What the screen needs to know of the world.</summary>
/// <param name="Near">Chests and bundles in reach.</param>
internal sealed record PackWorld(InventoryState Items, ulong TerrainRevision, PlanetVector Player, ImmutableArray<InventoryContainer> Near, bool ReadOnly)
{
    public bool Equals(PackWorld? other) => other is not null && ReferenceEquals(Items, other.Items) && TerrainRevision == other.TerrainRevision &&
        Player == other.Player && ReadOnly == other.ReadOnly && Near.AsSpan().SequenceEqual(other.Near.AsSpan());

    public override int GetHashCode() => HashCode.Combine(Items.Revision, TerrainRevision, Player, Near.Length, ReadOnly);
}

/// <summary>What the player wants, with the state of the world that the player saw.</summary>
internal readonly record struct PackCommand(InventoryAction Action, ulong Source, ulong Destination, ushort Slot, ushort Quantity,
    bool AllowOverload, ulong Revision, ulong TerrainRevision);

/// <summary>
/// The pack next to the chest or bundle in reach. It shows, selects and plans. The host checks and does every command.
/// </summary>
internal sealed class PackScreen
{
    internal const string PageId = "pack", Title = "Inventory";
    private const string Transfer = "transfer", All = "all", Drop = "drop", Equip = "equip", Place = "place", Amount = "amount",
        Dismantle = "dismantle", Relieve = "relieve", Sort = "sort", Next = "next";
    private const string ReadOnlyText = "This world is read-only.";
    private const int PanelRows = 5;
    private static readonly string[] SlotNames = ["backpack", "coat", "tool", "weapon", "scanner module", "dig module"];
    private readonly Menu _menu = new();
    private PackWorld? _world, _asked;
    private MenuState? _state;
    private (PackWorld World, string? Selected, string? Focused, int? Amount, PackOrder Order, string Notice, KeyBindings Keys) _built;
    private MenuPage? _page;
    private string _notice = "";
    private PackOrder _order;
    private ulong _container;
    private string? _selected;
    private int? _amount;

    internal bool IsOpen { get; private set; }

    internal void Open()
    {
        (IsOpen, _container, _amount, _notice, _asked) = (true, 0, null, "", null);
        _menu.Start(MenuRegion.Items);
    }

    internal void Close()
    {
        (IsOpen, _asked) = (false, null);
        _menu.Cancel();
    }

    /// <summary>Says what the last command did.</summary>
    internal void Tell(string text) => _notice = text;

    internal MenuState Show(PackWorld world, KeyBindings keys, in InterfacePage room)
    {
        _world = world;
        if (_asked is { } asked && asked.Items.Revision != world.Items.Revision)
        {
            _asked = null;
            _menu.Cancel();
            Tell("The inventory changed. Look at the selection and try again.");
        }
        // The selection can move to a neighbor when its stack is gone. Then the actions belong to another stack.
        MenuState state;
        var rounds = 0;
        do
            state = _menu.Show(Build(world, keys), room);
        while (_built.Selected != _menu.Selected && ++rounds < 3);
        _asked = state.Mode == MenuMode.Ask ? _asked ?? world : null;
        return _state = state;
    }

    /// <returns>At most one command. Later input belongs to the page that follows.</returns>
    internal PackCommand? Handle(ReadOnlySpan<MenuEvent> events, KeyBindings keys, bool interrupted = false)
    {
        if (!IsOpen)
            return null;
        if (_world is null)
        {
            // Nothing could be shown yet, but the way out always works.
            foreach (ref readonly var entry in events)
                if (!interrupted && entry.Kind == MenuEventKind.Key && (entry.Key == MenuKey.Escape || entry.Code != 0 && entry.Code == (int)keys[GameKey.Inventory]))
                    Close();
            return null;
        }
        if (interrupted)
        {
            _menu.Handle([], interrupted: true);
            return null;
        }
        foreach (ref readonly var entry in events)
        {
            var (code, asking, focused) = (entry.Kind == MenuEventKind.Key ? entry.Code : 0, _menu.Mode == MenuMode.Ask, _menu.Focused);
            if (Is(GameKey.Inventory))
            {
                Close();
                return null;
            }
            if (!asking && Is(GameKey.NextContainer))
            {
                NextContainer(_menu.Selected?.StartsWith('n') == true);
                return null;
            }
            // The key of something that is not possible now says why.
            var blocked = asking || code == 0 ? null : _page!.Actions.FirstOrDefault(action => action.Unavailable is not null && action.Shortcut?.Code == code);

            var requests = _menu.Handle([entry]);
            if (_menu.Focused != focused)
                _notice = "";
            if (blocked is not null)
                Tell(blocked.Unavailable!);
            if (asking && _menu.Mode == MenuMode.Browse && requests.Count == 0)
                Tell("Nothing was moved.");
            var question = asking ? _asked : null;
            if (_menu.Mode != MenuMode.Ask)
                _asked = null;
            foreach (var request in requests)
            {
                if (request.Kind == MenuRequestKind.Close)
                    Close();
                else if (request is { Kind: MenuRequestKind.Change, Id: Amount })
                    _amount = request.Value;
                else if (request.Kind == MenuRequestKind.Activate)
                    return Use(request.Id, question);
            }
            if (!IsOpen)
                return null;

            bool Is(GameKey key) => code != 0 && code == (int)keys[key];
        }
        return null;
    }

    private void NextContainer(bool already)
    {
        var near = _world!.Near;
        if (near.Length == 0)
            return;
        if (already)
            _container = near[(near.IndexOf(Target(_world)!) + 1) % near.Length].Id;
        _notice = "";
        _menu.Start(MenuRegion.Beside);
    }

    private PackCommand? Use(string id, PackWorld? asked)
    {
        switch (id)
        {
            case Sort:
                _order = (PackOrder)(((int)_order + 1) % Enum.GetValues<PackOrder>().Length);
                return null;
            case Next:
                NextContainer(true);
                return null;
        }
        var source = Source(_menu.Selected);
        // Enter or a double click on a stack or slot does its first action.
        var action = id == _menu.Selected ? First(_page!.Actions, Target(_world!)) : _page!.Actions.FirstOrDefault(entry => entry.Id == id);
        if (action is null)
            return null;
        if (action.Unavailable is { } reason)
        {
            Tell(reason);
            return null;
        }
        var selected = Find(_world!, _menu.Selected);
        InventoryAction? wanted = action.Id switch
        {
            Transfer => InventoryAction.Transfer,
            All => InventoryAction.MoveAll,
            Drop => InventoryAction.Drop,
            Equip => source == MenuRegion.Slots ? InventoryAction.Unequip : InventoryAction.Equip,
            Place => InventoryAction.PlaceChest,
            Dismantle => InventoryAction.Dismantle,
            Relieve => InventoryAction.Relieve,
            _ => null,
        };
        if (wanted is not { } operation)
            return null;
        // A confirmed command belongs to the world that the question was about.
        return Command(operation, source, Target(_world!), selected, asked ?? _world!) with { AllowOverload = asked is not null && action.Question is not null };
    }

    /// <summary>What Enter and a double click do: store or take, and without a chest in reach put on what can be worn. A full chest
    /// keeps its refusal, so that the same click never does something else.</summary>
    private static MenuButton? First(IEnumerable<MenuButton> actions, InventoryContainer? target)
    {
        MenuButton? first = null;
        foreach (var action in actions)
            if (action.Id is Transfer or Equip && (first is null || target?.Kind != InventoryContainerKind.Chest && first.Unavailable is not null && action.Unavailable is null))
                first = action;
        return first;
    }

    private PackCommand Command(InventoryAction action, MenuRegion source, InventoryContainer? target, InventoryStack selected, PackWorld world)
    {
        var id = target?.Id ?? 0;
        var (from, to) = action switch
        {
            InventoryAction.Transfer or InventoryAction.MoveAll => source == MenuRegion.Beside ? (id, 0UL) : (0UL, id),
            InventoryAction.Dismantle => (id, 0UL),
            _ => (0UL, 0UL),
        };
        return new(action, from, to, selected.Slot, (ushort)Wanted(selected), false, world.Items.Revision, world.TerrainRevision);
    }

    private int Wanted(InventoryStack stack) => stack.Quantity == 0 ? 0 : Math.Clamp(_amount ?? stack.Quantity, 1, stack.Quantity);

    private InventoryContainer? Target(PackWorld world)
    {
        if (world.Near.IsEmpty)
            return null;
        // The nearest one, until the player chooses.
        var target = world.Near.FirstOrDefault(owner => owner.Id == _container) ?? world.Near.MinBy(owner => Distance(world, owner))!;
        _container = target.Id;
        return target;
    }

    private static double Distance(PackWorld world, InventoryContainer owner) => Length(Subtract(world.Player, owner.Position));

    // A stack keeps its id as long as it stays in its slot, so a change of the world never moves the selection to another one.
    private static string Id(char list, ulong owner, InventoryStack stack) => FormattableString.Invariant($"{list}{owner}:{stack.Slot}:{(int)stack.Item}");
    private static string SlotId(int slot) => FormattableString.Invariant($"w{slot}");

    private static MenuRegion Source(string? id) => id is null || id.StartsWith('c') ? MenuRegion.Items : id.StartsWith('n') ? MenuRegion.Beside : MenuRegion.Slots;

    private InventoryStack Find(PackWorld world, string? id) => id is null ? default : Source(id) switch
    {
        MenuRegion.Items => world.Items.Carried.FirstOrDefault(stack => Id('c', 0, stack) == id),
        MenuRegion.Beside => Target(world) is { } target ? target.Stacks.FirstOrDefault(stack => Id('n', target.Id, stack) == id) : default,
        _ => world.Items.Equipped.FirstOrDefault(stack => SlotId(stack.Slot) == id),
    };

    private MenuPage Build(PackWorld world, KeyBindings keys)
    {
        if (_selected != _menu.Selected)
            (_selected, _amount) = (_menu.Selected, null);
        var key = (world, _menu.Selected, _menu.Focused, _amount, _order, _notice, keys);
        if (_page is not null && _built.Equals(key))
            return _page;
        _built = key;

        var (items, target) = (world.Items, Target(world));
        var source = Source(_menu.Selected);
        var selected = Find(world, _menu.Selected);
        var actions = Actions(world, keys, source, target, selected, out var planned);
        var main = First(actions, target);
        var load = items.Load;
        return _page = new(PageId, Title)
        {
            Back = "Close",
            Heading = new("CARRIED", FormattableString.Invariant($"{items.Carried.Length} of {items.CarriedSlots} slots")),
            Items = [.. Rows(items.Carried, 'c', 0)],
            Empty = "You carry nothing.",
            Beside = Nearby(world, target),
            Slots = [.. Enumerable.Range(0, InventoryState.EquipmentSlots).Select(index => Worn(items, index))],
            Gauges = [Gauge("WEIGHT", "kg", load.Weight, load.WeightCapacity, planned.Weight, planned.WeightCapacity),
                Gauge("VOLUME", "L", load.Volume, load.VolumeCapacity, planned.Volume, planned.VolumeCapacity)],
            Notice = _notice.Length == 0 && world.ReadOnly ? ReadOnlyText : _notice,
            Actions = [.. actions],
        };

        IEnumerable<MenuControl> Rows(ImmutableArray<InventoryStack> stacks, char list, ulong owner) => Ordered(stacks).Select(stack => Row(stack, Id(list, owner, stack)));

        MenuButton Row(InventoryStack stack, string id)
        {
            InventoryItems.TryGet(stack.Item, out var item);
            return new(id, PackText.Name(stack.Item))
            {
                Icon = PackText.Icon(stack.Item), Value = FormattableString.Invariant($"×{stack.Quantity}"),
                Columns = [PackText.Number(stack.Quantity * (long)item.Grams) + " kg", PackText.Number(stack.Quantity * (long)item.Milliliters) + " L"],
                Detail = PackText.Describe(stack.Item), NeedsDoubleClick = true, Verb = main?.Label ?? "Select",
                Question = id == _menu.Selected && main is { Unavailable: null } ? main.Question : null,
            };
        }

        MenuList Nearby(PackWorld world, InventoryContainer? owner)
        {
            if (owner is null)
                return new(new("NEARBY")) { Empty = "No chest or bundle in reach." };
            var kind = owner.Kind == InventoryContainerKind.Chest ? "CHEST" : "BUNDLE";
            var note = FormattableString.Invariant($"{Distance(world, owner):0.0} m");
            if (owner.Kind == InventoryContainerKind.Chest)
                note = $"{PackText.Number(PackText.Weight(owner.Stacks))} of 80 kg, {note}";
            return new(new(world.Near.Length == 1 ? kind : FormattableString.Invariant($"{kind} {world.Near.IndexOf(owner) + 1}/{world.Near.Length}"), note))
            {
                Items = [.. Rows(owner.Stacks, 'n', owner.Id)],
                Empty = "The chest is empty.",
            };
        }

        MenuButton Worn(InventoryState items, int index)
        {
            var stack = items.Equipped.FirstOrDefault(stack => stack.Slot == index);
            return stack.Quantity == 0
                ? new(SlotId(index), $"No {SlotNames[index]}") { Unavailable = "Nothing is worn here.", NeedsDoubleClick = true }
                : new(SlotId(index), PackText.Name(stack.Item)) { Icon = PackText.Icon(stack.Item), Detail = PackText.Describe(stack.Item), NeedsDoubleClick = true, Verb = "Take off" };
        }
    }

    private IEnumerable<InventoryStack> Ordered(ImmutableArray<InventoryStack> stacks) => _order switch
    {
        PackOrder.Name => stacks.OrderBy(static stack => PackText.Name(stack.Item), StringComparer.Ordinal).ThenByDescending(static stack => stack.Quantity),
        PackOrder.Weight => stacks.OrderByDescending(static stack => PackText.Weight([stack])),
        PackOrder.Amount => stacks.OrderByDescending(static stack => stack.Quantity),
        _ => stacks,
    };

    /// <summary>Every action that makes sense for the selection. Those that are not possible now say why.</summary>
    /// <param name="planned">The load after the action with the focus, or after the first one.</param>
    private List<MenuButton> Actions(PackWorld world, KeyBindings keys, MenuRegion source, InventoryContainer? target, InventoryStack selected, out InventoryLoad planned)
    {
        var actions = new List<MenuButton>();
        var load = world.Items.Load;
        planned = load;
        InventoryLoad? focused = null;
        InventoryItems.TryGet(selected.Item, out var item);
        var quantity = Wanted(selected);
        var isChest = target?.Kind == InventoryContainerKind.Chest;
        if (source != MenuRegion.Slots && (selected.Quantity > 0 || source == MenuRegion.Items))
        {
            var store = source == MenuRegion.Items;
            var refused = target is null ? "No chest or bundle is in reach." : store && !isChest ? "A bundle takes nothing. Put it into a chest." : null;
            if (selected.Quantity > 0)
                planned = Add(Transfer, $"{(store ? "Store" : "Take")} {quantity}", GameKey.Transfer, InventoryAction.Transfer, refused,
                    store ? "Puts the chosen amount into the chest." : "Puts the chosen amount into your pack.") ?? planned;
            if (selected.Quantity > 0 || !store)
                Add(All, store ? "Store all" : "Take all", GameKey.MoveAll, InventoryAction.MoveAll, refused, "Moves every stack, as much as fits.");
        }
        if (source == MenuRegion.Items && selected.Quantity > 0)
        {
            Add(Drop, $"Drop {quantity}", GameKey.Drop, InventoryAction.Drop, null, "Lays the chosen amount on the ground as a bundle.");
            if (selected.Item == InventoryItem.Chest)
                Add(Place, "Set up chest", GameKey.PlaceChest, InventoryAction.PlaceChest, null, "Sets the chest up in front of you.");
            else if (item.EquipmentSlot is not null)
                Add(Equip, "Put on", GameKey.Equip, InventoryAction.Equip, item.NeedsWorkbench ? "Modules are fitted at a workbench." : null, "Wears it or takes it into the hand.");
        }
        if (source == MenuRegion.Slots && selected.Quantity > 0)
            planned = Add(Equip, "Take off", GameKey.Equip, InventoryAction.Unequip, item.NeedsWorkbench ? "Modules are removed at a workbench." : null, "Puts it into the pack.") ?? planned;
        if (selected.Quantity > 1 && source != MenuRegion.Slots)
            actions.Add(new MenuAmount(Amount, "Amount", quantity, selected.Quantity)
            {
                Less = Key(GameKey.LessAmount), More = Key(GameKey.MoreAmount), Detail = "How much to move or drop.",
            });
        if (world.Near.Length > 1)
            actions.Add(new(Next, "Next nearby") { Shortcut = Key(GameKey.NextContainer), Detail = "Shows the next chest or bundle in reach." });
        // An empty chest has no row to select.
        if (isChest && (source == MenuRegion.Beside || target!.Stacks.IsEmpty))
            Add(Dismantle, "Dismantle", GameKey.DismantleChest, InventoryAction.Dismantle, null, "Lays the chest and everything in it on the ground as one bundle.");
        if (load.MovementHeld)
            Add(Relieve, "Set down all", GameKey.SetDown, InventoryAction.Relieve, null, "You carry too much to walk. Lays down everything you carry and wear as one bundle.");
        planned = focused ?? planned;
        actions.Add(new(Sort, "Sort") { Value = _order.ToString(), Detail = "Changes only the order of the lists." });
        return actions;

        InventoryLoad? Add(string id, string label, GameKey key, InventoryAction action, string? refused, string detail)
        {
            var (reason, question, after) = (refused ?? (world.ReadOnly ? ReadOnlyText : null), (MenuQuestion?)null, (InventoryLoad?)null);
            if (reason is null)
            {
                var plan = Plan(world, Command(action, source, target, selected, world));
                after = plan.Status is InventoryChangeStatus.Applied ? plan.State.Load : plan.ProjectedLoad;
                if (plan.Status == InventoryChangeStatus.OverloadConfirmation)
                    question = new($"You would carry {PackText.Load(after!.Value)}. That is too much, and you would walk slower.", label) { CanBeUndone = true };
                else if (plan.Status != InventoryChangeStatus.Applied)
                    reason = PackText.Refusal(plan.Status);
            }
            actions.Add(new(id, label) { Shortcut = Key(key), Unavailable = reason, Question = question, Detail = detail });
            if (id == _menu.Focused)
                focused = after;
            return after;
        }

        MenuShortcut? Key(GameKey key) => keys[key] is var control and not InputControl.None ? new((int)control, KeyInput.Name(control)) : null;
    }

    /// <summary>The result without the checks of the host. A site is only looked for when the player decides.</summary>
    private static InventoryChange Plan(PackWorld world, PackCommand command)
    {
        var (items, site) = (world.Items, (PlanetVector?)world.Player);
        return command.Action switch
        {
            InventoryAction.Transfer => InventoryOperations.Transfer(items, command.Source, command.Destination, command.Slot, command.Quantity),
            InventoryAction.MoveAll => InventoryOperations.MoveAll(items, command.Source, command.Destination),
            InventoryAction.Equip => InventoryOperations.Equip(items, command.Slot),
            InventoryAction.Unequip => InventoryOperations.Unequip(items, command.Slot),
            InventoryAction.Drop => InventoryOperations.Drop(items, command.Slot, command.Quantity, site),
            InventoryAction.PlaceChest => InventoryOperations.PlaceChest(items, command.Slot, site),
            InventoryAction.Dismantle => InventoryOperations.Dismantle(items, command.Source, site),
            _ => InventoryOperations.Relieve(items, site),
        };
    }

    private static MenuGauge Gauge(string label, string unit, long value, long limit, long planned, long plannedLimit)
    {
        var change = planned != value || plannedLimit != limit ? $" → {PackText.Number(planned)}" : "";
        return new(label, FormattableString.Invariant($"{PackText.Number(value)}{change} / {plannedLimit / 1000d:0.##} {unit}"), value / (float)limit, planned / (float)plannedLimit);
    }

    /// <summary>The short text of the present panel, until the game draws the interface itself.</summary>
    internal static string Panel(MenuState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var (page, text) = (state.Page, new StringBuilder());
        if (state is { Mode: MenuMode.Ask, Asking: MenuButton { Question: { } question } })
            return $"{Title} · Overload\n\n{question.Text}\n\n{(state.OnConfirm ? "> " : "  ")}{question.Confirm}\n{(state.OnConfirm ? "  " : "> ")}{question.Cancel}\n\nEnter to answer · Esc to cancel";

        var rows = Menu.Controls(page, state.Source);
        text.Append(Title).Append(" · ").Append(state.Source switch { MenuRegion.Items => "Carried", MenuRegion.Beside => "Nearby", _ => "Equipped" }).Append('\n');
        foreach (var gauge in page.Gauges)
            text.Append(gauge.Text).Append(gauge == page.Gauges[^1] ? "\n" : " · ");
        text.Append(page.Beside!.Heading.Title).Append(page.Beside.Heading.Note.Length > 0 ? " · " : "").Append(page.Beside.Heading.Note).Append("\n\n");
        var first = Math.Clamp(state.Selection - PanelRows / 2, 0, Math.Max(0, rows.Count - PanelRows));
        for (var index = first; index < Math.Min(rows.Count, first + PanelRows); index++)
            text.Append(index == state.Selection ? "> " : "  ").Append(rows[index].Label).Append(rows[index] is MenuButton { Value.Length: > 0 } row ? " " + row.Value : "").Append('\n');
        if (rows.Count == 0)
            text.Append(state.Source == MenuRegion.Items ? page.Empty : page.Beside.Empty).Append('\n');
        text.Append('\n');
        if (state.Region == MenuRegion.Actions)
            text.Append("Enter: ").Append(state.Focused!.Label).Append('\n');
        var keys = page.Actions.Where(static action => action is { Unavailable: null, Shortcut: not null } and not MenuAmount)
            .Select(static action => $"{action.Shortcut!.Value.Name} {action.Label}").ToList();
        if (page.Actions.OfType<MenuAmount>().FirstOrDefault() is { } amount)
            keys.Add($"{amount.Less?.Name}/{amount.More?.Name} amount {amount.Amount} of {amount.Maximum}");
        for (var index = 0; index < keys.Count; index++)
            text.Append(keys[index]).Append(index == keys.Count - 1 || index % 2 == 1 ? "\n" : " · ");
        text.Append("Arrows move · Enter ").Append(state.Focused is MenuButton { Unavailable: null } focused && state.Region != MenuRegion.Actions ? focused.Verb : "use").Append(" · Esc close");
        if (page.Notice.Length > 0)
            text.Append("\n\n").Append(page.Notice);
        return text.ToString();
    }
}

/// <summary>Words and numbers of the inventory.</summary>
internal static class PackText
{
    internal static string Name(InventoryItem item) => item switch
    {
        InventoryItem.ScannerModule => "Scanner module",
        InventoryItem.DigModule => "Dig module",
        _ => item.ToString()
    };

    internal static Icon Icon(InventoryItem item) => item switch
    {
        InventoryItem.Ore => Interface.Icon.Ore,
        InventoryItem.Chest => Interface.Icon.Chest,
        InventoryItem.Backpack => Interface.Icon.Backpack,
        InventoryItem.Coat => Interface.Icon.Coat,
        InventoryItem.Tool => Interface.Icon.Tool,
        InventoryItem.Weapon => Interface.Icon.Weapon,
        InventoryItem.Coal => Interface.Icon.Coal,
        InventoryItem.Metal => Interface.Icon.Metal,
        InventoryItem.Stone => Interface.Icon.Stone,
        InventoryItem.ScannerModule or InventoryItem.DigModule => Interface.Icon.Module,
        _ => Interface.Icon.Bundle,
    };

    internal static string Describe(InventoryItem item) => item switch
    {
        InventoryItem.Ore => "A smelter turns it into metal.",
        InventoryItem.Chest => "Set it up to store up to 80 kg.",
        InventoryItem.Backpack => "Worn, it lets you carry 35 kg and 55 L.",
        InventoryItem.Coat => "Worn, it keeps you warm.",
        InventoryItem.Tool => "For digging and mining.",
        InventoryItem.Weapon => "Takes the weapon slot.",
        InventoryItem.Coal => "Fuel for the generator.",
        InventoryItem.Metal => "For devices and modules.",
        InventoryItem.Stone => "Fills holes and builds walls.",
        InventoryItem.ScannerModule or InventoryItem.DigModule => "A workbench fits it and removes it.",
        _ => "",
    };

    internal static long Weight(ImmutableArray<InventoryStack> stacks) =>
        stacks.Sum(static stack => InventoryItems.TryGet(stack.Item, out var item) ? stack.Quantity * (long)item.Grams : 0);

    /// <summary>Thousandths with one digit after the point, or two when one would hide something.</summary>
    internal static string Number(long thousandths) => (thousandths / 1000d).ToString(thousandths % 100 == 0 ? "0.0" : "0.00", System.Globalization.CultureInfo.InvariantCulture);

    internal static string Load(InventoryLoad load) => FormattableString.Invariant(
        $"{Number(load.Weight)} of {load.WeightCapacity / 1000d:0.##} kg and {Number(load.Volume)} of {load.VolumeCapacity / 1000d:0.##} L");

    internal static string Refusal(InventoryChangeStatus status) => status switch
    {
        InventoryChangeStatus.NothingFits => "Nothing of it fits there.",
        InventoryChangeStatus.CapacityExceeded => "It does not fit. The limit of slots, weight or volume is reached.",
        InventoryChangeStatus.SaveBudget => "The world cannot store more bundles and stacks.",
        _ => "This is not possible with the selection.",
    };

    internal static string Result(InventoryChange result, InventoryAction action)
    {
        static string Format(ImmutableArray<InventoryAmount> amounts) => amounts.Length == 0 ? "nothing" :
            string.Join(", ", amounts.Select(static amount => FormattableString.Invariant($"{Name(amount.Item)} ×{amount.Quantity}")));
        return result.Status switch
        {
            InventoryChangeStatus.Applied => action switch
            {
                InventoryAction.Transfer or InventoryAction.MoveAll => $"Moved: {Format(result.Moved)}. " + (result.Remaining.IsEmpty ? "Nothing stayed." : $"Stayed: {Format(result.Remaining)}."),
                InventoryAction.Equip => $"Put on: {Format(result.Moved)}.",
                InventoryAction.Unequip => $"Taken off: {Format(result.Moved)}.",
                InventoryAction.Drop => $"Dropped: {Format(result.Moved)}.",
                InventoryAction.PlaceChest => "The chest is set up.",
                InventoryAction.Dismantle => "The chest and its contents lie in one bundle.",
                _ => "Everything you carried lies in one bundle.",
            },
            InventoryChangeStatus.NothingFits => $"Nothing fits there. Stayed: {Format(result.Remaining)}.",
            InventoryChangeStatus.OverloadConfirmation => "The load changed. Look at the warning again.",
            _ => Refusal(result.Status),
        };
    }
}
