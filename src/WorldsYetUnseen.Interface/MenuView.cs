using System.Globalization;
using System.Text;

namespace WorldsYetUnseen.Interface;

/// <summary>Draws every page of every menu, so the same control looks the same everywhere.</summary>
public sealed class MenuView(ITextMeasure measure) : InterfaceView<MenuState>(measure)
{
    private static readonly TextStyle One = TextStyle.Body with { MaximumLines = 1 };
    private static readonly TextStyle Small = TextStyle.Secondary with { MaximumLines = 1 };
    private static readonly TextStyle Key = TextStyle.Label with { MaximumLines = 1 };

    protected override void Draw(MenuState state, in InterfacePage page, Sketch sketch)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(sketch);
        var (palette, menu) = (page.Palette, state.Page);
        var layout = new MenuLayout(menu, page, state.First);
        sketch.Fill(layout.Panel, palette.Menu, Metrics.Corner);
        using var clip = sketch.Clip(layout.Panel);

        Middle(sketch, layout.Heading, menu.Title, TextStyle.Heading with { MaximumLines = 1 }, palette.Paper);
        if (menu.Back.Length > 0)
            Back(state, layout.Back, palette, sketch);

        for (var index = 0; index < menu.Tabs.Count; index++)
            Tab(state, layout.Tab(index), menu.Tabs[index], index, palette, sketch);
        if (menu.Items.Count == 0)
            sketch.Write(layout.List, menu.Empty, TextStyle.Body with { MaximumLines = 3 }, palette.Muted);
        for (var index = layout.First; index < layout.End; index++)
            Row(state, layout.Item(index), menu.Items[index], MenuRegion.Items, new(MenuSpot.Item, index), palette, sketch);
        for (var index = 0; index < menu.Actions.Count; index++)
            Row(state, layout.Action(index), menu.Actions[index], MenuRegion.Actions, new(MenuSpot.Action, index), palette, sketch);
        if (layout.Scrolls)
        {
            var bar = new Box(layout.List.Right - 8, layout.List.Top, layout.List.Right - 2, layout.Item(layout.End - 1).Bottom);
            sketch.Fill(bar, palette.Muted.WithOpacity(0.35f), Metrics.Corner);
            sketch.Fill(bar with
            {
                Top = bar.Top + bar.Height * layout.First / menu.Items.Count,
                Bottom = bar.Top + bar.Height * layout.End / menu.Items.Count,
            }, palette.Paper, Metrics.Corner);
        }

