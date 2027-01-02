using System.Collections.Immutable;
using Groundwork.Core;
using WorldsYetUnseen.Client;
using WorldsYetUnseen.Interface;

namespace WorldsYetUnseen.Gameplay.Tests;

internal static class WorkScreenTests
{
    private static InventoryStack Stack(ushort slot, InventoryItem item, int quantity = 1) => new(slot, item, (ushort)quantity);

    internal static void OrdersAreMadeTakenAndCanceled()
    {
        var work = new WorkbenchExample(WorkbenchExample.Grid(default), WorkbenchExample.Carry(Stack(0, InventoryItem.Metal, 9), Stack(1, InventoryItem.Stone, 12))).Open();
        Check(work.Show().Page.Gauges is [{ Text: "No order" }] && work.Show().Page.Heading!.Note == "Uses 0.0 of 1.0 kW", "An empty bench");
        work.Press(InputControl.Enter, InputControl.Enter);
        Check(work.Notice == "Chest ordered." && work.Device is { Recipe: WorkbenchRecipe.Chest, Input: 2 } && work.Items.Count(InventoryItem.Metal) == 1, $"Two presses order two: {work.Notice}");
        Check(work.Show().Page.Gauges is [{ Label: "CHEST", Text: "0 finished · 2 to do", Value: 0, Planned: 0.25f }, { Text: "0 %" }], $"{work.Show().Page.Gauges[0]}");
        // The number of each missing item shows without color.
        Check(work.Show().Page.Items[0] is MenuButton { Value: "3 metal, 3 stone missing" } chest && chest.Detail.StartsWith("4 metal · you carry 1, 3 missing\n5 stone · you carry 2, 3 missing\n", StringComparison.Ordinal),
            work.Show().Page.Items[0].ToString());
        Check(work.Press(InputControl.Enter).Notice == "You do not carry enough material." && work.Device.Input == 2, work.Notice);
        Check(work.Press(InputControl.T).Notice == "Nothing is finished yet.", work.Notice);
        work.Power = PowerGrid.Advance(work.Power, 600);
        Check(work.Show().Page.Gauges[0].Text == "1 finished · 1 to do", work.Show().Page.Gauges[0].Text);
        Check(work.Press(InputControl.T).Notice == "Took 1 chest." && work.Items.Count(InventoryItem.Chest) == 1, work.Notice);
        Check(work.Press(InputControl.X).Notice == "Order canceled. Material returned." && work.Items.Count(InventoryItem.Metal) == 5, work.Notice);
        Check(work.Press(InputControl.X).Notice == "There is no order to cancel.", work.Notice);
        Check(work.Press(InputControl.Down).Notice.Length == 0, "A notice ends with the next selection");
        Check(work.Press(InputControl.U).Screen.Device == 0, "The key that opens the recipes closes them");
        work.Open();
        Check(work.Show().Row == 1, "The last recipe stays selected");
        work.Screen.Close();
        work.Screen.Open(WorkbenchExample.Bench);
        Check(work.Press(InputControl.Escape).Screen.Device == 0, "Escape closes a bench that was never shown");
    }

    internal static void ModulesAreFittedAndRemoved()
    {
        var work = new WorkbenchExample(WorkbenchExample.Grid(default, connected: false), WorkbenchExample.Carry()).Open();
        Check(work.Show().Page.Heading!.Note == "Not connected to a generator or battery", work.Show().Page.Heading!.Note);
        Check(work.Press(InputControl.E).Notice == "Select a module in the list first.", work.Notice);
        Check(work.Press(InputControl.Down, InputControl.E).Notice == "You carry no scanner module.", work.Notice);
        work.Items = WorkbenchExample.Carry(Stack(0, InventoryItem.ScannerModule));
        work.Show();
        Check(work.Press(InputControl.E).Notice == "Scanner module fitted. The scanner reaches 10 m." && work.Items.HasScannerModule, work.Notice);
        Check(work.Show().Page.Actions[3] is { Label: "Remove module", Unavailable: null }, "A fitted module can be removed");
        Check(work.Press(InputControl.E).Notice == "Scanner module removed. The scanner reaches 5 m." && !work.Items.HasScannerModule, work.Notice);
    }

