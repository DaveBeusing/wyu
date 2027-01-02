using Groundwork.Core;
using Groundwork.Persistence;
using Groundwork.Platform.Windows;
using WorldsYetUnseen.Gameplay;

namespace WorldsYetUnseen.Client;

internal static partial class GameHost
{
    private static async Task<VolumeWorldSlot?> ChooseVolumeSlotAsync(WindowsHostModule window, AlphaOverlay overlay,
        string root, CancellationToken token, bool freeTestWorld = false, bool craftPilot = false, bool referenceAurora = false)
    {
        using var reader = new WorldCatalogueReader(root);
        var page = await Task.Run(() => reader.Refresh()).ConfigureAwait(false);
        var selection = new WorldCatalogueSelection(freeTestWorld, craftPilot || referenceAurora);
        var hasTrash = await Task.Run(() => WorldTrash.HasWorlds(root)).ConfigureAwait(false);
        selection.ApplyPage(page, hasTrash: hasTrash);
        var defaultProfile = craftPilot || referenceAurora ? VolumeWorldSlot.WorldProfile.Reference : VolumeWorldSlot.DefaultProfile;
        var menuTitle = referenceAurora ? "Aurora | Far Horizon worlds" : craftPilot ? "Modular craft worlds" :
            freeTestWorld ? "Free Test World" : "Planet worlds";
        Guid? deleted = null;
        ulong? replacementSeed = null;
        WorldCatalogueNotice? notice = null;
        string? refreshNotice = null;
        WorldCatalogueMetadata? metadata = null;
        Task<WorldCatalogueMetadata>? inspection = null;
        Guid inspectionWorld = default;
        var epoch = 0;
        var inspectionEpoch = 0;
        try
        {
            while (true)
            {
                token.ThrowIfCancellationRequested();
                if (inspection is { IsCompleted: true })
                    await DrainInspectionAsync().ConfigureAwait(false);
                var choice = selection.Selected;
                if (choice.Kind == WorldCatalogueChoiceKind.Existing && metadata is null && inspection is null)
                {
                    inspectionWorld = choice.World;
                    inspectionEpoch = epoch;
                    var requestedWorld = choice.World;
                    inspection = Task.Run(() => VolumeWorldSlot.ReadCatalogueMetadata(root, requestedWorld));
                }
                var label = CatalogueChoiceLabel(choice, page, defaultProfile, freeTestWorld, referenceAurora, metadata?.Name);
                var details = choice.Kind == WorldCatalogueChoiceKind.Existing
                    ? CatalogueMetadataCaption(metadata) : null;
                var slotHint = CatalogueSlotHint(choice, page);
                var status = notice?.ForChoice(choice) ?? refreshNotice ?? CataloguePageNotice(page);
                var guidance = !craftPilot && !referenceAurora && choice.Kind == WorldCatalogueChoiceKind.NewDefault
                    ? "Up for Far Horizon\n" : "";
                var refreshHint = choice.Kind == WorldCatalogueChoiceKind.Existing
                    ? "F2 names · F3 copies · Del deletes\nF5 refreshes" : "F5 refreshes this list";
                overlay.Menu = $"WYU · {menuTitle}\n> {label}" +
                    (details is null ? "" : $"\n{details}") +
                    (slotHint is null ? "" : $"\n{slotHint}") +
                    (status is null ? "" : $"\n\n{status}") +
                    $"\n\n{guidance}Up / Down to choose · Enter to open\n{refreshHint} · Esc exits";
                await Task.Delay(16, token).ConfigureAwait(false);
                var prior = selection.Selected;
                var action = selection.Handle(window.Capture());
                if (selection.Selected != prior)
                {
                    notice = null;
                    SelectionChanged();
                    refreshNotice = null;
                }
                if (action == WorldCatalogueAction.Exit)
                    return null;
                if (action == WorldCatalogueAction.Refresh)
                {
                    // A fresh user check supersedes the previous open attempt result.
                    notice = null;
                    await RefreshAsync(selection.Selected).ConfigureAwait(false);
                    continue;
                }
                if (action == WorldCatalogueAction.NextPage)
                {
                    await DrainInspectionAsync().ConfigureAwait(false);
                    page = await Task.Run(reader.ReadNext).ConfigureAwait(false);
                    WorldCatalogueChoice next = page.Slots.IsEmpty
                        ? new(page.HasMore ? WorldCatalogueChoiceKind.More : WorldCatalogueChoiceKind.NewDefault)
                        : new(WorldCatalogueChoiceKind.Existing, page.Slots[0]);
                    selection.ApplyPage(page, next, hasTrash);
                    notice = null;
                    SelectionChanged();
                    refreshNotice = null;
                    continue;
                }
                if (action == WorldCatalogueAction.Rename)
                {
                    choice = selection.Selected;
                    // Wait for the current name, and leave no read open that could block replacing its file.
                    await DrainInspectionAsync().ConfigureAwait(false);
                    var known = metadata is not null ? metadata.Name
                        : await Task.Run(() => WorldName.Read(root, choice.World)).ConfigureAwait(false);
                    if (await ChooseWorldNameAsync(window, overlay, known, token).ConfigureAwait(false) is not { } name ||
                        name.Trim() == (known ?? ""))
                        continue;
                    var written = await Task.Run(() => WorldName.TryWrite(root, choice.World, name)).ConfigureAwait(false);
                    SetNotice(choice, written ? "World name saved."
                        : "The name could not be saved. Its world files were kept. Check storage access, then try again.");
                    await RefreshAsync(choice).ConfigureAwait(false);
                    continue;
                }
                if (action == WorldCatalogueAction.Copy)
                {
                    choice = selection.Selected;
                    await DrainInspectionAsync().ConfigureAwait(false);
                    overlay.Menu = $"WYU · {menuTitle}\n\nCopying this world…";
                    // Not cancelled halfway: a started copy is completed or removed.
                    var copied = await Task.Run(() => VolumeWorldSlot.CopyWorld(root, choice.World)).ConfigureAwait(false);
                    // Keys pressed meanwhile were meant for the original, not for the copy that is selected next.
                    _ = window.Capture();
                    if (copied.World is { } copy)
                        choice = new(WorldCatalogueChoiceKind.Existing, copy);
                    SetNotice(choice, copied.Message);
                    await RefreshAsync(choice).ConfigureAwait(false);
                    continue;
                }
                if (action == WorldCatalogueAction.Delete)
                {
                    choice = selection.Selected;
                    // No metadata read may hold a file of the world that is moved.
                    await DrainInspectionAsync().ConfigureAwait(false);
                    var name = metadata?.Name is { } known ? $"{known}\n" : "";
                    if (!await ConfirmAsync(window, overlay, $"Delete this world?\n\n{name}{CatalogueIdentity(choice.World)}\n\n" +
                        "It moves to Deleted worlds at the end of this list and can be restored there.\n\nEnter to delete\nEsc to go back", token)
                        .ConfigureAwait(false))
                        continue;
                    var result = await Task.Run(() => WorldTrash.Delete(root, choice.World)).ConfigureAwait(false);
                    _ = window.Capture();
                    if (result == WorldMoveResult.Moved)
                    {
                        deleted = choice.World;
                        choice = new(WorldCatalogueChoiceKind.Trash);
                    }
                    SetNotice(choice, result switch
                    {
                        WorldMoveResult.Moved => "The world was deleted. Press Enter here to restore it.",
                        WorldMoveResult.Busy => "This world is in use and was not deleted. Try again.",
                        WorldMoveResult.Exists => "Deleted worlds already holds a world with this identity. Both were kept.",
                        _ => "This world could not be deleted. Its files were kept. Check storage access, then try again.",
                    });
                    await RefreshAsync(choice).ConfigureAwait(false);
                    continue;
                }
                if (action != WorldCatalogueAction.Open)
                    continue;

                choice = selection.Selected;
                // No metadata read retains a protocol lease while an explicit open/create is admitted.
                await DrainInspectionAsync().ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if (choice.Kind == WorldCatalogueChoiceKind.Trash)
                {
                    notice = null;
                    if (await ChooseDeletedWorldAsync(window, overlay, root, deleted, token).ConfigureAwait(false) is { } restored)
                    {
                        choice = new(WorldCatalogueChoiceKind.Existing, restored);
                        SetNotice(choice, "The world was restored.");
                    }
                    await RefreshAsync(choice).ConfigureAwait(false);
                    continue;
                }
                if (choice.Kind is WorldCatalogueChoiceKind.Orbit or WorldCatalogueChoiceKind.Connected or WorldCatalogueChoiceKind.Cave)
                {
                    var profile = choice.Kind switch
                    {
                        WorldCatalogueChoiceKind.Orbit => VolumeWorldSlot.WorldProfile.OrbitDemo,
                        WorldCatalogueChoiceKind.Connected => VolumeWorldSlot.WorldProfile.Connected,
                        _ => VolumeWorldSlot.WorldProfile.Cave,
                    };
                    var seed = profile == VolumeWorldSlot.WorldProfile.OrbitDemo ? OrbitDemoPreset.Seed : CavePlanet.Seed;
                    return await Task.Run(() => VolumeWorldSlot.Create(root, seed, profile)).ConfigureAwait(false);
                }
                if (choice.Kind is WorldCatalogueChoiceKind.NewDefault or WorldCatalogueChoiceKind.Reference or WorldCatalogueChoiceKind.SummitSea)
                {
                    var profile = choice.Kind switch
                    {
                        WorldCatalogueChoiceKind.NewDefault => defaultProfile,
                        WorldCatalogueChoiceKind.SummitSea => VolumeWorldSlot.WorldProfile.AlpineSummitSea,
                        _ => VolumeWorldSlot.WorldProfile.Reference,
                    };
                    ulong? seed = profile == VolumeWorldSlot.WorldProfile.Cave ? CavePlanet.Seed :
                        await VolumeExploration.ChooseSeedAsync(window, overlay, token, VolumeWorldSlot.ProfileName(profile),
                            freeTestWorld ? replacementSeed ?? CavePlanet.Seed : null,
                            profile is VolumeWorldSlot.WorldProfile.Connected or VolumeWorldSlot.WorldProfile.Seamed).ConfigureAwait(false);
                    if (seed is { } value)
                        return await Task.Run(() => VolumeWorldSlot.CreateNew(root, value, profile)).ConfigureAwait(false);
                    await RefreshAsync(choice).ConfigureAwait(false);
                    continue;
                }
                if (choice.Kind != WorldCatalogueChoiceKind.Existing)
                    continue;

                var opened = await Task.Run(() =>
                {
                    var loaded = VolumeWorldSlot.OpenForCatalogue(root, choice.World, out var result);
                    if (loaded is null ? result is not (VolumeSlotStatus.Empty or VolumeSlotStatus.Corrupt) : loaded.NeedsInventoryImport)
                        return (Slot: loaded, Status: result, Autosave: (AutosaveOffer?)null);
                    var offer = VolumeWorldSlot.ReadAutosave(root, choice.World, loaded?.Checkpoint, settle: true);
                    if (loaded is null && offer.Checkpoint is not null)
                        loaded = VolumeWorldSlot.OpenWithoutSave(root, choice.World);
                    return (Slot: loaded, Status: result, Autosave: (AutosaveOffer?)offer);
                }).ConfigureAwait(false);
                if (opened.Slot is { } slot)
                {
                    if (referenceAurora && (slot.Cave is not null || slot.OrbitDemo || slot.NeedsInventoryImport))
                    {
                        SetNotice(choice, "Aurora supports current Far Horizon saves only. Cave/connected/Orbit and import saves are unchanged.");
                        slot.Dispose();
                        await RefreshAsync(choice).ConfigureAwait(false);
                        continue;
                    }
                    if (craftPilot && slot.Cave is not null)
                    {
                        SetNotice(choice, "The craft pilot supports Far Horizon worlds. Choose New Test World; this slot was kept.");
                        slot.Dispose();
                        await RefreshAsync(choice).ConfigureAwait(false);
                        continue;
                    }
                    if (opened.Autosave is { } autosave)
                    {
                        var (chosen, failed) = await ChooseAutosaveAsync(window, overlay, root, choice.World, slot, autosave, token)
                            .ConfigureAwait(false);
                        if (chosen is not null)
                            return chosen;
                        if (failed is not null)
                            SetNotice(choice, failed);
                        await RefreshAsync(choice).ConfigureAwait(false);
                        continue;
                    }
                    if (!slot.NeedsInventoryImport)
                        return slot;
                    if (slot.InventoryImportError is { } importError)
                    {
                        SetNotice(choice, $"{importError}\nThe original slot was kept.");
                        slot.Dispose();
                        await RefreshAsync(choice).ConfigureAwait(false);
                        continue;
                    }
                    var accepted = false;
                    try
                    {
                        accepted = await ConfirmAsync(window, overlay, "Import saved world\n\nImport the validated state into a new slot. " +
                            "The original slot will be kept.\n\nEnter to import\nEsc to go back", token).ConfigureAwait(false);
                        if (accepted)
                            return slot;
                    }
                    finally
                    {
                        if (!accepted)
                            slot.Dispose();
                    }
                    await RefreshAsync(choice).ConfigureAwait(false);
                    continue;
                }
                replacementSeed = null;
                if (freeTestWorld && opened.Status == VolumeSlotStatus.Incompatible)
                {
                    // A failed open must not bypass catalogue path/manifest validation
                    // through the legacy permissive seed-recovery helper.
                    var inspected = await Task.Run(() => VolumeWorldSlot.ReadCatalogueMetadata(root, choice.World)).ConfigureAwait(false);
                    replacementSeed = inspected.Seed;
                }
                var failure = opened.Status switch
                {
                    VolumeSlotStatus.Incompatible => "This world has incompatible or missing metadata. Its files were kept.",
                    VolumeSlotStatus.Corrupt => "This world has damaged checkpoint data. Its files were kept." +
                        (opened.Autosave is { Unreadable: true } ? "\nIts autosave could not be read either. Press Enter to try again." : ""),
                    VolumeSlotStatus.Empty => opened.Autosave is { Unreadable: true }
                        ? "This world was never saved by hand and its autosave could not be read.\nIts files were kept. Press Enter to try again."
                        : "This world has no committed checkpoint yet.",
                    VolumeSlotStatus.Busy or VolumeSlotStatus.Indeterminate => "This world could not be opened while busy or recovering. Try again.",
                    _ => "This world could not be opened. Check storage access, then try again.",
                };
                SetNotice(choice, failure + (replacementSeed is { } originalSeed
                    ? $"\nChoose New Test World for a separate slot with seed {originalSeed}."
                    : "\nChoose a new world for a separate slot."));
                await RefreshAsync(choice).ConfigureAwait(false);
            }
        }
        finally
        {
            // Inspections are bounded, capacity one, and own no world mutation authority.
            // Drain the one actual read so its handles cannot outlive this selector.
            if (inspection is { } pending)
                await pending.ConfigureAwait(false);
        }

        void SelectionChanged()
        {
            epoch++;
            metadata = null;
        }

        void SetNotice(WorldCatalogueChoice identity, string message)
        {
            notice = new(identity, message);
        }

        async Task DrainInspectionAsync()
        {
            if (inspection is not { } pending)
                return;
            var requestedWorld = inspectionWorld;
            var requestedEpoch = inspectionEpoch;
            inspection = null;
            var observed = await pending.ConfigureAwait(false);
            if (requestedEpoch == epoch && selection.Selected is { Kind: WorldCatalogueChoiceKind.Existing } current &&
                current.World == requestedWorld && observed.Slot == requestedWorld)
                metadata = observed;
        }

        async Task RefreshAsync(WorldCatalogueChoice retain)
        {
            await DrainInspectionAsync().ConfigureAwait(false);
            page = await Task.Run(() => reader.Refresh(retain.Kind == WorldCatalogueChoiceKind.Existing ? retain.World : null))
                .ConfigureAwait(false);
            hasTrash = await Task.Run(() => WorldTrash.HasWorlds(root)).ConfigureAwait(false);
            selection.ApplyPage(page, retain, hasTrash);
            SelectionChanged();
            refreshNotice = retain.Kind == WorldCatalogueChoiceKind.Existing && selection.Selected != retain
                ? "The previously selected world is no longer listed. F5 checks again; its remaining files were kept." : null;
        }
    }

