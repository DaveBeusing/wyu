using System.Text.Json;
using Groundwork.Core;

namespace WorldsYetUnseen.Client;

/// <summary>What a key does. The settings file stores these names.</summary>
internal enum GameKey
{
    MoveForward, MoveBack, MoveLeft, MoveRight, Climb, Second,
    Dig, Fill, FirstMaterial, SecondMaterial, Scan, HoleSize, Inventory, Waypoints, Build, UseDevice, Flight,
    Place, Dismantle, Cable, Turn, Snap, NewGrid, Block1, Block2, Block3, Block4, Block5, Block6, Block7, Block8, Block9, Block10,
    NextContainer, LessAmount, MoreAmount, Transfer, MoveAll, Drop, Equip, PlaceChest, DismantleChest, SetDown,
    TakePieces, CancelOrder, FitModule,
    NewWaypoint, RenameWaypoint, DeleteWaypoint, ViewUp, ViewDown,
    CraftUp, CraftDown, YawLeft, YawRight, PitchUp, PitchDown, RollLeft, RollRight, PauseCraft,
    Save, SaveAndLeave, TestActions, Diagnostics, Console,
}

/// <summary>Where a key is read. Two actions may share a key when they never listen in the same place.</summary>
[Flags]
internal enum KeyPlaces
{
    None = 0, OnFoot = 1, Building = 2, Inventory = 4, Waypoints = 8, Spectate = 16, Craft = 32, Menus = 64, Workbench = 128,
    Walking = OnFoot | Building,
    Moving = Walking | Spectate | Craft,
    Everywhere = Moving | Inventory | Waypoints | Menus | Workbench,
}

/// <summary>The key of every action. Escape, Enter and the arrow keys in menus stay fixed, so every menu can always be used.</summary>
internal sealed class KeyBindings : IEquatable<KeyBindings>
{
    private static readonly KeyAction[] Actions = CreateActions();
    internal static KeyBindings Standard { get; } = new([.. Actions.Select(static action => action.Standard)]);
    internal static string[] Pages { get; } = [.. Actions.Select(static action => action.Page).Distinct()];
    private readonly InputControl[] _controls;

    private KeyBindings(InputControl[] controls) => _controls = controls;

    /// <summary>The key of an action, or None. The left Shift and Ctrl key stand for both.</summary>
    internal InputControl this[GameKey key] => _controls[(int)key];

    internal static string Label(GameKey key) => Actions[(int)key].Label;
    internal static IEnumerable<GameKey> OnPage(string page) =>
        Enum.GetValues<GameKey>().Where(key => Actions[(int)key].Page == page);

    internal static InputControl Unify(InputControl control) => control switch
    {
        InputControl.RightShift => InputControl.LeftShift,
        InputControl.RightControl => InputControl.LeftControl,
        _ => control,
    };

    /// <summary>Why an action cannot use a key, or null when it can.</summary>
    internal static string? Refuse(GameKey key, InputControl control)
    {
        if (control is InputControl.None or InputControl.Escape or InputControl.Enter or InputControl.NumpadEnter or
            InputControl.LeftAlt or InputControl.RightAlt or InputControl.CapsLock or InputControl.NumLock or
            InputControl.ScrollLock or InputControl.PrintScreen or InputControl.Pause or >= InputControl.LeftSystem and <= InputControl.Menu or
            >= InputControl.PointerPrimary and <= InputControl.WheelHorizontal || !Enum.IsDefined(control))
            return "This key is reserved. Choose another one.";
        if (IsArrow(control) && (Actions[(int)key].Places & (KeyPlaces.Inventory | KeyPlaces.Waypoints | KeyPlaces.Menus | KeyPlaces.Workbench)) != 0)
            return "The arrow keys move through lists here. Choose another key.";
        // Both also work while a text is typed.
        return key is GameKey.Diagnostics or GameKey.Console && IsTextKey(control)
            ? "This key is needed for typing. Choose a function key, for example." : null;
    }

    /// <summary>Sets a key. The result may contain conflicts, so that two keys can be swapped one after the other.</summary>
    internal KeyBindings With(GameKey key, InputControl control)
    {
        if (Refuse(key, control) is { } reason)
            throw new ArgumentOutOfRangeException(nameof(control), reason);
        var controls = (InputControl[])_controls.Clone();
        controls[(int)key] = Unify(control);
        return new(controls);
    }

    internal KeyBindings WithStandard(string page)
    {
        var controls = (InputControl[])_controls.Clone();
        foreach (var key in OnPage(page))
            controls[(int)key] = Actions[(int)key].Standard;
        return new(controls);
    }

    internal KeyBindings WithStandard(GameKey key)
    {
        var controls = (InputControl[])_controls.Clone();
        controls[(int)key] = Actions[(int)key].Standard;
        return new(controls);
    }