    internal static void AFullBenchAndAShortageSayWhatHelps()
    {
        var work = new WorkbenchExample(WorkbenchExample.Grid(new(0, default, 0, 0, PowerRules.WorkbenchPieces, WorkbenchRecipe.Chest)),
            WorkbenchExample.Carry(Stack(0, InventoryItem.Metal, 20), Stack(1, InventoryItem.Stone, 40), Stack(2, InventoryItem.Coal, 20))).Open();
        Check(work.Press(InputControl.Enter).Notice == "The workbench holds up to 8 pieces. Take the finished ones first.", work.Notice);
        Check(work.Press(InputControl.Down, InputControl.Enter).Notice == "The workbench still holds chest. Take or cancel it first.", work.Notice);
        work = new WorkbenchExample(WorkbenchExample.Grid(new(0, default, 0, 1, 0, WorkbenchRecipe.Chest), running: false), WorkbenchExample.Carry()).Open();
        Check(work.Show().Page.Heading!.Note == "POWER SHORTAGE: 1.0 kW missing", work.Show().Page.Heading!.Note);
        // The present panel says all of it.
        var panel = WorkbenchScreen.Panel(work.Show(), work.Keys);
        Check(panel.StartsWith("Workbench\nCHEST 0 finished · 1 to do\nNEXT PIECE 0 %\nPOWER SHORTAGE: 1.0 kW missing\n\n> Chest · 4 metal, 5 stone missing\n    4 metal · you carry 0, 4 missing\n", StringComparison.Ordinal), panel);
    }

    internal static void WaypointsAreNamedFollowedAndDeleted()
    {
        var map = new WaypointExample(WaypointState.Empty).Open();
        Check(map.Show().Page.Items is [MenuButton { Label: "Home beacon", Value: "248 m · +166° behind" }], $"{map.Show().Page.Items[0]}");
        Check(map.Press(InputControl.Enter).Screen.Notice == "The home beacon always shows." && map.Press(InputControl.X).Screen.Notice == "The home beacon cannot be renamed or deleted.", map.Screen.Notice);
        // The key that asks for the name is not a part of it.
        Check(map.Press(InputControl.N).Show() is { Mode: MenuMode.Edit, Draft: "Waypoint 1", Page.Title: "Name this waypoint", IsMarked: true }, $"{map.Show()}");
        map.Press(InputControl.End, InputControl.M);
        map.Send(MenuKeys.Read(WaypointExample.Input(InputControl.N, InputControl.LeftShift), typing: true));
        Check(map.Show().Draft == "Waypoint 1mN", map.Show().Draft);
        map.Press(InputControl.Enter);
        Check(map.State.Items is [{ Name: "Waypoint 1mN" }] && map.State.Target == 0 && map.Screen.Notice == "Waypoint 1mN set here.", map.Screen.Notice);
        Check(map.Press(InputControl.N, InputControl.Escape).Show() is { Mode: MenuMode.Browse, Page.Title: WaypointScreen.Title } && map.State.Items.Length == 1, "Escape goes back to the list");

        Check(map.Press(InputControl.N, InputControl.Enter, InputControl.Down).Show() is { Row: 1, Page.Heading.Note: "2/16" }, $"{map.Show().Row}");
        Check(map.Press(InputControl.Enter).State.Target == 0 && map.Screen.Notice == "Showing the way to Waypoint 1mN.", map.Screen.Notice);
        Check(map.Show().Page.Items[1] is MenuButton { Value: "0 m · shown" }, $"{map.Show().Page.Items[1]}");
        Check(map.Press(InputControl.Enter).State.Target is null && map.Screen.Notice == "Showing only the home beacon.", map.Screen.Notice);

        // A wrong name keeps what was typed and says why.
        map.Press(InputControl.R, InputControl.End, InputControl.Backspace, InputControl.Backspace, InputControl.Enter);
        Check(map.Show() is { Mode: MenuMode.Edit, Draft: "Waypoint 1", Page: var asked } && asked.Items[0].Error == "Another waypoint already has this name.", $"{map.Show()}");
        map.Press(InputControl.Digit2, InputControl.Enter);
        Check(map.State.Items[0].Name == "Waypoint 12" && map.Show().Selected?.Label == "Waypoint 12" && map.Screen.Notice == "Renamed to Waypoint 12.", map.Screen.Notice);

        map.Press(InputControl.X, InputControl.Enter);
        Check(map.State.Items.Length == 2, "A deletion starts on the safe answer");
        map.Press(InputControl.X, InputControl.Right, InputControl.Enter);
        Check(map.State.Items is [{ Name: "Waypoint 1" }] && map.Screen.Notice == "Waypoint 12 deleted." && map.Screen.IsOpen, map.Screen.Notice);
        map.Press(InputControl.N, InputControl.C, InputControl.Enter);
        Check(map.State.Items is [_, { Name: "c" }], $"A typed name takes the place of the suggested one: {map.Screen.Notice}");
        Check(!map.Press(InputControl.M).Screen.IsOpen, "The key that opens the list closes it");
    }