    // Returns the world to open, or null with an optional reason. Disposes the slot unless it is returned.
    private static async Task<(VolumeWorldSlot? Slot, string? Failure)> ChooseAutosaveAsync(WindowsHostModule window, AlphaOverlay overlay,
        string root, Guid world, VolumeWorldSlot slot, AutosaveOffer offer, CancellationToken token)
    {
        VolumeWorldSlot? result = null;
        try
        {
            var lastSavedAt = slot.Checkpoint is { } last ? SaveTime.OfVolume(root, world, last.Generation) : null;
            while (offer.Asks)
            {
                var prompt = new AutosavePrompt(offer, slot.Checkpoint is not null, lastSavedAt, damaged: slot.ReadOnly);
                AutosaveChoice choice;
                do
                {
                    overlay.Menu = prompt.Menu;
                    await Task.Delay(16, token).ConfigureAwait(false);
                } while ((choice = prompt.Handle(window.Capture())) == AutosaveChoice.None);

                if (choice == AutosaveChoice.Back)
                    return (null, null);
                if (choice == AutosaveChoice.LastSave)
                    break;
                if (choice == AutosaveChoice.Retry)
                {
                    offer = await Task.Run(() => VolumeWorldSlot.ReadAutosave(root, world, slot.Checkpoint, settle: true)).ConfigureAwait(false);
                    continue;
                }
                var autosave = offer.Checkpoint!;
                if (slot.ReadOnly)
                {
                    result = await Task.Run(() => slot.CopyAutosave(autosave)).ConfigureAwait(false);
                    return (result, result is null ? "The autosave could not be copied into a new world. All files were kept." : null);
                }
                if (!slot.TryResume(autosave))
                    return (null, "The autosave does not match this world. All files were kept.");
                break;
            }
            slot.ReplaceAutosaves(offer.Replaceable);
            result = slot;
            return (slot, null);
        }
        finally
        {
            if (!ReferenceEquals(result, slot))
                slot.Dispose();
        }
    }