    /// <summary>The first other action that would react to the same key press.</summary>
    internal GameKey? FindConflict(GameKey key)
    {
        if (this[key] == InputControl.None)
            return null;
        for (var other = 0; other < _controls.Length; other++)
        {
            if (other != (int)key && _controls[other] == this[key] && (Actions[other].Places & Actions[(int)key].Places) != 0)
                return (GameKey)other;
        }
        return null;
    }

    internal (GameKey First, GameKey Second)? FindConflict()
    {
        foreach (var key in Enum.GetValues<GameKey>())
        {
            if (FindConflict(key) is { } other)
                return (key, other);
        }
        return null;
    }

    /// <summary>Null for the standard keys, as in settings that never changed a key.</summary>
    internal KeyBindings? OrStandard() => Equals(Standard) ? null : this;

    /// <summary>Only the changed keys, so that later standard keys reach every player.</summary>
    internal Dictionary<string, string> Write() => Enum.GetValues<GameKey>()
        .Where(key => this[key] != Standard[key]).ToDictionary(static key => key.ToString(), key => this[key].ToString());

    internal static bool TryRead(JsonElement json, out KeyBindings? keys)
    {
        keys = null;
        if (json.ValueKind != JsonValueKind.Object)
            return false;
        var controls = (InputControl[])Standard._controls.Clone();
        var chosen = new HashSet<GameKey>();
        var names = Enum.GetNames<GameKey>();
        foreach (var entry in json.EnumerateObject())
        {
            // A newer version may know more actions.
            var index = Array.IndexOf(names, entry.Name);
            if (index < 0)
                continue;
            var key = (GameKey)index;
            if (!TryReadControl(AlphaSettingsStore.ReadText(entry.Value), out var control))
                return false;
            // An action that now also works in a list loses an earlier arrow key, but costs no other key.
            if (IsArrow(control) && Refuse(key, control) is not null)
                continue;
            if (control != InputControl.None && Refuse(key, control) is not null || !chosen.Add(key))
                return false;
            controls[index] = Unify(control);
        }

        var read = new KeyBindings(controls);
        while (read.FindConflict() is { } conflict)
        {
            // A new action must not take a key that the player gave to another one. It waits without a key.
            GameKey? later = !chosen.Contains(conflict.First) ? conflict.First : !chosen.Contains(conflict.Second) ? conflict.Second : null;
            if (later is not { } free)
                return false;
            controls[(int)free] = InputControl.None;
        }
        keys = read.OrStandard();
        return true;
    }

    // Exact names only: the enum parser would also take numbers.
    private static bool TryReadControl(string? name, out InputControl control)
    {
        var index = Array.IndexOf(Enum.GetNames<InputControl>(), name);
        control = index < 0 ? default : Enum.GetValues<InputControl>()[index];
        return index >= 0;
    }

