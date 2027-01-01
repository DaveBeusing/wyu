using System.Text;

namespace WorldsYetUnseen.Interface;

public sealed record SpecimenState(string Title);

/// <summary>All colors, sizes and icons of the design on one page. It is the example for new views.</summary>
public sealed class SpecimenView(ITextMeasure measure) : InterfaceView<SpecimenState>(measure)
{
    private const string Sentence = "Öffne die Schleuse erst, wenn der Druck 101,3 kPa erreicht.";
    private const string Detail = "Außen: -40 °C, Wind 12 m/s. Größe „M“ passt.";

    protected override void Draw(SpecimenState state, in InterfacePage page, Sketch sketch)
    {
        var palette = page.Palette;
        var panel = page.Content;
        sketch.Fill(panel, palette.Menu, Metrics.Corner);
        var inside = panel.Inset(Metrics.Step * 2);
        using var clip = sketch.Clip(panel);

        var y = inside.Top;
        Line(state.Title, TextStyle.Heading with { MaximumLines = 1 }, palette.Paper);
        Line(Sentence, TextStyle.Body, palette.Paper);
        Line(Detail, TextStyle.Secondary, palette.Muted);
        Line("SAUERSTOFF 87 %  ·  HÖHE 1,2 km", TextStyle.Number, palette.Paper);

        (string Name, Tone Tone)[] tones =
        [
            ("PAPER", palette.Paper), ("MUTED", palette.Muted), ("SIGNAL", palette.Signal), ("DANGER", palette.Danger),
            ("COLD", palette.Cold), ("HEAT", palette.Heat), ("GOOD", palette.Good),
        ];
        var columns = page.IsCompact ? 4 : tones.Length;
        Grid(tones.Length, columns, 32, (index, cell) => sketch.Write(cell, tones[index].Name, TextStyle.Label, tones[index].Tone));
        Grid(Icons.All.Count, Icons.All.Count, 32, (index, cell) => sketch.Draw(Icons.All[index], cell.Left, cell.Top, palette.Paper));

        // A selected row: the fill, the icon and the word say the same.
        var row = Box.At(inside.Left, y, inside.Width, 40);
        sketch.Fill(row, palette.Signal, Metrics.Corner);
        sketch.Draw(Icon.Done, row.Left + Metrics.Step, row.Top + Metrics.Step, palette.Ink);
const string selected = "AUSGEWÄHLT";
        var height = sketch.Measure(selected, TextStyle.Label).Height;
        sketch.Write(new(row.Left + Metrics.Step * 5, row.Top + (row.Height - height) / 2, row.Right, row.Bottom), selected, TextStyle.Label, palette.Ink);

        void Line(string text, in TextStyle style, Tone tone) =>
            y += sketch.Write(new(inside.Left, y, inside.Right, inside.Bottom), text, style, tone).Height + Metrics.Step;

        void Grid(int count, int across, float height, Action<int, Box> draw)
        {
            var width = inside.Width / across;
            for (var index = 0; index < count; index++)
                draw(index, Box.At(inside.Left + index % across * width, y + index / across * height, width, height));
            y += (count + across - 1) / across * height + Metrics.Step;
        }
    }

    protected override void Describe(SpecimenState state, StringBuilder text) =>
        text.Append(state.Title).Append('\n').Append(Sentence).Append('\n').Append(Detail).Append('\n').Append("Ausgewählt");
}