    /// <summary>Lists the deleted worlds. Returns the one that was restored, or null.</summary>
    private static async Task<Guid?> ChooseDeletedWorldAsync(WindowsHostModule window, AlphaOverlay overlay, string root,
        Guid? preferred, CancellationToken token)
    {
        var trash = WorldTrash.Root(root);
        using var reader = new WorldCatalogueReader(trash);
        var selection = new WorldCatalogueSelection(freeTestWorld: false, restricted: true, trash: true);
        var page = await Task.Run(() => reader.Refresh(preferred)).ConfigureAwait(false);
        selection.ApplyPage(page, preferred is { } last && page.Slots.Contains(last) ? new(WorldCatalogueChoiceKind.Existing, last) : First(page));
        string? notice = null;
        WorldCatalogueMetadata? metadata = null;
        while (true)
        {
            var choice = selection.Selected;
            var existing = choice.Kind == WorldCatalogueChoiceKind.Existing;
            if (existing && metadata?.Slot != choice.World)
            {
                overlay.Menu = "WYU · Deleted worlds\n\nReading selected world information…";
                metadata = await Task.Run(() => VolumeWorldSlot.ReadCatalogueMetadata(trash, choice.World)).ConfigureAwait(false);
            }
            var label = existing ? $"{metadata!.Name ?? "World"} ({page.Slots.IndexOf(choice.World) + 1}/{page.Slots.Length})\n{CatalogueIdentity(choice.World)}"
                : CatalogueChoiceLabel(choice, page, VolumeWorldSlot.DefaultProfile, false, false);
            var status = notice ?? (page.Status == WorldCatalogueScanStatus.Unavailable
                ? "The deleted worlds are unavailable. Check storage access, then press F5." : page.Slots.IsEmpty && !page.HasMore ? "No deleted worlds." : null);
            overlay.Menu = $"WYU · Deleted worlds\n> {label}" + (existing ? $"\n{CatalogueMetadataCaption(metadata)}" : "") +
                (status is null ? "" : $"\n\n{status}") +
                $"\n\nUp / Down to choose · Enter to {(existing ? "restore" : "open")}\nF5 refreshes this list · Esc goes back";
            await Task.Delay(16, token).ConfigureAwait(false);
            var action = selection.Handle(window.Capture());
            if (selection.Selected != choice)
                notice = null;
            switch (action)
            {
                case WorldCatalogueAction.Exit:
                case WorldCatalogueAction.Open when selection.Selected.Kind == WorldCatalogueChoiceKind.Back:
                    return null;
                case WorldCatalogueAction.Refresh:
                    notice = null;
                    await RefreshAsync(selection.Selected).ConfigureAwait(false);
                    break;
                case WorldCatalogueAction.NextPage:
                    page = await Task.Run(reader.ReadNext).ConfigureAwait(false);
                    selection.ApplyPage(page, First(page));
                    break;
                case WorldCatalogueAction.Open:
                    choice = selection.Selected;
                    var result = await Task.Run(() => WorldTrash.Restore(root, choice.World)).ConfigureAwait(false);
                    _ = window.Capture();
                    if (result == WorldMoveResult.Moved)
                        return choice.World;
                    notice = result == WorldMoveResult.Busy ? "This world is in use and was not restored. Try again."
                        : result == WorldMoveResult.Exists ? "The world list already holds a world with this identity. Both were kept."
                        : "This world could not be restored. Its files were kept. Check storage access, then try again.";
                    await RefreshAsync(choice).ConfigureAwait(false);
                    break;
            }
        }

        static WorldCatalogueChoice First(WorldCataloguePage page) => !page.Slots.IsEmpty
            ? new(WorldCatalogueChoiceKind.Existing, page.Slots[0])
            : new(page.HasMore ? WorldCatalogueChoiceKind.More : WorldCatalogueChoiceKind.Back);

        async Task RefreshAsync(WorldCatalogueChoice retain)
        {
            page = await Task.Run(() => reader.Refresh(retain.Kind == WorldCatalogueChoiceKind.Existing ? retain.World : null))
                .ConfigureAwait(false);
            selection.ApplyPage(page, retain);
            metadata = null;
        }
    }

