namespace WorldsYetUnseen.Interface;

/// <summary>Every view with a typical state, for previews and tests. A new view belongs here.</summary>
public static class ViewCatalogue
{
    public sealed record Entry(string Name, Func<ITextMeasure, InterfacePage, IInterfaceView> Show);

    public static IReadOnlyList<Entry> All { get; } =
    [
        new("specimen", (measure, page) => Show(new SpecimenView(measure), new("Anzeigen und Schrift"), page)),
    ];

    private static InterfaceView<TState> Show<TState>(InterfaceView<TState> view, TState state, in InterfacePage page)
        where TState : IEquatable<TState>
    {
        view.Update(state, page);
        return view;
    }
}
