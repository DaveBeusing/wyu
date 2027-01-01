using System.Globalization;
using System.Text;

namespace WorldsYetUnseen.Interface;

/// <summary>What is loading.</summary>
/// <param name="World">Name of the world.</param>
/// <param name="Step">What happens now, such as "Shaping the ground".</param>
public sealed record LoadingState(string World, string Step)
{
    public ulong? Seed { get; init; }
    /// <summary>How many parts of this step are ready.</summary>
    public int Ready { get; init; }
    /// <summary>All parts of this step, or 0 when nobody knows. Then no progress shows, because it would be invented.</summary>
    public int Total { get; init; }
}

/// <summary>Covers the whole window until the world is there.</summary>
public sealed class LoadingView(ITextMeasure measure) : InterfaceView<LoadingState>(measure)
{
    protected override void Draw(LoadingState state, in InterfacePage page, Sketch sketch)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(sketch);
        var palette = page.Palette;
        sketch.Fill(new(0, 0, page.Width, page.Height), palette.Ink with { Alpha = 255 });
        var content = page.Content;
        var box = Box.At(content.Left, content.Bottom - 148, Math.Min(content.Width, 720), 148);
        sketch.Write(box, state.World, TextStyle.Heading with { MaximumLines = 1 }, palette.Paper);
        if (state.Seed is { } seed)
            sketch.Write(box with { Top = box.Top + 48 }, $"Seed {seed.ToString(CultureInfo.InvariantCulture)}", TextStyle.Secondary with { MaximumLines = 1 }, palette.Muted);
        var line = box with { Top = box.Top + 92, Bottom = box.Top + 124 };
        sketch.Write(line with { Right = line.Right - 200 }, state.Step, TextStyle.Body with { MaximumLines = 1 }, palette.Paper);
        if (state.Total <= 0)
            return;
        sketch.Write(line with { Left = line.Right - 192 }, Progress(state), TextStyle.Number with { MaximumLines = 1, Alignment = TextAlignment.Right }, palette.Paper);
        var bar = Box.At(box.Left, box.Bottom - 12, box.Width, 8);
        sketch.Outline(bar, palette.Muted, corner: Metrics.Corner);
        if (Math.Clamp(state.Ready, 0, state.Total) is > 0 and var ready)
            sketch.Fill(bar with { Right = bar.Left + bar.Width * ready / state.Total }, palette.Signal, Metrics.Corner);
    }

    protected override void Describe(LoadingState state, StringBuilder text)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(text);
        text.Append("Loading ").Append(state.World).Append('\n');
        if (state.Seed is { } seed)
            text.Append(CultureInfo.InvariantCulture, $"Seed {seed}\n");
        text.Append(state.Step).Append('\n');
        if (state.Total > 0)
            text.Append(Progress(state)).Append('\n');
    }

    private static string Progress(LoadingState state) => string.Create(CultureInfo.InvariantCulture, $"{Math.Clamp(state.Ready, 0, state.Total)} of {state.Total}");
}
