namespace WorldsYetUnseen.Interface;

/// <summary>One line of text that the player edits, with a cursor and a selection.</summary>
/// <param name="limit">Most UTF-16 units that the line holds.</param>
public sealed class TextField(int limit)
{
    public string Text { get; private set; } = "";
    public int Cursor { get; private set; }

    /// <summary>The other end of the selection. Equal to <see cref="Cursor"/> without one.</summary>
    public int Anchor { get; private set; }

    public string Selected => Text[Math.Min(Anchor, Cursor)..Math.Max(Anchor, Cursor)];

    /// <summary>Replaces everything and puts the cursor at the end.</summary>
    public void Set(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        Text = text;
        Cursor = Anchor = text.Length;
    }

    /// <summary>Writes over the selection.</summary>
    /// <returns>False when the line would become too long. Then nothing changes.</returns>
    public bool Insert(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var (start, end) = (Math.Min(Anchor, Cursor), Math.Max(Anchor, Cursor));
        if (Text.Length - (end - start) + text.Length > limit)
            return false;
        Text = string.Concat(Text.AsSpan(0, start), text, Text.AsSpan(end));
        Cursor = Anchor = start + text.Length;
        return true;
    }

    /// <summary>Moves by one character. Without selecting, a selection ends at its edge.</summary>
    public void Move(bool forward, bool select)
    {
        if (!select && Anchor != Cursor)
            Place(forward ? Math.Max(Anchor, Cursor) : Math.Min(Anchor, Cursor), false);
        else
            Place(Next(forward), select);
    }

    public void MoveToEdge(bool end, bool select) => Place(end ? Text.Length : 0, select);

    public void SelectAll() => (Anchor, Cursor) = (0, Text.Length);

    /// <summary>Removes the selection, or else the character before or after the cursor.</summary>
    public void Delete(bool forward)
    {
        if (Anchor == Cursor)
            Cursor = Next(forward);
        Insert("");
    }

    private void Place(int cursor, bool select)
    {
        Cursor = cursor;
        if (!select)
            Anchor = cursor;
    }

    // A surrogate pair is one character.
    private int Next(bool forward)
    {
        var next = Math.Clamp(Cursor + (forward ? 1 : -1), 0, Text.Length);
        return next > 0 && next < Text.Length && char.IsSurrogatePair(Text[next - 1], Text[next]) ? next + (forward ? 1 : -1) : next;
    }
}
