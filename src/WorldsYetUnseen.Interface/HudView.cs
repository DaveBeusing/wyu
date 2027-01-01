using System.Globalization;
using System.Text;

namespace WorldsYetUnseen.Interface;

/// <summary>
/// The display on foot: reticle, target, vitals, notices and tool. The places are those of docs/ui-design.md. Three columns
/// never meet, and inside the middle one the more important part keeps its room.
/// </summary>
public sealed class HudView(ITextMeasure measure) : InterfaceView<HudFrame>(measure)
{
    /// <summary>Free space from the middle of the window to the first panel below it.</summary>
    public const float ReticleSpace = 28;
    private const float Gap = Metrics.Step, Inner = 12, SegmentHeight = 8, Arrow = 14;

    protected override void Draw(HudFrame state, in InterfacePage page, Sketch sketch)
    {
        ArgumentNullException.ThrowIfNull(sketch);
        var content = page.Content;
        var side = page.IsCompact ? 256f : 288f;
        var middle = page.Width / 2;
        var width = Math.Min(560, page.Width - 2 * (page.Margin + side + Gap * 2));
        var column = new Box(middle - width / 2, page.Height / 2 + ReticleSpace, middle + width / 2, content.Bottom);
        var text = page.IsCompact ? TextStyle.Secondary : TextStyle.Body;
        var pen = new Pen(sketch, page.Palette, text);

        if (state.Hold is { Value.IsExclusive: true } wait)
        {
            var card = pen.Hold(wait.Value!, wait.Opacity);
            pen.Draw(card, column with { Top = (page.Height - Math.Min(card.Height(pen, width), page.Height / 2)) / 2 }, page.Height / 2);
            return;
        }
        Reticle(sketch, page.Palette, middle, page.Height / 2);
        Vitals(pen, state, Box.At(content.Left, content.Top, side, content.Height));
        Pack(pen, state, new(content.Right - side, content.Top, content.Right, content.Bottom));
        Middle(pen, state, column, page.IsCompact);
    }

    protected override void Describe(HudFrame state, StringBuilder text)
    {
        ArgumentNullException.ThrowIfNull(text);
        text.Append(HudText.Sidebar(state.State));
        if (state.State.Hold?.IsExclusive == true)
            return;
        foreach (var notice in state.State.Notices.Span)
            if (notice != state.State.Latest)
                Section().Append(notice.Text);
        if (state.Tool > 0)
            Section().Append(ToolName(state.State.Tool)).Append('\n').Append(LoadText(state.State.Load)).Append(LoadWarning(state.State.Load.Level) is { } warning ? $"\n{warning}" : "");
        if (state.Gain is { IsVisible: true } gain)
            Section().Append(GainText(gain.Value));

        StringBuilder Section() => text.Length == 0 ? text : text.Append("\n\n");
    }

    private static void Reticle(Sketch sketch, Palette palette, float x, float y)
    {
        // The dark ring keeps the point visible in front of snow and sky.
        sketch.Fill(Box.At(x - 5, y - 5, 10, 10), palette.Panel, 5);
        sketch.Fill(Box.At(x - 3, y - 3, 6, 6), palette.Paper, 3);
    }