    private static async Task<bool> ConfirmAsync(WindowsHostModule window, AlphaOverlay overlay, string menu, CancellationToken token)
    {
        overlay.Menu = menu;
        while (true)
        {
            await Task.Delay(16, token).ConfigureAwait(false);
            var input = window.Capture();
            if (!WorldCatalogueSelection.AcceptsInput(input))
                continue;
            if (WorldCatalogueSelection.Pressed(input, InputControl.Escape))
                return false;
            if (WorldCatalogueSelection.ConfirmPressed(input))
                return true;
        }
    }

    private static async Task<string?> ChooseWorldNameAsync(WindowsHostModule window, AlphaOverlay overlay, string? name,
        CancellationToken token)
    {
        var editor = new WorldNameEditor(name);
        while (true)
        {
            overlay.Menu = editor.Menu;
            await Task.Delay(16, token).ConfigureAwait(false);
            switch (editor.Handle(window.Capture()))
            {
                case WorldNameAction.Cancel: return null;
                case WorldNameAction.Accept: return editor.Text;
            }
        }
    }

    internal static string CatalogueChoiceLabel(WorldCatalogueChoice choice, WorldCataloguePage page,
        VolumeWorldSlot.WorldProfile defaultProfile, bool freeTestWorld, bool referenceAurora,
        string? name = null) => choice.Kind switch
        {
            WorldCatalogueChoiceKind.NewDefault => referenceAurora ? "New Far Horizon World" :
                freeTestWorld ? $"New Test World\n{VolumeWorldSlot.ProfileName(defaultProfile)}" : "New World",
            WorldCatalogueChoiceKind.Cave => $"New Cave World\n{CavePlanet.Name} · seed {CavePlanet.Seed}",
            WorldCatalogueChoiceKind.Connected => $"New V3 World\n{CavePlanet.ConnectedName} · seed {CavePlanet.Seed}",
            WorldCatalogueChoiceKind.Orbit => $"New {OrbitDemoPreset.DisplayName}\nSeed {OrbitDemoPreset.Seed} · sunset lighting",
            WorldCatalogueChoiceKind.Reference => "New Far Horizon World\nBiomes, weather, sky, shadows and vegetation",
            WorldCatalogueChoiceKind.SummitSea => $"New {ReferencePlanet.SummitSeaName} World\nPreview · continents, coasts, mountains and climate zones",
            WorldCatalogueChoiceKind.Trash => "Deleted worlds\nRestore a world",
            WorldCatalogueChoiceKind.Back => "Back to the worlds",
            WorldCatalogueChoiceKind.More => "More worlds\nShow the next group of worlds",
            _ when name is not null => $"Continue {name} ({page.Slots.IndexOf(choice.World) + 1}/{page.Slots.Length})\n{CatalogueIdentity(choice.World)}",
            _ => $"Continue world ({page.Slots.IndexOf(choice.World) + 1}/{page.Slots.Length} on this page)\n{CatalogueIdentity(choice.World)}",
        };

