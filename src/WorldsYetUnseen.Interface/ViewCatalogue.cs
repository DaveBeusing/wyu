namespace WorldsYetUnseen.Interface;

/// <summary>Every view with a typical state, for previews and tests. A new view belongs here.</summary>
public static class ViewCatalogue
{
    public sealed record Entry(string Name, Func<ITextMeasure, InterfacePage, IInterfaceView> Show);

    public static IReadOnlyList<Entry> All { get; } =
    [
        new("specimen", (measure, page) => Show(new SpecimenView(measure), new("Anzeigen und Schrift"), page)),
        .. MenuSpecimen.States().Select(entry => new Entry($"menu-{entry.Name}", (measure, page) => Show(new MenuView(measure), MenuSpecimen.InView(entry.State, page), page))),
        .. StartSpecimen.Pages().Concat(SettingsSpecimen.Pages()).Select(entry =>
            new Entry($"page-{entry.Name}", (measure, page) => Show(new MenuView(measure), StartSpecimen.Show(entry.Page, entry.Row, page), page))),
        .. StartSpecimen.Loading().Select(entry => new Entry($"page-{entry.Name}", (measure, page) => Show(new LoadingView(measure), entry.State, page))),
    ];

    private static InterfaceView<TState> Show<TState>(InterfaceView<TState> view, TState state, in InterfacePage page)
        where TState : IEquatable<TState>
    {
        view.Update(state, page);
        return view;
    }
}