    /// <summary>One row for each vital, from the bottom up. More rows need no other layout.</summary>
    private static void Vitals(Pen pen, in HudFrame state, Box room)
    {
        var bottom = room.Bottom;
        Row(state.Air);
        Row(state.Warmth);
        Row(state.Health);

        void Row(HudPart<HudGauge> part)
        {
            if (!part.IsVisible)
                return;
            var gauge = part.Value;
            var label = TextStyle.Label with { MaximumLines = 1 };
            var line = pen.Line(label);
            var inside = room.Width - 2 * Inner;
            var note = gauge.Note is null ? 0 : pen.Sketch.Measure(gauge.Note, TextStyle.Secondary with { MaximumLines = 2 }, inside).Height;
            var height = Inner * 2 + line + Gap / 2 + SegmentHeight + (note > 0 ? Gap / 2 + note : 0);
            var box = new Box(room.Left, bottom - height, room.Right, bottom);
            pen.Panel(box, part.Opacity);
            var tone = Tone(pen.Palette, gauge);
            if (gauge.Level == HudLevel.Danger)
                pen.Sketch.Outline(box, Pen.Fade(pen.Palette.Danger, part.Opacity), Metrics.Line + 4 * gauge.Pulse, Metrics.Corner);
            float left = box.Left + Inner, top = box.Top + Inner, right = box.Right - Inner;
            var icon = top + (line - Metrics.Icon) / 2;
            pen.Sketch.Draw(gauge.Icon, left, icon, Pen.Fade(tone, part.Opacity));
            if (gauge.Trend != HudTrend.Steady)
                pen.Write(new(right - Arrow, top, right, box.Bottom), gauge.Trend == HudTrend.Rising ? "↑" : "↓", TextStyle.Label with { Alignment = TextAlignment.Center },
                    pen.Palette.Paper, part.Opacity);
            // The place of the arrow stays free, so the number does not jump.
            right -= Arrow + Gap / 2;
            var number = gauge.Unit.Length == 0 ? gauge.Value.ToString(CultureInfo.InvariantCulture) : string.Create(CultureInfo.InvariantCulture, $"{gauge.Value} {gauge.Unit}");
            var size = pen.Sketch.Measure(number, TextStyle.Number).Width;
            pen.Write(new(right - size - 1, top, right, box.Bottom), number, TextStyle.Number with { Alignment = TextAlignment.Right, MaximumLines = 1 }, pen.Palette.Paper, part.Opacity);
            left += Metrics.Icon + Gap / 2;
            right -= size + Gap / 2;
            if (gauge.Level >= HudLevel.Warning)
            {
                right -= Metrics.Icon;
                pen.Sketch.Draw(gauge.Level == HudLevel.Danger ? Icon.Error : Icon.Warning, right, icon, Pen.Fade(tone, part.Opacity));
            }
            pen.Write(new(left, top, right, box.Bottom), gauge.Name, label, tone, part.Opacity);

            top += line + Gap / 2;
            var step = (inside + 3) / HudDisplay.Segments;
            for (var index = 0; index < HudDisplay.Segments; index++)
            {
                var segment = Box.At(box.Left + Inner + index * step, top, step - 3, SegmentHeight);
                if (index < gauge.Segments)
                    pen.Sketch.Fill(segment, Pen.Fade(tone, part.Opacity), 1);
                else
                    pen.Sketch.Outline(segment, Pen.Fade(pen.Palette.Muted, part.Opacity), 1, 1);
            }
            if (note > 0)
                pen.Write(new(box.Left + Inner, top + SegmentHeight + Gap / 2, box.Right - Inner, box.Bottom), gauge.Note!, TextStyle.Secondary with { MaximumLines = 2 },
                    pen.Palette.Paper, part.Opacity);
            bottom = box.Top - Gap;
        }
    }

    private static Tone Tone(Palette palette, in HudGauge gauge) => gauge.Level switch
    {
        HudLevel.Danger => palette.Danger,
        HudLevel.Warning => palette.Signal,
        HudLevel.Normal => palette.Paper,
        _ => gauge.Icon switch
        {
            Icon.Warmth => gauge.Harm == HudHarm.Cold ? palette.Cold : palette.Heat,
            Icon.Air => palette.Cold,
            _ => gauge.Trend == HudTrend.Rising ? palette.Good : palette.Paper,
        },
    };

