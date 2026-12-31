using System.Collections.Immutable;
using Groundwork.Core;

namespace WorldsYetUnseen.Client;

internal enum WorldCatalogueChoiceKind { NewDefault, Existing, Cave, Connected, Orbit, Reference, SummitSea, More, Trash, Back }
internal readonly record struct WorldCatalogueChoice(WorldCatalogueChoiceKind Kind, Guid World = default);
internal enum WorldCatalogueAction { None, Exit, Refresh, Open, NextPage, Rename, Copy, Delete }

internal readonly record struct WorldCatalogueNotice(WorldCatalogueChoice Choice, string Message)
{
    internal string? ForChoice(WorldCatalogueChoice selected) => selected == Choice ? Message : null;
}

// Choice identity survives insertion, removal and page refresh; row numbers are presentation only.
internal sealed class WorldCatalogueSelection(bool freeTestWorld, bool restricted, bool trash = false)
{
    private ImmutableArray<WorldCatalogueChoice> _choices =
        [new(trash ? WorldCatalogueChoiceKind.Back : WorldCatalogueChoiceKind.NewDefault)];
    private int _selected;

    internal WorldCatalogueChoice Selected => _choices[_selected];
    internal int Index => _selected;
    internal int Count => _choices.Length;
    internal ImmutableArray<WorldCatalogueChoice> Choices => _choices;

    internal void ApplyPage(WorldCataloguePage page, WorldCatalogueChoice? retain = null, bool hasTrash = false)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (page.Slots.IsDefault || page.Slots.Length > WorldCatalogueReader.MaximumWorldsPerPage ||
            page.ExaminedEntries is < 0 or > WorldCatalogueReader.MaximumScannedEntriesPerPage)
            throw new ArgumentException("Invalid bounded catalogue page.", nameof(page));
        var identities = new HashSet<Guid>();
        foreach (var id in page.Slots)
            if (id == Guid.Empty || !identities.Add(id))
                throw new ArgumentException("Invalid or duplicated world identity.", nameof(page));
        var choices = ImmutableArray.CreateBuilder<WorldCatalogueChoice>();
        choices.Add(new(trash ? WorldCatalogueChoiceKind.Back : WorldCatalogueChoiceKind.NewDefault));
        foreach (var id in page.Slots)
            if (id != Guid.Empty)
                choices.Add(new(WorldCatalogueChoiceKind.Existing, id));
        if (page.HasMore)
            choices.Add(new(WorldCatalogueChoiceKind.More));
        if (!restricted && !trash)
        {
            choices.Add(new(WorldCatalogueChoiceKind.Cave));
            choices.Add(new(WorldCatalogueChoiceKind.Connected));
            if (freeTestWorld)
                choices.Add(new(WorldCatalogueChoiceKind.Orbit));
            choices.Add(new(WorldCatalogueChoiceKind.Reference));
            // Lakes, trees and ore still change what a new world holds, so it is only for tests until they are in.
            if (freeTestWorld)
                choices.Add(new(WorldCatalogueChoiceKind.SummitSea));
        }
        if (hasTrash)
            choices.Add(new(WorldCatalogueChoiceKind.Trash));
        _choices = choices.ToImmutable();
        _selected = retain is { } identity ? _choices.IndexOf(identity) : 0;
        if (_selected < 0)
            _selected = 0;
    }

    internal WorldCatalogueAction Handle(InputSnapshot input)
    {
        if (!AcceptsInput(input))
            return WorldCatalogueAction.None;
        if (Pressed(input, InputControl.Escape))
            return WorldCatalogueAction.Exit;
        // Refresh, rename, copy, delete and navigation consume the snapshot; same-frame Enter cannot open a different row.
        if (Pressed(input, InputControl.F5))
            return WorldCatalogueAction.Refresh;
        if (ChangesWorld(InputControl.F2))
            return WorldCatalogueAction.Rename;
        if (ChangesWorld(InputControl.F3))
            return WorldCatalogueAction.Copy;
        if (ChangesWorld(InputControl.Delete))
            return WorldCatalogueAction.Delete;
        if (Pressed(input, InputControl.Up))
        {
            _selected = (_selected + _choices.Length - 1) % _choices.Length;
            return WorldCatalogueAction.None;
        }
        if (Pressed(input, InputControl.Down))
        {
            _selected = (_selected + 1) % _choices.Length;
            return WorldCatalogueAction.None;
        }
        if (!ConfirmPressed(input))
            return WorldCatalogueAction.None;
        return Selected.Kind == WorldCatalogueChoiceKind.More ? WorldCatalogueAction.NextPage : WorldCatalogueAction.Open;

        bool ChangesWorld(InputControl key) =>
            !trash && Selected.Kind == WorldCatalogueChoiceKind.Existing && Pressed(input, key);
    }

    internal static bool AcceptsInput(InputSnapshot input) =>
        !input.TransitionLoss && !input.Events.Any(static e => e.Kind == InputEventKind.FocusCleared);

    internal static bool ConfirmPressed(InputSnapshot input) => AcceptsInput(input) &&
        (Pressed(input, InputControl.Enter) || Pressed(input, InputControl.NumpadEnter));
    internal static bool Pressed(InputSnapshot input, InputControl control) =>
        input.Events.Any(e => e is { Kind: InputEventKind.Pressed, Device: InputDevice.Keyboard } && e.Control == control);
}
