using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using static WorldsYetUnseen.Interface.Tests.Program;

namespace WorldsYetUnseen.Interface.Tests;

internal static partial class ViewTests
{
    /// <summary>Wider than both fonts of the design, so a text that fits here also fits in the game.</summary>
    internal sealed class WideMeasure : ITextMeasure
    {
        public TextSize Measure(string text, in TextStyle style, float maximumWidth = float.PositiveInfinity)
        {
            var character = style.Size * (style.Font == TextFont.Condensed ? 0.5f : 0.6f);
            var across = Math.Max(1, (int)Math.Min(maximumWidth / character, 1_000_000));
            int lines = 0, longest = 0;
            foreach (var line in text.Split('\n'))
            {
                lines += Math.Max(1, (line.Length + across - 1) / across);
                longest = Math.Max(longest, Math.Min(line.Length, across));
            }
            if (style.MaximumLines > 0)
                lines = Math.Min(lines, style.MaximumLines);
            return new(longest * character, lines * style.Size * 1.2f);
        }
    }

    private sealed class FailingView(ITextMeasure measure) : InterfaceView<SpecimenState>(measure)
    {
        internal bool Fails = true;

        protected override void Draw(SpecimenState state, in InterfacePage page, Sketch sketch)
        {
            sketch.Fill(page.Content, page.Palette.Panel);
            if (Fails)
                throw new InvalidOperationException("Broken view");
        }

        protected override void Describe(SpecimenState state, StringBuilder text) => text.Append(state.Title).Append('\n');
    }

    /// <summary>Every view of the game with a typical state. Add new views here.</summary>
    private static IEnumerable<(string Name, Func<InterfacePage, IInterfaceView> Show)> Views()
    {
        yield return ("specimen", page =>
        {
            var view = new SpecimenView(new WideMeasure());
            view.Update(new("Anzeigen und Schrift"), page);
            return view;
        });
        foreach (var (name, state) in ConsoleTests.Examples())
            yield return (name, page =>
            {
                var view = new ConsoleView(new WideMeasure());
                view.Update(state, page);
                return view;
            });
        foreach (var (name, state) in PerformanceTests.Examples())
            yield return (name, page =>
            {
                var view = new PerformanceView(new WideMeasure());
                view.Update(state, page);
                return view;
            });
        foreach (var (name, show) in Gameplay.Tests.PackExample.All().Select(static example => ($"pack-{example.Name}", example.Show))
            .Concat(Gameplay.Tests.WorkbenchExample.All().Select(static example => ($"workbench-{example.Name}", example.Show)))
            .Concat(Gameplay.Tests.WaypointExample.All().Select(static example => ($"waypoints-{example.Name}", example.Show))))
            yield return (name, page =>
            {
                var view = new MenuView(new WideMeasure());
                view.Update(show(page), page);
                return view;
            });
        foreach (var (name, state) in MenuSpecimen.States())
            yield return ($"menu-{name}", page =>
            {
                var view = new MenuView(new WideMeasure());
                view.Update(MenuSpecimen.InView(state, page), page);
                return view;
            });
        foreach (var (name, menu, row) in StartSpecimen.Pages())
            yield return ($"start-{name}", page =>
            {
                var view = new MenuView(new WideMeasure());
                view.Update(StartSpecimen.Show(menu, row, page), page);
                return view;
            });
        foreach (var (name, state) in StartSpecimen.Loading())
            yield return ($"start-{name}", page =>
            {
                var view = new LoadingView(new WideMeasure());
                view.Update(state, page);
                return view;
            });
    }

    internal static void EveryViewFitsEveryWindow()
    {
        foreach (var (name, show) in Views())
        foreach (var (width, height) in new[] { (960, 540), (1920, 1080), (3840, 2160), (5120, 2160) })
        foreach (var player in new[] { 1f, 2f })
        {
            var page = InterfacePage.Fit(width, height, 1, player);
            var window = new Box(0, 0, page.Width, page.Height);
            var view = show(page);
            Check(view.Marks.Length > 0 && view.Mirror.Length > 0, $"{name} is empty");
            foreach (ref readonly var mark in view.Marks)
            {
                var place = $"{name} at {width} x {height}, {player}: {mark}";
                Check(window.Contains(mark.Box), $"Outside of the window: {place}");
                Check(mark.Clip is not { } clip || mark.Kind != MarkKind.Text || clip.Contains(mark.Box), $"Cut off: {place}");
                Check(mark.Kind != MarkKind.Text || mark.Style.Size >= Metrics.SmallestText && mark.Style.Size * page.Scale >= Metrics.SmallestText, $"Too small: {place}");
            }
        }
    }

    internal static void UnchangedViewsDoNoWork()
    {
        var view = new SpecimenView(new WideMeasure());
        var page = InterfacePage.Fit(1920, 1080);
        SpecimenState first = new("Eins"), same = new("Eins"), other = new("Zwei");
        Check(view.Update(first, page) && !view.Update(same, page), "Equal states are one state");
        var mirror = view.Mirror;
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var round = 0; round < 1000; round++)
            view.Update((round & 1) == 0 ? first : same, page);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(allocated == 0, $"An unchanged view allocated {allocated} bytes");
        Check(view.Revision == 1, "An unchanged view was drawn again");

        Check(view.Update(same, page with { HighContrast = true }) && view.Revision == 2, "Another page draws again");
        Check(ReferenceEquals(mirror, view.Mirror), "The page does not change the text");
        Check(view.Update(other, page) && view.Mirror.StartsWith("Zwei", StringComparison.Ordinal), "Another state draws again");
    }

    internal static void AFailedDrawingIsRepeated()
    {
        var view = new FailingView(new WideMeasure());
        var page = InterfacePage.Fit(1920, 1080);
        Refused<InvalidOperationException>(() => view.Update(new("Eins"), page), "The error is not hidden");
        Check(view.Revision == 0, "A failed drawing is no revision");
        view.Fails = false;
        Check(view.Update(new("Eins"), page) && view.Marks.Length == 1 && view.Mirror == "Eins", "The same state is drawn after an error");
    }

    internal static void ClipsInsideEachOtherKeepTheirCommonPart()
    {
        var sketch = new Sketch(new WideMeasure());
        var box = new Box(0, 0, 10, 10);
        using (sketch.Clip(new(0, 0, 8, 8)))
        {
            using (sketch.Clip(new(4, 4, 20, 20)))
                sketch.Fill(box, default);
            sketch.Fill(box, default);
        }
        sketch.Fill(box, default);
        Check(sketch.Marks[0].Clip == new Box(4, 4, 8, 8) && sketch.Marks[1].Clip == new Box(0, 0, 8, 8) && sketch.Marks[2].Clip is null, "Clips");
    }

    internal static void TextBelowTheSmallestSizeIsRefused() =>
        Refused<ArgumentOutOfRangeException>(() => new Sketch(new WideMeasure()).Write(new(0, 0, 100, 100), "a", new(TextFont.Text, 17), default), "Small text");

    internal static void EveryIconHasAPathInsideItsField()
    {
        foreach (var icon in Icons.All)
        {
            var path = Icons.Path(icon);
            Check(path.StartsWith('M'), $"{icon} starts nowhere");
            foreach (Match number in Numbers().Matches(path))
                Check(double.Parse(number.Value, CultureInfo.InvariantCulture) is >= 0 and <= Icons.Field, $"{icon} leaves its field");
        }
        Refused<ArgumentOutOfRangeException>(() => Icons.Path(Icon.None), "No icon has no path");
    }

    [GeneratedRegex(@"-?[0-9.]+")]
    private static partial Regex Numbers();
}