    private static void Pack(Pen pen, in HudFrame state, Box room)
    {
        var bottom = room.Bottom;
        if (state.Tool > 0)
        {
            var load = state.State.Load;
            var lines = new List<(Icon, string, Tone)> { (Icon.Tool, ToolName(state.State.Tool), pen.Palette.Paper),
                (Icon.Load, LoadText(load), load.Level switch { HudLevel.Danger => pen.Palette.Danger, HudLevel.Normal => pen.Palette.Paper, _ => pen.Palette.Signal }) };
            if (LoadWarning(load.Level) is { } warning)
                lines.Add((load.Level == HudLevel.Danger ? Icon.Error : Icon.Warning, warning, load.Level == HudLevel.Danger ? pen.Palette.Danger : pen.Palette.Signal));
            Block(lines, state.Tool);
        }
        if (state.Gain is { IsVisible: true } gain)
            Block([(Icon.Done, GainText(gain.Value), pen.Palette.Good)], gain.Opacity);

        void Block(List<(Icon Icon, string Text, Tone Tone)> lines, float opacity)
        {
            var style = TextStyle.Number with { MaximumLines = 2 };
            var inside = room.Width - 2 * Inner - Metrics.Icon - Gap;
            var height = Inner * 2 - Gap / 2;
            foreach (var (_, text, _) in lines)
                height += Math.Max(Metrics.Icon, pen.Sketch.Measure(text, style, inside).Height) + Gap / 2;
            var box = new Box(room.Left, bottom - height, room.Right, bottom);
            pen.Panel(box, opacity);
            var top = box.Top + Inner;
            foreach (var (icon, text, tone) in lines)
            {
                pen.Sketch.Draw(icon, box.Left + Inner, top, Pen.Fade(tone, opacity));
                top += Math.Max(Metrics.Icon, pen.Write(new(box.Left + Inner + Metrics.Icon + Gap, top, box.Right - Inner, box.Bottom), text, style, tone, opacity)) + Gap / 2;
            }
            bottom = box.Top - Gap;
        }
    }

    /// <summary>The target hangs below the reticle and the notices stand on the lower edge. When not everything fits, the refusal, the
    /// errors and the target get their shortest form first and then grow in this order. The rest takes what is left.</summary>
    private static void Middle(Pen pen, in HudFrame state, Box room, bool compact)
    {
        var width = room.Width;
        var free = room.Height;
        var main = new List<Card>();
        var errors = new List<Card>();
        var others = new List<Card>();
        if (state.Hold is { IsVisible: true, Value: { } hold })
            others.Add(pen.Hold(hold, state.Hold.Opacity));
        var notices = state.State.Notices;
        for (var index = 0; index < Math.Min(notices.Count, HudNotices.Shown); index++)
            if ((index == 0 ? state.Notices.First : index == 1 ? state.Notices.Second : state.Notices.Third) is > 0 and var opacity)
                (notices[index].Severity == HudSeverity.Error ? errors : others).Add(pen.Notice(notices[index], opacity));
        if (state.Guide is { IsVisible: true, Value: { } guide })
            others.Add(new(Icon.Hint, pen.Palette.Muted, guide.Text, null, guide.Text is null ? guide.Actions : default, state.Guide.Opacity));

        if (state.Refusal is { IsVisible: true, Value: { } refusal })
            main.Add(pen.Notice(refusal, state.Refusal.Opacity) with { Title = compact ? null : state.Target.Value?.Name, Hangs = true });
        main.AddRange(errors);
        if (main is not [{ Hangs: true }, ..] && state.Target is { IsVisible: true, Value: { } target })
            main.Add(new(Icon.None, pen.Palette.Muted, target.Details, null, target.Actions, state.Target.Opacity) { Title = target.Name, Hangs = true });

        var shown = new List<(Card Card, float Height)>();
        foreach (var card in main)
            Place(card.Shortest);
        for (var index = 0; index < shown.Count; index++)
        {
            var (card, height) = shown[index];
            card = (card with { Lines = default }).Trim(pen, width, free + height);
            shown[index] = (card, card.Height(pen, width));
            free += height - shown[index].Height;
        }
        foreach (var card in others)
            if (!Place(card.Trim(pen, width, free)))
                break;

        var bottom = room.Bottom;
        for (var index = shown.Count - 1; index >= 0; index--)
        {
            var (card, height) = shown[index];
            if (card.Hangs)
            {
                pen.Lay(card, room, draw: true);
                continue;
            }
            pen.Lay(card, room with { Top = bottom - height, Bottom = bottom }, draw: true);
            bottom -= height + Gap;
        }

        bool Place(Card card)
        {
            var height = card.Height(pen, width);
            if (height > free)
                return false;
            shown.Add((card, height));
            free -= height + Gap;
            return true;
        }
    }

    private static string ToolName(in HudTool tool) => tool.Kind == HudToolKind.Build ? $"Build: {tool.Item}"
        : string.Create(CultureInfo.InvariantCulture, $"Hole {tool.HoleSide} x {tool.HoleSide}{(tool.Item is { } item ? $" · {item}" : "")}");