    internal static void WaypointsNameEveryRefusal()
    {
        var full = WaypointExample.Places([.. Enumerable.Range(1, WaypointState.Maximum).Select(static number => ($"Waypoint {number}", WaypointExample.At(number, 0)))]);
        var map = new WaypointExample(full).Open();
        Check(map.Press(InputControl.N).Screen.Notice == "All 16 waypoints are in use. Delete one first." && !map.Screen.IsTyping, map.Screen.Notice);
        map = new WaypointExample(WaypointState.Empty) { Climbing = true }.Open();
        Check(map.Press(InputControl.N).Screen.Notice == "Finish the climb before you set a waypoint.", map.Screen.Notice);
        map = new WaypointExample(full) { Refusal = "This world is read-only." }.Open();
        foreach (var key in new[] { InputControl.N, InputControl.R, InputControl.X, InputControl.Enter })
            Check(map.Press(InputControl.Home, InputControl.Down, key).Screen.Notice == "This world is read-only." && map.State == full, $"{key}: {map.Screen.Notice}");
        // What the player saw is gone.
        var gone = new WaypointCommand(WaypointAction.Delete, new(WaypointExample.At(1, 1), "Elsewhere")).Apply(full, WaypointExample.Here);
        Check(gone is { Next: null, Message: "This waypoint no longer exists." }, gone.Message);

        var panel = WaypointScreen.Panel(new WaypointExample(full).Open().Press(InputControl.End).Show(), KeyBindings.Standard);
        Check(panel.StartsWith("Waypoints 16/16\n\n  Waypoint 10 · 10 m", StringComparison.Ordinal) && panel.Contains("\n> Waypoint 16 · 16 m · 0° ahead · shown\n", StringComparison.Ordinal), panel);
    }

    internal static void TheMouseWorksBothScreens()
    {
        foreach (var room in new[] { InterfacePage.Fit(1920, 1080), InterfacePage.Fit(960, 540) })
        {
            var work = new WorkbenchExample(WorkbenchExample.Grid(default), WorkbenchExample.Carry(Stack(0, InventoryItem.Metal, 20), Stack(1, InventoryItem.Coal, 9), Stack(2, InventoryItem.Stone, 20))) { Room = room }.Open();
            Click(Places(work.Show()).Item(1), events => work.Send(events));
            Check(work.Show().Row == 1 && work.Device.Input == 0, "A click only selects");
            Click(Places(work.Show()).Action(0), events => work.Send(events));
            Check(work.Device is { Recipe: WorkbenchRecipe.ScannerModule, Input: 1 }, work.Notice);
            Click(Places(work.Show()).Item(1), events => work.Send(events), twice: true);
            Check(work.Device.Input == 2, work.Notice);

            var map = new WaypointExample(WaypointState.Empty) { Room = room }.Open();
            Click(Places(map.Show()).Action(1), events => map.Send(events));
            Check(map.Show().Mode == MenuMode.Edit, "The mouse asks for a name");
            Click(Places(map.Show()).Action(0), events => map.Send(events));
            Check(map.State.Items.Length == 1 && map.Screen is { IsOpen: true, IsTyping: false }, "And accepts it");
            Click(Places(map.Show()).Action(1), events => map.Send(events));
            Click(Places(map.Show()).Back, events => map.Send(events));
            Check(map.State.Items.Length == 1 && map.Screen is { IsOpen: true, IsTyping: false }, "And goes back");

            MenuLayout Places(MenuState state) => new(state.Page, room, state.First);
            void Click(Box box, Action<MenuEvent[]> send, bool twice = false)
            {
                var (x, y) = ((box.Left + box.Width / 2) * room.Scale, (box.Top + box.Height / 2) * room.Scale);
                send([MenuEvent.Down(x, y)]);
                send([MenuEvent.Up(x, y)]);
                if (!twice)
                    return;
                send([MenuEvent.DownTwice(x, y)]);
                send([MenuEvent.Up(x, y)]);
            }
        }
    }

    internal static void EveryPageFitsEveryWindow()
    {
        foreach (var (name, show) in PackExample.All().Concat(WorkbenchExample.All()).Concat(WaypointExample.All()))
            Interface.Tests.ViewTests.Fits(name, page =>
            {
                var view = new MenuView(new Interface.Tests.ViewTests.WideMeasure());
                view.Update(show(page), page);
                return view;
            });
    }

    internal static void UnchangedScreensDoNoWork()
    {
        var work = new WorkbenchExample(WorkbenchExample.Grid(default), WorkbenchExample.Carry()).Open();
        var map = new WaypointExample(WaypointState.Empty).Open();
        var (bench, list) = (work.Show(), map.Show());
        Check(ReferenceEquals(bench, work.Show()) && ReferenceEquals(list.Page, map.Show().Page), "An unchanged screen is built again");
    }

    private static void Check(bool value, string message)
    {
        if (!value)
            throw new InvalidOperationException(message);
    }
}