    public bool Equals(KeyBindings? other) => other is not null && _controls.AsSpan().SequenceEqual(other._controls);
    public override bool Equals(object? obj) => Equals(obj as KeyBindings);
    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var control in _controls)
            hash.Add(control);
        return hash.ToHashCode();
    }

    internal static bool IsArrow(InputControl control) =>
        control is InputControl.Up or InputControl.Down or InputControl.Left or InputControl.Right;

    private static bool IsTextKey(InputControl control) => IsArrow(control) || control is
        >= InputControl.A and <= InputControl.Z or >= InputControl.Digit0 and <= InputControl.Digit9 or
        >= InputControl.Numpad0 and <= InputControl.Numpad9 or InputControl.NumpadDecimal or InputControl.NumpadSubtract or
        InputControl.Space or InputControl.Period or InputControl.Comma or InputControl.Minus or
        InputControl.Tab or InputControl.Backspace or InputControl.Delete or InputControl.Home or InputControl.End or
        InputControl.LeftShift or InputControl.RightShift or InputControl.LeftControl or InputControl.RightControl;

    private static KeyAction[] CreateActions()
    {
        const string Movement = "Movement", World = "World", Building = "Building", Inventory = "Inventory",
            Lists = "Waypoints and spectator", Craft = "Craft", Workbench = "Workbench", General = "General";
        var actions = new KeyAction[Enum.GetValues<GameKey>().Length];
        void Add(string page, KeyPlaces places, params (GameKey Key, InputControl Control, string Label)[] entries)
        {
            foreach (var (key, control, label) in entries)
                actions[(int)key] = new(page, places, control, label);
        }

        Add(Movement, KeyPlaces.Moving, (GameKey.MoveForward, InputControl.W, "Forward"), (GameKey.MoveBack, InputControl.S, "Back"),
            (GameKey.MoveLeft, InputControl.A, "Left"), (GameKey.MoveRight, InputControl.D, "Right"));
        Add(Movement, KeyPlaces.Walking, (GameKey.Climb, InputControl.Space, "Climb out, launch, swim up"),
            (GameKey.Second, InputControl.LeftShift, "Second function, dive (hold)"));
        Add(World, KeyPlaces.OnFoot, (GameKey.Dig, InputControl.E, "Dig, mine, interact"), (GameKey.Fill, InputControl.Q, "Fill"),
            (GameKey.HoleSize, InputControl.H, "Small or large hole"),
            (GameKey.FirstMaterial, InputControl.Digit1, "Fill with basalt"), (GameKey.SecondMaterial, InputControl.Digit2, "Fill with ochre stone"),
            (GameKey.Scan, InputControl.F, "Scan"), (GameKey.Flight, InputControl.F6, "Flight"));
        Add(World, KeyPlaces.OnFoot | KeyPlaces.Workbench, (GameKey.UseDevice, InputControl.U, "Use a device"));
        Add(World, KeyPlaces.OnFoot | KeyPlaces.Inventory, (GameKey.Inventory, InputControl.I, "Inventory"));
        Add(World, KeyPlaces.OnFoot | KeyPlaces.Waypoints, (GameKey.Waypoints, InputControl.M, "Waypoints"));
        Add(World, KeyPlaces.Walking, (GameKey.Build, InputControl.B, "Build"));
        Add(Building, KeyPlaces.Building, (GameKey.Place, InputControl.E, "Place"), (GameKey.Dismantle, InputControl.X, "Dismantle"),
            (GameKey.Cable, InputControl.C, "Cable"), (GameKey.Turn, InputControl.R, "Turn"), (GameKey.Snap, InputControl.Tab, "Snap"),
            (GameKey.NewGrid, InputControl.N, "New grid"), (GameKey.Block1, InputControl.Digit1, "Cube"), (GameKey.Block2, InputControl.Digit2, "Long block"),
            (GameKey.Block3, InputControl.Digit3, "Generator"), (GameKey.Block4, InputControl.Digit4, "Battery"),
            (GameKey.Block5, InputControl.Digit5, "Smelter"), (GameKey.Block6, InputControl.Digit6, "Junction"),
            (GameKey.Block7, InputControl.Digit7, "Workbench"), (GameKey.Block8, InputControl.Digit8, "Heater"),
            (GameKey.Block9, InputControl.Digit9, "Bed"), (GameKey.Block10, InputControl.Digit0, "Lamp"));
        Add(Inventory, KeyPlaces.Inventory, (GameKey.NextContainer, InputControl.Tab, "Nearby container"),
            (GameKey.LessAmount, InputControl.Minus, "Smaller amount"), (GameKey.MoreAmount, InputControl.Equals, "Larger amount"),
            (GameKey.Transfer, InputControl.T, "Transfer"), (GameKey.MoveAll, InputControl.A, "Move all"), (GameKey.Drop, InputControl.G, "Drop"),
            (GameKey.Equip, InputControl.E, "Equip, unequip"), (GameKey.PlaceChest, InputControl.B, "Place chest"),
            (GameKey.DismantleChest, InputControl.X, "Dismantle chest"), (GameKey.SetDown, InputControl.R, "Set down everything"));
        Add(Workbench, KeyPlaces.Workbench, (GameKey.TakePieces, InputControl.T, "Take finished pieces"),
            (GameKey.CancelOrder, InputControl.X, "Cancel the order"),
            (GameKey.FitModule, InputControl.E, "Fit or remove a module"));
        Add(Lists, KeyPlaces.Waypoints, (GameKey.NewWaypoint, InputControl.N, "Set waypoint here"),
            (GameKey.RenameWaypoint, InputControl.R, "Rename waypoint"), (GameKey.DeleteWaypoint, InputControl.X, "Delete waypoint"));
        Add(Lists, KeyPlaces.Spectate, (GameKey.ViewUp, InputControl.E, "Spectator up"), (GameKey.ViewDown, InputControl.Q, "Spectator down"));
        Add(Craft, KeyPlaces.Craft, (GameKey.CraftUp, InputControl.Space, "Up"), (GameKey.CraftDown, InputControl.LeftControl, "Down"),
            (GameKey.YawLeft, InputControl.Q, "Yaw left"), (GameKey.YawRight, InputControl.E, "Yaw right"),
            (GameKey.PitchUp, InputControl.Up, "Pitch up"), (GameKey.PitchDown, InputControl.Down, "Pitch down"),
            (GameKey.RollLeft, InputControl.Left, "Roll left"), (GameKey.RollRight, InputControl.Right, "Roll right"),
            (GameKey.PauseCraft, InputControl.P, "Hold the craft"));
        Add(General, KeyPlaces.Walking | KeyPlaces.Craft, (GameKey.Save, InputControl.F5, "Save"), (GameKey.SaveAndLeave, InputControl.F10, "Save and leave"));
        Add(General, KeyPlaces.OnFoot | KeyPlaces.Menus, (GameKey.TestActions, InputControl.F2, "Test actions"));
        Add(General, KeyPlaces.Everywhere, (GameKey.Diagnostics, InputControl.F1, "Diagnostics"));
        Add(General, KeyPlaces.OnFoot | KeyPlaces.Spectate, (GameKey.Console, InputControl.F3, "Console"));
        return actions;
    }

    private readonly record struct KeyAction(string Page, KeyPlaces Places, InputControl Standard, string Label);
}
