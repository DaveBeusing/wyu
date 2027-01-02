using Groundwork.Core;
using WorldsYetUnseen.Client;
using WorldsYetUnseen.Interface;
using WorldsYetUnseen.Interface.Tests;

namespace WorldsYetUnseen.Gameplay.Tests;

/// <summary>Pack, workbench, waypoints and building with values of the real rules.</summary>
internal static class GamePagePictures
{
    private static IEnumerable<(string Name, Func<InterfacePage, MenuState> Show)> Menus() =>
        PackExample.All().Select(static example => ($"pack-{example.Name}", example.Show))
            .Concat(WorkbenchExample.All().Select(static example => ($"workbench-{example.Name}", example.Show)))
            .Concat(WaypointExample.All().Select(static example => ($"waypoints-{example.Name}", example.Show)));

    internal static int Write(string directory)
    {
        Directory.CreateDirectory(directory);
        var drawing = new InterfaceDrawing(Pictures.ReadArt());
        foreach (var (name, show) in Menus())
            Pictures.Write(directory, drawing, name, (measure, page) => Show(new MenuView(measure), show(page), page));
        foreach (var (name, state) in BuildExample.All())
            Pictures.Write(directory, drawing, name, (measure, page) => Show(new HudView(measure), BuildExample.Still(state), page));
        return 0;

        static IInterfaceView Show<TState>(InterfaceView<TState> view, TState state, InterfacePage page) where TState : IEquatable<TState>
        {
            view.Update(state, page);
            return view;
        }
    }

    internal static void EveryPageWorksWithOneDeviceAlone()
    {
        foreach (var (name, show) in Menus())
            PageUse.Works(name, show(InterfacePage.Fit(1920, 1080)).Page, static key => MenuKeys.Read(WaypointExample.Input(Key(key)))[0]);

        static InputControl Key(MenuKey key) => Enum.Parse<InputControl>(key.ToString());
    }
}