    /// <summary>Weight or volume, whichever is nearer to its limit.</summary>
    private static string LoadText(in HudLoad load) =>
        (double)load.Volume * load.WeightCapacity > (double)load.Weight * load.VolumeCapacity
            ? string.Create(CultureInfo.InvariantCulture, $"{load.Volume / 1000d:0.0} / {load.VolumeCapacity / 1000d:0.#} L")
            : string.Create(CultureInfo.InvariantCulture, $"{load.Weight / 1000d:0.0} / {load.WeightCapacity / 1000d:0.#} kg");

    private static string? LoadWarning(HudLevel level) => level switch
    {
        HudLevel.Danger => "TOO HEAVY TO MOVE",
        HudLevel.Warning => "OVERLOADED",
        _ => null,
    };

    private static string GainText(in HudGain gain)
    {
        var text = new StringBuilder();
        Add(gain.Ore, "ore");
        Add(gain.Coal, "coal");
        Add(gain.Stone, "stone");
        return text.ToString();

        void Add(int count, string name)
        {
            if (count > 0)
                text.Append(text.Length == 0 ? "" : " · ").Append(CultureInfo.InvariantCulture, $"+{count} {name}");
        }
    }

    /// <summary>A panel with an icon, a title, a text, a next step and keys. Every part may be missing.</summary>
    private readonly record struct Card(Icon Icon, Tone Tone, string? Text, string? Step, HudList<HudAction> Actions, float Opacity)
    {
        internal string? Title { get; init; }
        /// <summary>Stands below the reticle and not on the lower edge.</summary>
        internal bool Hangs { get; init; }
        /// <summary>Most lines of the text and of the step. Zero sets no limit, and less hides them.</summary>
        internal (int Text, int Step) Lines { get; init; }

        /// <summary>A target keeps its name and keys, everything else the first line of its text.</summary>
        internal Card Shortest => this with { Lines = Actions.Count > 0 ? (-1, -1) : (1, -1) };

        internal float Height(Pen pen, float width) => pen.Lay(this, Box.At(0, 0, width, 0), draw: false).Height;

        /// <summary>Takes lines from the text first. The next step and the keys are what helps.</summary>
        internal Card Trim(Pen pen, float width, float height)
        {
            var card = this;
            if (card.Height(pen, width) <= height)
                return card;
            for (var lines = 12; lines > 0; lines--)
                if ((card = this with { Lines = (lines, 2) }).Height(pen, width) <= height)
                    return card;
            return Shortest;
        }
    }

