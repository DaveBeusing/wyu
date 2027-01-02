namespace WorldsYetUnseen.Interface;

public enum MenuRegion : byte { Tabs, Items, Beside, Actions, Slots }

public enum MenuSpot : byte { None, Tab, Item, Beside, Action, Slot, Heading, Back, Confirm, Cancel }

/// <summary>What lies under the pointer.</summary>
public readonly record struct MenuTarget(MenuSpot Spot, int Index = 0);

/// <summary>The places of everything on a page. Drawing and mouse use the same ones.</summary>
public readonly struct MenuLayout
{
    private const float MaximumWidth = 1360, MaximumHeight = 880, Gap = Metrics.Step, Row = 44, Pitch = Row + 4, Title = 40, Footer = 28, ListTitle = 28;
    private const int CompactActions = 4;
    private readonly int _tabs, _items, _beside, _actions, _slots, _gauges, _across;
    private readonly bool _back;
    private readonly Box _tabLine, _actionArea, _gaugeArea, _slotArea;

    /// <param name="page">What to place.</param>
    /// <param name="room">The window.</param>
    /// <param name="first">The first visible item.</param>
    /// <param name="firstBeside">The first visible item of the second list.</param>
    /// <param name="besideInUse">True when the second list has the selection. The compact layout shows only this list.</param>
    public MenuLayout(MenuPage page, in InterfacePage room, int first, int firstBeside = 0, bool besideInUse = false)
    {
        ArgumentNullException.ThrowIfNull(page);
        (_beside, _slots, _gauges) = (page.Beside?.Items.Count ?? 0, page.Slots.Count, page.Gauges.Count);
        (_tabs, _items, _actions) = (page.Tabs.Count, page.Items.Count, page.Actions.Count);
        _back = page.Back.Length > 0;
        var content = room.Content;
        var (width, height) = (Math.Min(content.Width, MaximumWidth), Math.Min(content.Height, MaximumHeight));
        Panel = Box.At(content.Left + (content.Width - width) / 2, content.Top + (content.Height - height) / 2, width, height);
        var inside = Panel.Inset(room.IsCompact ? 12 : 24);
        Back = new(inside.Right - 180, inside.Top, inside.Right, inside.Top + Title);
        Heading = new(inside.Left, inside.Top, Back.Left - Gap, inside.Top + Title);
        Hints = new(inside.Left, inside.Bottom - Footer, inside.Right, inside.Bottom);
        var body = new Box(inside.Left, inside.Top + Title + Gap, inside.Right, Hints.Top - Gap);
        _tabLine = Box.At(body.Left, body.Top, body.Width, Row);
        if (_tabs > 0)
            body = body with { Top = _tabLine.Bottom + Gap };

        // Numbers and slots share the lowest line.
        var band = body with { Top = body.Bottom };
        if (_slots + _gauges > 0)
        {
            band = body with { Top = body.Bottom - Row };
            body = body with { Bottom = band.Top - Gap };
        }
        var (two, slots) = (page.Beside is not null, _slots * Pitch - (Pitch - Row));
        if (room.IsCompact)
        {
            _across = Math.Clamp(_actions, 2, CompactActions);
            var lines = (_actions + _across - 1) / _across;
            _actionArea = new(body.Left, body.Bottom - lines * Pitch, body.Right, body.Bottom);
            Details = new(body.Left, _actionArea.Top - 60, body.Right, _actionArea.Top - Gap);
            List = body with { Bottom = Details.Top - Gap };
            _slotArea = band with { Left = band.Right - slots };
            _gaugeArea = _slots > 0 ? band with { Right = _slotArea.Left - Gap * 3 } : band;
        }
        else
        {
            _across = 1;
            var middle = two ? body.Right - Math.Max(320, body.Width * 0.27f) - Gap * 3 : body.Left + body.Width * 0.6f;
            _actionArea = new(middle + Gap * 3, body.Bottom - _actions * Pitch, body.Right, body.Bottom);
            Details = new(_actionArea.Left, body.Top, body.Right, _actionArea.Top - Gap);
            List = body with { Right = middle };
            _slotArea = band with { Left = Details.Left, Right = Details.Left + slots };
            _gaugeArea = band with { Right = middle };
        }

        if (page.Heading is not null || two)
        {
            ItemsHeading = List with { Bottom = List.Top + ListTitle };
            List = List with { Top = ItemsHeading.Bottom };
        }
        (ShowsItems, ShowsBeside) = (true, false);
        if (two)
        {
            var half = (List.Width - Gap * 2) / 2;
            BesideHeading = ItemsHeading with { Left = ItemsHeading.Right - half };
            ItemsHeading = ItemsHeading with { Right = ItemsHeading.Left + half };
            if (room.IsCompact)
                (ShowsItems, ShowsBeside, BesideList) = (!besideInUse, besideInUse, List);
            else
                (ShowsBeside, List, BesideList) = (true, List with { Right = List.Left + half }, List with { Left = List.Right - half });
        }

        Rows = Math.Max(1, (int)((List.Height + Pitch - Row) / Pitch + 0.01f));
        First = Math.Clamp(first, 0, Math.Max(0, _items - Rows));
        FirstBeside = Math.Clamp(firstBeside, 0, Math.Max(0, _beside - Rows));
        var dialog = Math.Min(640, inside.Width);
        Question = Box.At((room.Width - dialog) / 2, (room.Height - 220) / 2, dialog, 220);
    }

    public Box Panel { get; }
    public Box Heading { get; }
    /// <summary>The way back for the mouse.</summary>
    public Box Back { get; }
    public Box List { get; }
    public Box ItemsHeading { get; }
    public Box BesideList { get; }
    public Box BesideHeading { get; }
    public bool ShowsItems { get; }
    public bool ShowsBeside { get; }
    public Box Details { get; }
    public Box Hints { get; }
    public Box Question { get; }
    /// <summary>Answers of the question, the safe one on the left.</summary>
    public Box Cancel => Box.At(Question.Left + 24, Question.Bottom - 24 - Row, (Question.Width - 48 - Gap) / 2, Row);
    public Box Confirm => Box.At(Cancel.Right + Gap, Cancel.Top, Cancel.Width, Row);

    /// <summary>How many items fit.</summary>
    public int Rows { get; }
    /// <summary>The first visible item.</summary>
    public int First { get; }
    public int FirstBeside { get; }
    public bool Scrolls => _items > Rows;
    public bool BesideScrolls => _beside > Rows;

    public Box Tab(int index)
    {
        var width = Math.Min(200, (_tabLine.Width + Gap) / _tabs);
        return Box.At(_tabLine.Left + index * width, _tabLine.Top, width - Gap, Row);
    }

    /// <summary>Only valid for the visible items.</summary>
    public Box Item(int index) => Box.At(List.Left, List.Top + (index - First) * Pitch, List.Width - (Scrolls ? 16 : 0), Row);

    /// <summary>Only valid for the visible items of the second list.</summary>
    public Box Beside(int index) => Box.At(BesideList.Left, BesideList.Top + (index - FirstBeside) * Pitch, BesideList.Width - (BesideScrolls ? 16 : 0), Row);

    public Box Slot(int index) => Box.At(_slotArea.Left + index * Pitch, _slotArea.Top, Row, Row);

    public Box Gauge(int index)
    {
        var width = (_gaugeArea.Width + Gap * 2) / _gauges;
        return Box.At(_gaugeArea.Left + index * width, _gaugeArea.Top, width - Gap * 2, _gaugeArea.Height);
    }

    public Box Action(int index)
    {
        var width = (_actionArea.Width + Gap) / _across;
        return Box.At(_actionArea.Left + index % _across * width, _actionArea.Top + Pitch - Row + index / _across * Pitch, width - Gap, Row);
    }

    /// <summary>The part of a row that shows and changes its value.</summary>
    public static Box Value(Box row) => new(row.Left + row.Width * 0.5f, row.Top + 6, row.Right - 12, row.Bottom - 6);

    /// <summary>The line of a slider. The text of the value stands to the right.</summary>
    public static Box Track(Box row)
    {
        var value = Value(row);
        return new(value.Left + 8, value.Top, value.Right - 108, value.Bottom);
    }

    /// <summary>The ends of a choice that select the option before and after.</summary>
    public static (Box Before, Box After) Arrows(Box row)
    {
        var value = Value(row);
        return (value with { Right = value.Left + 32 }, value with { Left = value.Right - 32 });
    }

    /// <summary>The buttons of an amount. The number stands between them.</summary>
    public static (Box Less, Box More) Steps(Box row)
    {
        var more = new Box(row.Right - 44, row.Top + 6, row.Right - 12, row.Bottom - 6);
        return (Box.At(Math.Max(row.Left + row.Width * 0.47f, more.Left - 112), more.Top, more.Width, more.Height), more);
    }

    public int End => Math.Min(_items, First + Rows);
    public int BesideEnd => Math.Min(_beside, FirstBeside + Rows);

    public MenuTarget Find(float x, float y, bool question)
    {
        if (question)
            return Holds(Confirm, x, y) ? new(MenuSpot.Confirm) : Holds(Cancel, x, y) ? new(MenuSpot.Cancel) : default;
        if (_back && Holds(Back, x, y))
            return new(MenuSpot.Back);
        for (var index = 0; index < _tabs; index++)
            if (Holds(Tab(index), x, y))
                return new(MenuSpot.Tab, index);
        for (var index = First; ShowsItems && index < End; index++)
            if (Holds(Item(index), x, y))
                return new(MenuSpot.Item, index);
        for (var index = FirstBeside; ShowsBeside && index < BesideEnd; index++)
            if (Holds(Beside(index), x, y))
                return new(MenuSpot.Beside, index);
        for (var index = 0; index < _slots; index++)
            if (Holds(Slot(index), x, y))
                return new(MenuSpot.Slot, index);
        // Without the other list in view, its heading is the way to it.
        if (ShowsItems != ShowsBeside && BesideHeading.Width > 0 && Holds(ShowsItems ? BesideHeading : ItemsHeading, x, y))
            return new(MenuSpot.Heading, ShowsItems ? 1 : 0);
        for (var index = 0; index < _actions; index++)
            if (Holds(Action(index), x, y))
                return new(MenuSpot.Action, index);
        return default;
    }

    internal static bool Holds(Box box, float x, float y) => x >= box.Left && x < box.Right && y >= box.Top && y < box.Bottom;
}
