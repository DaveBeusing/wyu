using System.Collections.Immutable;
using System.Diagnostics;
using System.Text;
using Groundwork.Core;
using WorldsYetUnseen.Client;
using WorldsYetUnseen.Interface;
using static WorldsYetUnseen.Gameplay.Tests.PackExample;

namespace WorldsYetUnseen.Gameplay.Tests;

/// <summary>The pages inside a world with the input of the window, as the game draws them and as words.</summary>
internal static class GamePagesTests
{
    private static readonly InterfacePage Window = InterfacePage.Fit(1600, 900);

    private sealed class View : IPageView
    {
        public bool HasFailed { get; set; }
        public InterfacePage Page { get; set; } = Window;
        internal MenuState? Menu { get; private set; }
        internal int Published { get; private set; }
        public void SetMenu(MenuState? state) => Menu = state;
        public void Publish() => Published++;
    }

    private sealed class Host
    {
        private ulong _sequence;
        private InputPoint _place;
        internal readonly View? View;
        internal readonly GamePages Pages;
        internal string? Panel, Mirror;
        internal bool Typing;
        internal long Time = 1;

        internal Host(bool drawn)
        {
            View = drawn ? new() : null;
            Pages = new(View, text => (Panel, Mirror) = (text, null), text => Mirror = text, wanted => Typing = wanted);
        }

        internal InputSnapshot Input(params ImmutableArray<InputEvent> events) => new(++_sequence, events, [], _place, false);
        internal InputEvent Event(InputEventKind kind, InputControl control, InputDevice device = InputDevice.Keyboard) => new(kind, device, control, ++_sequence, Time, default, 0);
        internal InputSnapshot Key(InputControl control) => Input(Event(InputEventKind.Pressed, control));

        /// <summary>The window reports a place only with a movement.</summary>
        internal InputSnapshot MoveTo(Box box)
        {
            _place = new((int)((box.Left + box.Width / 2) * Window.Scale), (int)((box.Top + box.Height / 2) * Window.Scale));
            return Input(Event(InputEventKind.PointerMoved, InputControl.None, InputDevice.Mouse) with { Position = _place });
        }

        internal InputSnapshot Click() =>
            Input(Event(InputEventKind.Pressed, InputControl.PointerPrimary, InputDevice.Mouse), Event(InputEventKind.Released, InputControl.PointerPrimary, InputDevice.Mouse));
    }

    internal static void TheMouseMovesAStack()
    {
        var host = new Host(drawn: true);
        var pack = new PackExample(Pack([new(0, InventoryItem.Coal, 5), new(1, InventoryItem.Ore, 30)], [], Chest(1, 2))) { Room = host.Pages.Room };
        pack.Open();
        Show();
        Check(host.View!.Menu is { Page.Id: PackScreen.PageId } && host is { Panel: null, Typing: false } && host.Mirror!.Contains("> Coal ×5", StringComparison.Ordinal), $"The pack is not drawn: {host.Mirror}");

        var row = new MenuLayout(pack.Show().Page, Window, 0, 0, false).Item(1);
        Send(host.MoveTo(row));
        Send(host.Click());
        Check(pack.Command is null && host.View.Menu!.Selected?.Label == "Ore" && host.Mirror!.Contains("> Ore ×30", StringComparison.Ordinal), "One click selects");
        host.Time += Stopwatch.Frequency;
        Send(host.Click());
        Check(pack.Command is null, "Two slow clicks are not a double click");
        host.Time += Stopwatch.Frequency / 5;
        Send(host.Click());
        Check(pack.Command is { Action: InventoryAction.Transfer, Quantity: 30 } && host.View.Menu!.Page.Items.Count == 1, "A double click stores the stack");

        // Something else changes the world while the page is open.
        pack.Items = pack.Items with { Revision = pack.Items.Revision + 1, Carried = [new(0, InventoryItem.Coal, 9)] };
        pack.Show();
        Show();
        Check(host.View.Menu is { Selected: MenuButton { Value: "×9" } } && host.Mirror!.Contains("> Coal ×9", StringComparison.Ordinal), "The page shows an old world");
        var published = host.View.Published;
        Show();
        Check(host.View.Published == published, "An unchanged page is published again");

        Send(host.Key(InputControl.Escape));
        Check(!pack.Screen.IsOpen, "Escape does not close the pack");
        host.Pages.Close();
        Check(host.View.Menu is null && host is { Panel: null, Mirror: null }, "The closed page stays");

        void Send(InputSnapshot input)
        {
            pack.Send(host.Pages.Read(input));
            if (pack.Screen.IsOpen)
                Show();
        }

        void Show() => host.Pages.Show(pack.Show(), PackScreen.Panel(pack.Show()));
    }

    internal static void NamesTakeTypedCharacters()
    {
        var host = new Host(drawn: true);
        var map = new WaypointExample(WaypointState.Empty) { Room = host.Pages.Room }.Open();
        Show();
        Send(host.Key(InputControl.N));
        Check(host.Typing && map.Screen.IsTyping && host.View!.Menu is { Mode: MenuMode.Edit }, "A name needs the characters of the window");
        for (var press = 0; press < 12; press++)
            Send(host.Key(InputControl.Backspace));
        // The key alone is no text, and the character decides, as on a keyboard that is not English.
        Send(host.Input(host.Event(InputEventKind.Pressed, InputControl.Y), host.Event(InputEventKind.CharacterTyped, InputControl.None) with { Character = new('Z') }));
        Send(host.Key(InputControl.Enter));
        Check(map.State.Items is [{ Name: "Z" }] && !host.Typing, "The typed name is lost or the window still types");
        Send(host.Key(InputControl.N));
        host.Pages.Close();
        Check(!host.Typing && host.View!.Menu is null, "A page that the game closes still types");

        void Send(InputSnapshot input)
        {
            map.Send(host.Pages.Read(input, map.Screen.IsTyping));
            Show();
        }

        void Show() => host.Pages.Show(map.Show(), WaypointScreen.Panel(map.Show(), KeyBindings.Standard), map.Screen.IsTyping);
    }

    internal static void WithoutTheInterfaceOnlyWordsAndKeysStay()
    {
        var host = new Host(drawn: false);
        var bench = new WorkbenchExample(WorkbenchExample.Grid(default), WorkbenchExample.Carry(new InventoryStack(0, InventoryItem.Metal, 20))).Open();
        Show();
        Check(host is { Mirror: null } && host.Panel!.StartsWith("Workbench\n", StringComparison.Ordinal), $"The panel shows {host.Panel}");
        Check(host.Pages.Read(host.Click()).Length == 0 && host.Pages.Read(host.Key(InputControl.N), text: true).Length == 2, "The panel has other input than before");
        var words = host.Panel;
        host.Panel = "A notice of the game";
        Show();
        Check(host.Panel == words, "A notice stays in the place of an open page");
        host.Pages.Show(bench.Show(), "name", text: true);
        Check(!host.Typing, "The panel reads the keys itself");
        host.Pages.Close();
        Check(host.Panel is null, "The closed panel stays");

        // A graphics failure in the middle brings the words back.
        host = new Host(drawn: true);
        Show();
        host.View!.HasFailed = true;
        Show();
        Check(host.Panel is not null && host.Pages.Read(host.Click()).Length == 0, "A failed interface leaves nothing to read");

        void Show() => host.Pages.Show(bench.Show(), WorkbenchScreen.Panel(bench.Show(), KeyBindings.Standard));
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