    // One break opportunity keeps every identity character visible in the narrow sidebar.
    private static string CatalogueIdentity(Guid identity)
    {
        var canonical = identity.ToString("N");
        return canonical.Insert(16, " ");
    }

    internal static string CatalogueMetadataCaption(WorldCatalogueMetadata? metadata)
    {
        if (metadata is null)
            return "Reading selected world information…";
        var seed = metadata.Seed is { } value ? value.ToString(System.Globalization.CultureInfo.InvariantCulture) : "unavailable";
        var profile = metadata.Profile is { } known && Enum.IsDefined(known) ? VolumeWorldSlot.ProfileName(known) : "unavailable";
        var confirmed = (metadata.CheckpointStatus is VolumeSlotStatus.Verified or VolumeSlotStatus.Mismatch or VolumeSlotStatus.ReadOnlyRecovery) &&
            metadata.Generation is > 0 && metadata.Tick is > 0 && metadata.TerrainRevision is > 0 &&
            metadata.OperationNonce is { } operation && operation != Guid.Empty;
        var saved = confirmed && metadata.SavedAt is { } time ? SaveTime.Format(time) : "unavailable";
        var checkpoint = confirmed
            ? $"Checkpoint generation {metadata.Generation}\nCheckpoint ID {CatalogueIdentity(metadata.OperationNonce!.Value)}"
            : "Checkpoint identity: unavailable";
        var autosaved = metadata.AutosavedAt is { } newer ? $"Newer autosave {SaveTime.Format(newer)}\n" : "";
        return $"Saved {saved}\n{autosaved}Seed {seed}\nProfile {profile}\n{checkpoint}\n{metadata.Notice}\nStatus is from the last check; F5 checks again.";
    }

    internal static string? CatalogueSlotHint(WorldCatalogueChoice choice, WorldCataloguePage page) =>
        choice.Kind == WorldCatalogueChoiceKind.NewDefault && page.Status == WorldCatalogueScanStatus.Ready && !page.Slots.IsEmpty
            ? $"{page.Slots.Length} existing slots · Down to inspect" : null;

    private static string? CataloguePageNotice(WorldCataloguePage page) => page.Status switch
    {
        WorldCatalogueScanStatus.MissingRoot => "No worlds yet. Choose a new world to create a separate slot.",
        WorldCatalogueScanStatus.Unavailable => "The world list is unavailable. Check storage access, then press F5.",
        _ when page.Slots.IsEmpty && page.HasMore => "No worlds in this segment. Choose More worlds to continue.",
        _ when page.Slots.IsEmpty => "No worlds on this page. Press F5 or choose a new world.",
        _ when page.HasMore => "More entries remain. Choose More worlds to continue.",
        _ => null,
    };
}