    private readonly record struct Pen(Sketch Sketch, Palette Palette, TextStyle Style)
    {
        internal static Tone Fade(Tone tone, float opacity) => tone.WithOpacity(tone.Alpha / 255f * opacity);
        internal float Line(in TextStyle style) => Sketch.Measure("X", style).Height;
        internal void Panel(Box box, float opacity) => Sketch.Fill(box, Fade(Palette.Panel, opacity), Metrics.Corner);
        internal float Write(Box box, string text, in TextStyle style, Tone tone, float opacity) => Sketch.Write(box, text, style, Fade(tone, opacity)).Height;

        internal Card Hold(HudHold hold, float opacity) =>
            new(hold.IsExclusive ? Icon.Hint : Icon.Warning, hold.IsExclusive ? Palette.Paper : Palette.Signal, hold.Details?.Trim('\n'), null, default, opacity) { Title = hold.Title };

        internal Card Notice(HudNotice notice, float opacity)
        {
            var (icon, tone) = notice.Severity switch
            {
                HudSeverity.Error => (Icon.Error, Palette.Danger),
                HudSeverity.Warning => (Icon.Warning, Palette.Signal),
                _ => (Icon.Hint, Palette.Paper),
            };
            return new(icon, tone, notice.Reason, notice.Step, default, opacity);
        }

        /// <returns>The height that the card takes.</returns>
        internal float Draw(Card card, Box room, float maximum)
        {
            card = card.Trim(this, room.Width, maximum);
            return Lay(card, room, draw: true).Height;
        }

        /// <summary>Measures a card, and draws it into the upper edge of the room. It is as wide as its content needs.</summary>
        internal Box Lay(Card card, Box room, bool draw)
        {
            var indent = card.Icon == Icon.None ? 0 : Metrics.Icon + Gap;
            var widest = room.Width - 2 * Inner - indent;
            var title = Style with { MaximumLines = 1 };
            var body = (card.Title is null ? Style : TextStyle.Secondary) with { MaximumLines = Math.Max(0, card.Lines.Text) };
            var next = TextStyle.Secondary with { MaximumLines = Math.Max(0, card.Lines.Step) };
            var text = card.Lines.Text < 0 ? null : card.Text;
            var step = card.Lines.Step < 0 ? null : card.Step;

            var sketch = Sketch;
            float used = 0, height = 0;
            Part(card.Title, title);
            Part(text, body);
            Part(step, next);
            if (card.Actions.Count > 0)
            {
                var keys = Keys(card.Actions, default, widest, false, 0);
                (used, height) = (Math.Max(used, keys.Width), height + (height > 0 ? Gap / 2 : 0) + keys.Height);
            }
            height = Math.Max(height, card.Icon == Icon.None ? 0 : Metrics.Icon) + 2 * Inner;
            // One unit more, so that rounding never breaks a line that was measured as one.
            var width = Math.Min(room.Width, used + 1 + 2 * Inner + indent);
            var box = Box.At(room.Left + (room.Width - width) / 2, room.Top, width, height);
            if (!draw)
                return box;

            Panel(box, card.Opacity);
            if (card.Icon != Icon.None)
                Sketch.Draw(card.Icon, box.Left + Inner, box.Top + Inner, Fade(card.Tone, card.Opacity));
            var inside = new Box(box.Left + Inner + indent, box.Top + Inner, box.Right - Inner, box.Bottom - Inner);
            if (card.Title is { } name)
                inside = inside with { Top = inside.Top + Write(inside, name, title, Palette.Paper, card.Opacity) + Gap / 2 };
            if (text is not null)
                inside = inside with { Top = inside.Top + Write(inside, text, body, card.Title is null || card.Icon != Icon.None ? Palette.Paper : Palette.Muted, card.Opacity) + Gap / 2 };
            if (step is not null)
                inside = inside with { Top = inside.Top + Write(inside, step, next, Palette.Signal, card.Opacity) + Gap / 2 };
            if (card.Actions.Count > 0)
                Keys(card.Actions, inside, widest, true, card.Opacity);
            return box;

            void Part(string? words, in TextStyle style)
            {
                if (words is null)
                    return;
                var size = sketch.Measure(words, style, widest);
                (used, height) = (Math.Max(used, size.Width), height + (height > 0 ? Gap / 2 : 0) + size.Height);
            }
        }

        /// <summary>Each key in a frame and its action behind it, in as many rows as they need.</summary>
        private TextSize Keys(HudList<HudAction> actions, Box place, float width, bool draw, float opacity)
        {
            var style = TextStyle.Label with { MaximumLines = 1 };
            float line = Line(style) + 4, x = 0, y = 0, used = 0;
            foreach (var action in actions.Span)
            {
                float key = Math.Min(Sketch.Measure(action.Key, style).Width + 13, width / 2), label = Sketch.Measure(action.Label, style).Width + 1;
                var whole = Math.Min(width, key + Gap + label);
                if (x > 0 && x + whole > width)
                    (x, y) = (0, y + line + Gap / 2);
                if (draw)
                {
                    var cap = Box.At(place.Left + x, place.Top + y, key, line);
                    Sketch.Outline(cap, Fade(Palette.Paper, opacity), 1, Metrics.Corner);
                    Write(new(cap.Left + 6, cap.Top + 2, cap.Right - 6, cap.Bottom), action.Key, style, Palette.Paper, opacity);
                    Write(new(cap.Right + Gap, cap.Top + 2, place.Left + x + whole, cap.Bottom), action.Label, style, Palette.Paper, opacity);
                }
                used = Math.Max(used, x + whole);
                x += whole + Gap * 2;
            }
            return new(used, y + line);
        }
    }
}
