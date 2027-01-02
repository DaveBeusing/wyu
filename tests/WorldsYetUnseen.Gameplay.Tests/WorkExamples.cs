using System.Collections.Immutable;
using Groundwork.Core;
using Groundwork.Voxels;
using WorldsYetUnseen.Client;
using WorldsYetUnseen.Interface;

namespace WorldsYetUnseen.Gameplay.Tests;

/// <summary>A workbench in a world that does every command at once. The tests and the previews use it.</summary>
internal sealed class WorkbenchExample(PowerState power, InventoryState items)
{
    internal const uint Bench = 2;
    internal readonly WorkbenchScreen Screen = new();
    internal PowerState Power = power;
    internal InventoryState Items = items;
    internal KeyBindings Keys = KeyBindings.Standard;
    internal InterfacePage Room = InterfacePage.Fit(1920, 1080);

    internal string Notice => Screen.Notice;
    internal PowerDevice Device => Power.TryGetDevice(Bench, out var bench) ? bench : default;

    /// <summary>A generator next to the bench, with coal when it runs.</summary>
    internal static PowerState Grid(PowerDevice bench, bool connected = true, bool running = true) => new(1,
        [new(1, PowerDeviceKind.FuelGenerator, 0, (byte)(running ? 5 : 0)), bench with { Id = Bench, Kind = PowerDeviceKind.Workbench }], connected ? [new(1, Bench)] : []);

    internal static InventoryState Carry(params ImmutableArray<InventoryStack> carried) => new(1, 100, carried, [new(0, InventoryItem.Backpack, 1), new(2, InventoryItem.Tool, 1)], []);

    internal MenuState Show() => Screen.Show(Power, Items, Keys, Room);

    internal WorkbenchExample Open()
    {
        Screen.Open(Bench);
        Show();
        return this;
    }

    internal WorkbenchExample Press(params InputControl[] controls)
    {
        foreach (var control in controls)
            Send(MenuKeys.Read(WaypointExample.Input(control)));
        return this;
    }

    internal WorkbenchExample Send(params MenuEvent[] events)
    {
        if (Screen.Handle(events, Keys) is { } command)
        {
            var (change, message) = command.Action switch
            {
                WorkbenchAction.Order => DeviceWork.Order(Power, Items, Device, command.Recipe),
                WorkbenchAction.Take => DeviceWork.Use(Power, Items, Device, take: true),
                WorkbenchAction.Cancel => DeviceWork.CancelOrder(Power, Items, Device),
                _ => DeviceWork.FitModule(Power, Items, command.Recipe),
            };
            if (change is { } done)
                (Power, Items) = (done.Power, done.Inventory);
            Screen.Tell(message);
        }
        if (Screen.Device != 0)
            Show();
        return this;
    }

    internal static IEnumerable<(string Name, Func<InterfacePage, MenuState> Show)> All()
    {
        var half = WorkbenchRecipes.TryGet(WorkbenchRecipe.ScannerModule, out var module) ? module.Energy / 2 : 0;
        yield return ("nothing", With(Grid(default, connected: false), Carry()));
        yield return ("everything", With(Grid(new(0, default, half, 3, 2, WorkbenchRecipe.ScannerModule)),
            Carry(new(0, InventoryItem.Metal, 20), new(1, InventoryItem.Coal, 12), new(2, InventoryItem.Stone, 9), new(3, InventoryItem.ScannerModule, 1)), InputControl.Down));
        yield return ("shortage", With(Grid(new(0, default, half, 1, 0, WorkbenchRecipe.ScannerModule), running: false), Carry(new(0, InventoryItem.Metal, 2), new(1, InventoryItem.Stone, 9)), InputControl.Down, InputControl.Enter));
        yield return ("full", With(Grid(new(0, default, 0, 0, PowerRules.WorkbenchPieces, WorkbenchRecipe.Chest)), Carry(new(0, InventoryItem.Metal, 20), new(1, InventoryItem.Stone, 40)), InputControl.Enter));

        static Func<InterfacePage, MenuState> With(PowerState power, InventoryState items, params InputControl[] controls) => room =>
            new WorkbenchExample(power, items) { Room = room }.Open().Press(controls).Show();
    }
}

/// <summary>A player who marks places in a world that does every command at once.</summary>
internal sealed class WaypointExample(WaypointState state)
{
    internal static readonly PlanetVector Here = new(100_000, 0, 0);
    internal readonly WaypointScreen Screen = new();
    internal WaypointState State = state;
    internal KeyBindings Keys = KeyBindings.Standard;
    internal InterfacePage Room = InterfacePage.Fit(1920, 1080);
    internal string? Refusal { get; set; }
    internal bool Climbing { get; set; }

    internal static InputSnapshot Input(InputControl control, params ImmutableArray<InputControl> held) =>
        new(1, [.. held.Select(static key => new InputEvent(InputEventKind.Pressed, InputDevice.Keyboard, key, 1, 0, default, 0)),
            new(InputEventKind.Pressed, InputDevice.Keyboard, control, 1, 0, default, 0)], held, null, false);

    /// <summary>A place around the player. The player looks along the first direction.</summary>
    internal static PlanetVector At(double ahead, double right, double up = 0) => new(Here.X + up, ahead, -right);

    internal static WaypointState Places(params (string Name, PlanetVector Place)[] places)
    {
        var state = WaypointState.Empty;
        foreach (var (name, place) in places)
            if (state.TryAdd(place, name, out state) != WaypointChangeStatus.Applied)
                throw new InvalidOperationException(name);
        return state;
    }

    internal MenuState Show() => Screen.Show(new(State, Here, new(0, 1, 0), At(-240, 60, -8), Refusal, Climbing), Keys, Room);

    internal WaypointExample Open()
    {
        Screen.Open();
        Show();
        return this;
    }

    internal WaypointExample Press(params InputControl[] controls)
    {
        foreach (var control in controls)
            Send(MenuKeys.Read(Input(control), Screen.IsTyping));
        return this;
    }

    internal WaypointExample Send(params MenuEvent[] events)
    {
        if (Screen.Handle(events, Keys) is { } command)
        {
            var (next, message) = command.Apply(State, Here);
            State = next ?? State;
            Screen.Tell(message);
        }
        if (Screen.IsOpen)
            Show();
        return this;
    }

    internal static IEnumerable<(string Name, Func<InterfacePage, MenuState> Show)> All()
    {
        var some = Places(("Cave with coal", At(310, -40, 22)), ("Landing", At(-1_250, 300)), ("Old house by the lake", At(12, 800, -35)));
        var full = Places([.. Enumerable.Range(1, WaypointState.Maximum).Select(static number => ($"Waypoint {number}", At(number * 90, 700 - number * 90)))]);
        yield return ("none", With(WaypointState.Empty));
        yield return ("some", With(some, InputControl.Down, InputControl.Down, InputControl.Down));
        yield return ("full", With(full, InputControl.End, InputControl.N));
        yield return ("name", With(some, InputControl.N));
        yield return ("taken", With(Places(("A", At(5, 5)), ("Lake", At(9, 9))), InputControl.Down, InputControl.R, InputControl.Backspace, InputControl.L, InputControl.A, InputControl.K, InputControl.E, InputControl.Enter));
        yield return ("delete", With(some, InputControl.Down, InputControl.X));

        static Func<InterfacePage, MenuState> With(WaypointState state, params InputControl[] controls) => room =>
            new WaypointExample(state) { Room = room }.Open().Press(controls).Show();
    }
}