        Details(state, layout.Details, page.IsCompact, palette, sketch);
        if (state is { Mode: MenuMode.Ask, Asking: MenuButton { Question: { } question } })
            Ask(state, layout, question, palette, sketch);
        Hints(state, layout.Hints, palette, sketch);
    }

    private static void Back(MenuState state, Box box, Palette palette, Sketch sketch)
    {
        var way = Math.Min(sketch.Measure(state.Page.Back, Small).Width + 1, box.Width - CapWidth(sketch, "Esc") - Metrics.Step * 3);
        Middle(sketch, box with { Left = box.Right - Metrics.Step - way, Right = box.Right - Metrics.Step }, state.Page.Back, Small, palette.Paper);
        Cap(sketch, box with { Left = box.Right - Metrics.Step * 2 - way - CapWidth(sketch, "Esc") }, "Esc", palette.Muted);
        if (state.Hover.Spot == MenuSpot.Back)
            sketch.Outline(box, palette.Paper, corner: Metrics.Corner);
    }

    private static void Tab(MenuState state, Box box, MenuTab tab, int index, Palette palette, Sketch sketch)
    {
        var focused = state.Region == MenuRegion.Tabs && state.Focus == index;
        var active = tab.Id == state.Page.ActiveTab;
        var tone = Frame(state, box, focused, new(MenuSpot.Tab, index), tab.Unavailable is not null, palette, sketch);
        if (active)
            sketch.Fill(box with { Top = box.Bottom - 4 }, focused ? palette.Ink : palette.Paper);
        var text = box with { Left = box.Left + 12, Right = box.Right - 8 };
        if (Sign(tab) is var icon and not Icon.None)
        {
            sketch.Draw(icon, text.Left, box.Top + 10, tone);
            text = text with { Left = text.Left + 32 };
        }
        Middle(sketch, text, tab.Label, Key, tone);
    }

    private static void Row(MenuState state, Box box, MenuControl control, MenuRegion region, MenuTarget target, Palette palette, Sketch sketch)
    {
        var focused = state.Region == region && state.Focus == target.Index && state.Mode != MenuMode.Ask;
        var tone = Frame(state, box, focused, target, control.Unavailable is not null, palette, sketch);
        // The actions belong to this item, so it stays marked while one of them has the focus.
        if (region == MenuRegion.Items && state.Region == MenuRegion.Actions && state.Row == target.Index)
            sketch.Fill(new(box.Left + 4, box.Top + 8, box.Left + 8, box.Bottom - 8), palette.Signal);
        var left = box.Left + 16;
        if (Sign(control) is var icon and not Icon.None)
        {
            // The mark of an error keeps its color only where it is readable.
            sketch.Draw(icon, left, box.Top + 10, icon == Icon.Error && !focused ? palette.Danger : tone);
            left += 32;
        }
        var right = box.Right - 12;
        if (control.Shortcut is { Name.Length: > 0 } shortcut)
        {
            var width = CapWidth(sketch, shortcut.Name);
            Cap(sketch, box with { Left = right - width, Right = right }, shortcut.Name, tone);
            right -= width + Metrics.Step;
        }
        if (control is not MenuButton button)
        {
            Middle(sketch, box with { Left = left, Right = MenuLayout.Value(box).Left - Metrics.Step }, control.Label, One, tone);
            Value(state, MenuLayout.Value(box) with { Right = right }, box, control, focused, tone, palette, sketch);
            return;
        }
        if (button.Value.Length > 0)
        {
            var width = Math.Min(sketch.Measure(button.Value, TextStyle.Number).Width, (right - left) / 2);
            Middle(sketch, box with { Left = right - width, Right = right }, button.Value, TextStyle.Number with { MaximumLines = 1 }, tone);
            right -= width + Metrics.Step;
        }
        Middle(sketch, box with { Left = left, Right = right }, control.Label, One, tone);
    }

    // Focus is a filled row with a bar, so it needs no color to be seen. The pointer only draws an outline.
    private static Tone Frame(MenuState state, Box box, bool focused, MenuTarget target, bool unavailable, Palette palette, Sketch sketch)
    {
        if (focused)
        {
            sketch.Fill(box, palette.Signal, Metrics.Corner);
            sketch.Fill(new(box.Left + 4, box.Top + 8, box.Left + 8, box.Bottom - 8), palette.Ink);
        }
        if (state.Hover == target && state.Mode != MenuMode.Ask)
            sketch.Outline(box, palette.Paper, corner: Metrics.Corner);
        return focused ? palette.Ink : unavailable ? palette.Muted : palette.Paper;
    }

    private static Icon Sign(MenuControl control) => control.Error is not null ? Icon.Error : control.Unavailable is not null ? Icon.Locked : control.Icon;

    private static void Value(MenuState state, Box box, Box row, MenuControl control, bool focused, Tone tone, Palette palette, Sketch sketch)
    {
        var asking = state.Mode is MenuMode.Edit or MenuMode.Listen && state.Asking?.Id == control.Id;
        switch (control)
        {
            case MenuSwitch { On: var on }:
                // The knob changes its side and its fill, and the word says it too.
                var knob = Box.At(box.Left, row.Top + 10, 48, 24);
                sketch.Outline(knob, tone, corner: 12);
                var inner = Box.At(on ? knob.Right - 20 : knob.Left + 4, knob.Top + 4, 16, 16);
                if (on)
                    sketch.Fill(inner, tone, 8);
                else
                    sketch.Outline(inner, tone, corner: 8);
                Middle(sketch, box with { Left = knob.Right + 12 }, on ? "On" : "Off", One, tone);
                break;
            case MenuSlider slider:
                var track = MenuLayout.Track(row);
                var middle = (row.Top + row.Bottom) / 2;
                var range = Math.Max(1, slider.Maximum - slider.Minimum);
                var at = track.Left + track.Width * Math.Clamp((slider.Value - slider.Minimum) / (float)range, 0, 1);
                sketch.Outline(new(track.Left, middle - 4, track.Right, middle + 4), tone, corner: 4);
                sketch.Fill(new(track.Left, middle - 4, at, middle + 4), tone, 4);
                sketch.Fill(Box.At(at - 6, middle - 12, 12, 24), tone, Metrics.Corner);
                Middle(sketch, box with { Left = track.Right + 20 }, slider.Text, TextStyle.Number with { MaximumLines = 1, Alignment = TextAlignment.Right }, tone);
                break;
            case MenuChoice choice:
                var (before, after) = MenuLayout.Arrows(row);
                if (choice.Index > 0)
                    Middle(sketch, before, "←", One with { Alignment = TextAlignment.Center }, tone);
                if (choice.Index < choice.Options.Count - 1)
                    Middle(sketch, after, "→", One with { Alignment = TextAlignment.Center }, tone);
                if (choice.Index >= 0 && choice.Index < choice.Options.Count)
                    Middle(sketch, before with { Left = before.Right, Right = after.Left }, choice.Options[choice.Index], One with { Alignment = TextAlignment.Center }, tone);
                break;
            case MenuTextField field:
                Field(box, asking, tone, palette, sketch);
                if (asking)
                    Typing(state, box.Inset(4), palette, sketch);
                else
                    Middle(sketch, box with { Left = box.Left + 8, Right = box.Right - 8 }, Text(field), One, field.Text.Length == 0 && !focused ? palette.Muted : tone);
                break;
            case MenuKeyField field:
                Field(box, asking, tone, palette, sketch);
                Middle(sketch, box with { Left = box.Left + 8, Right = box.Right - 8 }, asking ? "Press a key" : field.Key,
                    Key with { Alignment = TextAlignment.Center }, asking ? palette.Paper : tone);
                break;
        }

        static void Field(Box box, bool asking, Tone tone, Palette palette, Sketch sketch)
        {
            if (asking)
                sketch.Fill(box, palette.Ink, Metrics.Corner);
            sketch.Outline(box, asking ? palette.Paper : tone, corner: Metrics.Corner);
        }
    }

    private static string Text(MenuTextField field) => field.Text.Length == 0 ? field.Placeholder : field.Text;

    // Long texts lose their beginning, so the place of the next character stays in view.
    private static void Typing(MenuState state, Box box, Palette palette, Sketch sketch)
    {
        var room = box.Width - 16;
        var from = 0;
        while (from < state.Caret && sketch.Measure(state.Draft[from..state.Caret], TextStyle.Body).Width > room)
            from++;
        if (from > 0 && from < state.Draft.Length && char.IsLowSurrogate(state.Draft[from]))
            from++;
        var to = state.Draft.Length;
        while (to > state.Caret && sketch.Measure(state.Draft[from..to], TextStyle.Body).Width > room)
            to--;
        if (to > 0 && to < state.Draft.Length && char.IsLowSurrogate(state.Draft[to]))
            to--;
        var caret = box.Left + 4 + sketch.Measure(state.Draft[from..state.Caret], TextStyle.Body).Width;
        Middle(sketch, box with { Left = box.Left + 4 }, state.Draft[from..to], One, palette.Paper);
        sketch.Fill(new(caret, box.Top, caret + 2, box.Bottom), palette.Signal);
    }

    private static void Details(MenuState state, Box box, bool compact, Palette palette, Sketch sketch)
    {
        var control = Explained(state);
        var line = TextStyle.Secondary.Size * 1.3f;
        var top = box.Top;
        // What is wrong with the row comes first, because a message can also be about something else.
        if (control?.Error is { } error)
            Explain(error, Icon.Error, palette.Danger, compact ? 1 : 5);
        else if (control?.Unavailable is { } reason)
            Explain(reason, Icon.Locked, palette.Muted, compact ? 1 : 5);
        if (state.Page.Notice.Length > 0)
            Explain(state.Page.Notice, Icon.Hint, palette.Paper, 5);
        var rest = (int)((box.Bottom - top) / line);
        if (rest > 0 && control is not null)
            sketch.Write(box with { Top = top }, compact ? control.Detail.Replace("\n", " · ", StringComparison.Ordinal) : control.Detail, TextStyle.Secondary with { MaximumLines = rest }, palette.Paper);

        void Explain(string text, Icon icon, Tone tone, int most)
        {
            var room = (int)((box.Bottom - top) / line);
            if (room < 1)
                return;
            sketch.Draw(icon, box.Left, top, tone);
            top += sketch.Write(box with { Left = box.Left + 32, Top = top }, text, TextStyle.Secondary with { MaximumLines = Math.Min(most, room) }, tone).Height + (compact ? 0 : 4);
        }
    }

    // An action without an own explanation leaves that of its item in view.
    private static MenuControl? Explained(MenuState state) => state.Focused is { Detail: "", Unavailable: null, Error: null } && state.Region == MenuRegion.Actions
        ? state.Selected : state.Focused;

    private static void Hints(MenuState state, Box box, Palette palette, Sketch sketch)
    {
        var left = box.Left;
        foreach (var (key, text) in Hints(state))
        {
            var (cap, width) = (CapWidth(sketch, key), sketch.Measure(text, TextStyle.Secondary).Width);
            if (left + cap + Metrics.Step + width > box.Right)
                break;
            left = Cap(sketch, box with { Left = left }, key, palette.Muted) + Metrics.Step;
            Middle(sketch, box with { Left = left, Right = left + width + 1 }, text, Small, palette.Muted);
            left += width + Metrics.Step * 3;
        }
    }

    /// <summary>The fixed keys that do something now. Keys of the player stand at their actions.</summary>
    private static IEnumerable<(string Key, string Text)> Hints(MenuState state)
    {
        switch (state.Mode)
        {
            case MenuMode.Edit:
                yield return ("Enter", "Accept");
                yield return ("Esc", "Cancel");
                yield break;
            case MenuMode.Listen:
                yield return ("Esc", "Cancel");
                yield break;
            case MenuMode.Ask:
                yield return ("← →", "Choose");
                yield return ("Enter", "Answer");
                yield break;
        }
        if (state.Focused is not { } control)
            yield break;
        if (control.Unavailable is null)
        {
            yield return control switch
            {
                MenuSwitch or MenuSlider or MenuChoice or MenuTab => ("← →", "Change"),
                MenuTextField => ("Enter", "Type"),
                MenuKeyField => ("Enter", "Choose a key"),
                _ => ("Enter", "Select"),
            };
        }
        yield return ("↑ ↓", "Move");
        var regions = (state.Page.Tabs.Count > 0 ? 1 : 0) + (state.Page.Items.Count > 0 ? 1 : 0) + (state.Page.Actions.Count > 0 ? 1 : 0);
        // A page may use Tab for one of its actions.
        if (regions > 1 && !state.Page.Actions.Concat<MenuControl>(state.Page.Items).Any(entry => entry.Shortcut?.Name == "Tab"))
            yield return ("Tab", "Next area");
    }

    private static void Ask(MenuState state, in MenuLayout layout, MenuQuestion question, Palette palette, Sketch sketch)
    {
        sketch.Fill(layout.Panel with { Bottom = layout.Hints.Top - 4 }, palette.Ink.WithOpacity(0.7f));
        sketch.Fill(layout.Question, palette.Ink, Metrics.Corner);
        sketch.Outline(layout.Question, palette.Signal, corner: Metrics.Corner);
        var text = new Box(layout.Question.Left + 24, layout.Question.Top + 24, layout.Question.Right - 24, layout.Cancel.Top - 8);
        sketch.Draw(Icon.Warning, text.Left, text.Top, palette.Signal);
        sketch.Write(text with { Left = text.Left + 36 }, question.Text, TextStyle.Body with { MaximumLines = 4 }, palette.Paper);
        Button(layout.Cancel, question.Cancel, !state.OnConfirm, MenuSpot.Cancel);
        Button(layout.Confirm, question.Confirm, state.OnConfirm, MenuSpot.Confirm);

        void Button(Box box, string label, bool focused, MenuSpot spot)
        {
            if (focused)
            {
                sketch.Fill(box, palette.Signal, Metrics.Corner);
                sketch.Fill(new(box.Left + 4, box.Top + 8, box.Left + 8, box.Bottom - 8), palette.Ink);
            }
            if (!focused || state.Hover.Spot == spot)
                sketch.Outline(box, state.Hover.Spot == spot ? palette.Paper : palette.Muted, corner: Metrics.Corner);
            Middle(sketch, box with { Left = box.Left + 16, Right = box.Right - 16 }, label, One with { Alignment = TextAlignment.Center }, focused ? palette.Ink : palette.Paper);
        }
    }

    private static float CapWidth(Sketch sketch, string key) => MathF.Ceiling(Math.Max(28, sketch.Measure(key, TextStyle.Label).Width + 16));

    /// <summary>A key as it looks on the keyboard.</summary>
    /// <returns>Its right edge.</returns>
    private static float Cap(Sketch sketch, Box box, string key, Tone tone)
    {
        var cap = Box.At(box.Left, (box.Top + box.Bottom) / 2 - 14, CapWidth(sketch, key), 28);
        sketch.Outline(cap, tone, corner: Metrics.Corner);
        Middle(sketch, cap with { Left = cap.Left + 4, Right = cap.Right - 4 }, key, Key with { Alignment = TextAlignment.Center }, tone);
        return cap.Right;
    }

    private static void Middle(Sketch sketch, Box box, string text, in TextStyle style, Tone tone)
    {
        var height = sketch.Measure(text, style, box.Width).Height;
        sketch.Write(box with { Top = box.Top + (box.Height - height) / 2 }, text, style, tone);
    }

    /// <summary>The text of <see cref="InterfaceView{TState}.Mirror"/> without a drawing, for a host that draws on another thread.</summary>
    public static string Read(MenuState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var text = new StringBuilder();
        Tell(state, text);
        return text.ToString().TrimEnd();
    }

    protected override void Describe(MenuState state, StringBuilder text)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(text);
        Tell(state, text);
    }

    private static void Tell(MenuState state, StringBuilder text)
    {
        var page = state.Page;
        text.Append(page.Title).Append('\n');
        if (state is { Mode: MenuMode.Ask, Asking: MenuButton { Question: { } question } })
        {
            text.Append('\n').Append(question.Text).Append('\n');
            text.Append(state.OnConfirm ? "  " : "> ").Append(question.Cancel).Append('\n');
            text.Append(state.OnConfirm ? "> " : "  ").Append(question.Confirm).Append('\n');
            return;
        }
        Region(MenuRegion.Tabs);
        Region(MenuRegion.Items);
        if (page.Items.Count == 0 && page.Empty.Length > 0)
            text.Append('\n').Append(page.Empty).Append('\n');
        Region(MenuRegion.Actions);
        if (state.Focused is { } focused)
        {
            text.Append('\n');
            if (state.Region == MenuRegion.Items)
                text.Append(CultureInfo.InvariantCulture, $"{state.Focus + 1} of {page.Items.Count}\n");
            if (Explained(state) is { Detail.Length: > 0 } explained)
                text.Append(explained.Detail).Append('\n');
        }
        if (page.Notice.Length > 0)
            text.Append('\n').Append(page.Notice).Append('\n');
        if (state.Mode is MenuMode.Edit or MenuMode.Listen || page.Back.Length > 0)
            text.Append("Esc ").Append(state.Mode is MenuMode.Edit or MenuMode.Listen ? "Cancel" : page.Back).Append('\n');

        void Region(MenuRegion region)
        {
            var controls = Menu.Controls(page, region);
            if (controls.Count > 0)
                text.Append('\n');
            for (var index = 0; index < controls.Count; index++)
            {
                var control = controls[index];
                text.Append(region == state.Region && index == state.Focus ? "> " : "  ").Append(control.Label);
                if (control is MenuTab && control.Id == page.ActiveTab)
                    text.Append(" (open)");
                if (Words(state, control) is { Length: > 0 } value)
                    text.Append(": ").Append(value);
                if (control.Shortcut is { } shortcut)
                    text.Append(" [").Append(shortcut.Name).Append(']');
                if (control.Unavailable is { } reason)
                    text.Append(" (not available: ").Append(reason).Append(')');
                if (control.Error is { } error)
                    text.Append(" (error: ").Append(error).Append(')');
                text.Append('\n');
            }
        }
    }

    private static string Words(MenuState state, MenuControl control) => state.Asking?.Id == control.Id && state.Mode == MenuMode.Edit
        ? state.Draft.Insert(state.Caret, "|")
        : state.Asking?.Id == control.Id && state.Mode == MenuMode.Listen ? "Press a key" : control switch
        {
            MenuButton button => button.Value,
            MenuSwitch { On: var on } => on ? "On" : "Off",
            MenuSlider slider => slider.Text,
            MenuChoice choice => choice.Index >= 0 && choice.Index < choice.Options.Count ? choice.Options[choice.Index] : "",
            MenuTextField field => Text(field),
            MenuKeyField field => field.Key,
            _ => "",
        };
}
