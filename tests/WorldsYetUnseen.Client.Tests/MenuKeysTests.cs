using Groundwork.Core;
using WorldsYetUnseen.Interface;

namespace WorldsYetUnseen.Client.Tests;

/// <summary>The menus of the interface together with the keys that the player chose.</summary>
internal static class MenuKeysTests
{
    private static readonly InterfacePage Room = InterfacePage.Fit(1920, 1080);

    private sealed class FixedMeasure : ITextMeasure
    {
        public TextSize Measure(string text, in TextStyle style, float maximumWidth = float.PositiveInfinity) => new(Math.Min(maximumWidth, text.Length * 10), style.Size * 1.2f);
    }

    internal static void ChangedKeysShowInEveryHint()
    {
        var keys = KeyBindings.Standard.With(GameKey.Transfer, InputControl.K);
        var page = new MenuPage("pack", "Pack") { Items = [new MenuButton("basalt", "Basalt")], Actions = [new("transfer", "Transfer") { Shortcut = Shortcut(keys, GameKey.Transfer) }] };
        var (menu, view) = (new Menu(), new MenuView(new FixedMeasure()));
        view.Update(menu.Show(page, Room), Room);
        Check(view.Mirror.Contains("Transfer [K]", StringComparison.Ordinal) && view.Marks.ToArray().Any(mark => mark.Text == "K"), "The new key is shown");
        Check(menu.Handle([Press(InputControl.T)]).Count == 0, "The old key does nothing");
        Check(menu.Handle([Press(InputControl.K)]) is [{ Kind: MenuRequestKind.Activate, Id: "transfer" }], "The new key works");
    }

    internal static void KeyFieldsKeepTheRulesOfTheKeys()
    {
        var keys = KeyBindings.Standard;
        string? error = null;
        var menu = new Menu();
        foreach (var (control, allowed) in new[] { (InputControl.Enter, false), (InputControl.T, false), (InputControl.Up, false), (InputControl.F7, true) })
        {
            menu.Show(Page(), Room);
            menu.Handle([Press(InputControl.Enter)]);
            menu.Show(Page(), Room);
            var request = menu.Handle([Press(control)]);
            Check(request is [{ Kind: MenuRequestKind.Key, Id: "Diagnostics" }], $"{control} reaches the game");
            error = KeyBindings.Refuse(GameKey.Diagnostics, (InputControl)request[0].Value);
            Check(error is null == allowed, $"{control}: {error}");
            if (error is null)
                keys = keys.With(GameKey.Diagnostics, (InputControl)request[0].Value);
            Check(menu.Show(Page(), Room).Focused is MenuKeyField field && field.Error == error && field.Key == keys[GameKey.Diagnostics].ToString(), "The field shows the answer");
        }

        MenuPage Page() => new("keys", "Keys") { Items = [new MenuKeyField(nameof(GameKey.Diagnostics), KeyBindings.Label(GameKey.Diagnostics), keys[GameKey.Diagnostics].ToString()) { Error = error }] };
    }

    private static MenuShortcut Shortcut(KeyBindings keys, GameKey key) => new((int)keys[key], keys[key].ToString());

    private static MenuEvent Press(InputControl control) => MenuEvent.Press(control switch
    {
        InputControl.Enter => MenuKey.Enter,
        InputControl.Up => MenuKey.Up,
        _ => MenuKey.Other,
    }, (int)control);

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
