using System.Collections.Immutable;
using System.Security.Cryptography;
using Groundwork.Core;
using Groundwork.Persistence;
using Groundwork.Voxels;
using WorldsYetUnseen.Gameplay;
using WorldsYetUnseen.Interface;
using static System.Buffers.Binary.BinaryPrimitives;

namespace WorldsYetUnseen.Client;

internal static class WorldCatalogueProof
{
    internal static int Run()
    {
        var root = Path.Combine(Path.GetTempPath(), "wyu-world-catalogue-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        (string Name, Action Run)[] cases =
        [
            ("bounded discovery and continuation", () => VerifyPages(root)),
            ("stable selection and input rejection", VerifySelection),
            ("caption rejects unconfirmed identity", VerifyCaptions),
            ("world name input and decoding", VerifyNameInput),
            ("world name storage", () => VerifyNameStorage(root)),
            ("world copy input and names", VerifyCopyInput),
            ("world copies", () => VerifyCopies(root)),
            ("deleted world input", VerifyTrashInput),
            ("deleted and restored worlds", () => VerifyTrash(root)),
            ("worlds of the start menu", () => VerifyLibrary(root)),
            ("existing slots remain discoverable from new-world choice", VerifySlotHint),
            ("verified actual checkpoint projection", () => VerifyHealthy(root)),
            ("biomes after Save and Continue", () => GameHost.VerifyBiomeContinue(root)),
            ("edited biome and V3 checkpoints", () => GameHost.VerifyEditedCheckpoints(root)),
            ("exhausted cave step after Save and Continue", () => GameHost.VerifyCaveFallbackCheckpoint(Path.Combine(root, "cave-fallback", "v2"))),
            ("props after support edits and LOD changes", GameHost.VerifyReferencePropEdits),
            ("props on the hills around the terrain window", GameHost.VerifyDistantProps),
            ("a save from before the climate zones", GameHost.VerifyOlderSave),
            ("flight, sky and plants of Summit Sea", GameHost.VerifySummitSea),
            ("swimming on Summit Sea", GameHost.VerifySwimming),
            ("shores of Summit Sea for a swimmer", GameHost.VerifyShores),
            ("Save and Continue in the water", GameHost.VerifySwimmingContinue),
            ("snowfall and transient ground eligibility", GameHost.VerifySnowfall),
            ("props after Save and Continue", () => GameHost.VerifyReferencePropContinue(root)),
            ("autosave beside the manual save", () => GameHost.VerifyAutosave(root)),
            ("waypoints through Save, autosave and Continue", () => GameHost.VerifyWaypoints(root)),
            ("worlds with and without old outposts", () => GameHost.VerifyOutpostWorlds(root)),
            ("death and return through Save and Continue", () => GameHost.VerifyReturnThroughSaves(root)),
            ("verified read-only recovery", () => VerifyRecovery(root)),
            ("retained and unresolved intents", () => VerifyIntents(root)),
            ("existing lock and observed contention", () => VerifyLocks(root)),
            ("missing, damaged and incompatible metadata", () => VerifyFailures(root)),
            ("bounded oversized inputs", () => VerifyOversized(root)),
            ("namespace separation and failed-open preservation", () => VerifyNamespaces(root)),
            ("ancestor junction and network root rejection", () => VerifyRootBoundary(root)),
        ];
        var failed = 0;
        foreach (var (name, run) in cases)
        {
            try { run(); Console.WriteLine($"PASS: catalogue {name}."); }
            catch (Exception error) { failed++; Console.Error.WriteLine($"FAIL: catalogue {name}: {error}"); }
        }
        Console.WriteLine($"World catalogue: {cases.Length - failed} groups passed, {failed} failed. Read-only fixture retained at {root}");
        return failed == 0 ? 0 : 1;
    }

    private static void VerifySlotHint()
    {
        var page = new WorldCataloguePage([Guid.NewGuid(), Guid.NewGuid()], false, WorldCatalogueScanStatus.Ready, 2);
        var create = new WorldCatalogueChoice(WorldCatalogueChoiceKind.NewDefault);
        Check(GameHost.CatalogueSlotHint(create, page) == "2 existing slots · Down to inspect", "new-world choice hid existing slots");
        Check(GameHost.CatalogueSlotHint(new(WorldCatalogueChoiceKind.Existing, page.Slots[0]), page) is null,
            "slot inspection received new-world guidance");
        Check(GameHost.CatalogueSlotHint(create, page with { Slots = [] }) is null &&
            GameHost.CatalogueSlotHint(create, page with { Status = WorldCatalogueScanStatus.Unavailable }) is null &&
            GameHost.CatalogueSlotHint(create, page with { Status = WorldCatalogueScanStatus.MissingRoot }) is null,
            "slot hint contradicted empty or unavailable status");
        Check(GameHost.CatalogueSlotHint(create, page with { HasMore = true }) == GameHost.CatalogueSlotHint(create, page),
            "partial page lost its discovered-slot guidance");
    }

    private static void VerifyPages(string root)
    {
        var path = Path.Combine(root, "pages", "v2");
        Directory.CreateDirectory(path);
        var expected = new HashSet<Guid>();
        for (var index = 0; index < 600; index++)
            File.WriteAllText(Path.Combine(path, $"unrelated-{index:D4}.txt"), "not a world");
        for (var index = 0; index < 85; index++)
        {
            var id = Guid.NewGuid();
            expected.Add(id);
            if (index % 3 != 0) File.WriteAllBytes(Path.Combine(path, $"{id:N}.wyu"), []);
            if (index % 3 != 1) Directory.CreateDirectory(Path.Combine(path, id.ToString("N")));
        }
        using var reader = new WorldCatalogueReader(path);
        var found = new HashSet<Guid>();
        var pages = 0;
        WorldCataloguePage page;
        do
        {
            page = reader.ReadNext();
            Check(page.Status == WorldCatalogueScanStatus.Ready, "valid directory became unavailable");
            Check(page.ExaminedEntries <= WorldCatalogueReader.MaximumScannedEntriesPerPage &&
                page.Slots.Length <= WorldCatalogueReader.MaximumWorldsPerPage, "page exceeded its declared work/storage bound");
            foreach (var id in page.Slots) Check(found.Add(id), "world was duplicated across pages");
            Check(++pages <= 100, "bounded reader made no progress");
        } while (page.HasMore);
        Check(found.SetEquals(expected), "orphan manifests or missing-manifest directories were hidden");

        var retained = expected.First();
        File.WriteAllBytes(Path.Combine(path, $"{Guid.NewGuid():N}.wyu"), []);
        var refreshed = reader.Refresh(retained);
        Check(refreshed.Slots.Contains(retained), "refresh lost an existing selected identity");
        Check(refreshed.Slots.Length <= WorldCatalogueReader.MaximumWorldsPerPage, "retained identity bypassed page capacity");
        var removed = Guid.NewGuid();
        var removedPath = Path.Combine(path, $"{removed:N}.wyu");
        File.WriteAllBytes(removedPath, []);
        Check(reader.Refresh(removed).Slots.Contains(removed), "new selection could not be retained");
        File.Delete(removedPath);
        Check(!reader.Refresh(removed).Slots.Contains(removed), "removed world remained in a refreshed snapshot");
        using var missing = new WorldCatalogueReader(Path.Combine(root, "missing-root", "v2"));
        Check(missing.ReadNext().Status == WorldCatalogueScanStatus.MissingRoot, "missing root was not distinguished");
        var notDirectory = Path.Combine(root, "not-a-directory");
        File.WriteAllText(notDirectory, "occupied");
        using var unavailable = new WorldCatalogueReader(notDirectory);
        Check(unavailable.ReadNext().Status == WorldCatalogueScanStatus.Unavailable, "unavailable root was labelled empty/missing");
    }

    private static void VerifySelection()
    {
        VerifyConfirmationKeys();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var choice = new WorldCatalogueChoice(WorldCatalogueChoiceKind.Existing, first);
        var selection = new WorldCatalogueSelection(freeTestWorld: true, restricted: false);
        selection.ApplyPage(new([first, second], false, WorldCatalogueScanStatus.Ready, 2), choice);
        Check(selection.Selected == choice, "initial stable choice was not selected");
        var notice = new WorldCatalogueNotice(choice, "This world has damaged metadata.");
        selection.ApplyPage(new([second, Guid.NewGuid(), first], false, WorldCatalogueScanStatus.Ready, 3), choice);
        Check(selection.Selected == choice && notice.ForChoice(selection.Selected) is not null,
            "insertion/reordering changed selected world or notice ownership");
        Check(notice.ForChoice(new(WorldCatalogueChoiceKind.Existing, second)) is null, "notice moved to a different world");
        Check(selection.Handle(Keys(InputControl.F5, InputControl.Enter)) == WorldCatalogueAction.Refresh,
            "refresh allowed a same-frame open");
        Check(selection.Handle(Keys(InputControl.Down, InputControl.Enter)) == WorldCatalogueAction.None,
            "navigation allowed a same-frame open");
        var selected = selection.Selected;
        var lost = Keys(InputControl.Enter) with { TransitionLoss = true };
        Check(selection.Handle(lost) == WorldCatalogueAction.None && selection.Selected == selected,
            "transition-loss input changed the catalogue");
        var unfocused = Keys(InputControl.Enter) with
        {
            Events = [new(InputEventKind.FocusCleared, InputDevice.Keyboard, InputControl.Enter, 3, 0, default, 0),
                .. Keys(InputControl.Enter).Events]
        };
        Check(selection.Handle(unfocused) == WorldCatalogueAction.None && selection.Selected == selected,
            "focus loss allowed an open/create action");
        selection.ApplyPage(new([second], false, WorldCatalogueScanStatus.Ready, 1), choice);
        Check(selection.Selected != choice, "removed world remained selectable");
        var restricted = new WorldCatalogueSelection(freeTestWorld: true, restricted: true);
        restricted.ApplyPage(new([first], true, WorldCatalogueScanStatus.Ready, 1));
        Check(restricted.Choices.All(c => c.Kind is WorldCatalogueChoiceKind.NewDefault or WorldCatalogueChoiceKind.Existing or WorldCatalogueChoiceKind.More),
            "restricted Aurora/craft choices gained unsupported creation modes");
        ExpectInvalidPage(new([first, first], false, WorldCatalogueScanStatus.Ready, 2));
        ExpectInvalidPage(new([Guid.Empty], false, WorldCatalogueScanStatus.Ready, 1));
        ExpectInvalidPage(new(Enumerable.Range(0, WorldCatalogueReader.MaximumWorldsPerPage + 1).Select(_ => Guid.NewGuid()).ToImmutableArray(),
            false, WorldCatalogueScanStatus.Ready, 1));
        ExpectInvalidPage(new([], false, WorldCatalogueScanStatus.Ready, WorldCatalogueReader.MaximumScannedEntriesPerPage + 1));

        static void ExpectInvalidPage(WorldCataloguePage page)
        {
            try { new WorldCatalogueSelection(false, false).ApplyPage(page); }
            catch (ArgumentException) { return; }
            throw new InvalidOperationException("Malformed catalogue page reached the selection model.");
        }
    }

    private static void VerifyConfirmationKeys()
    {
        foreach (var confirm in new[] { InputControl.Enter, InputControl.NumpadEnter })
        {
            var id = Guid.NewGuid();
            var selection = new WorldCatalogueSelection(freeTestWorld: true, restricted: true);
            selection.ApplyPage(new([id], true, WorldCatalogueScanStatus.Ready, 1),
                new(WorldCatalogueChoiceKind.Existing, id));
            var selected = selection.Selected;
            Check(WorldCatalogueSelection.ConfirmPressed(Keys(confirm)) &&
                selection.Handle(Keys(confirm)) == WorldCatalogueAction.Open && selection.Selected == selected,
                $"{confirm} did not confirm the same selected world");
            Check(selection.Handle(Keys(InputControl.F5, confirm)) == WorldCatalogueAction.Refresh,
                $"{confirm} bypassed refresh precedence");
            Check(selection.Handle(Keys(confirm, InputControl.Up)) == WorldCatalogueAction.None &&
                selection.Selected.Kind == WorldCatalogueChoiceKind.NewDefault,
                $"{confirm} bypassed Up navigation precedence");
            Check(selection.Handle(Keys(InputControl.Down, confirm)) == WorldCatalogueAction.None && selection.Selected == selected,
                $"{confirm} bypassed Down navigation precedence");
            Check(selection.Handle(Keys(InputControl.Down)) == WorldCatalogueAction.None &&
                selection.Selected.Kind == WorldCatalogueChoiceKind.More &&
                selection.Handle(Keys(confirm)) == WorldCatalogueAction.NextPage,
                $"{confirm} did not confirm More");
            Check(selection.Handle(Keys(confirm, InputControl.Escape)) == WorldCatalogueAction.Exit,
                $"{confirm} bypassed cancellation precedence");
            var lost = Keys(confirm) with { TransitionLoss = true };
            var unfocused = Keys(confirm) with
            {
                Events = [new(InputEventKind.FocusCleared, InputDevice.Host, InputControl.None, 1, 0, default, 0), .. Keys(confirm).Events]
            };
            var held = Keys(confirm) with { Events = [] };
            var released = Keys(confirm) with
            {
                Events = [new(InputEventKind.Released, InputDevice.Keyboard, confirm, 1, 0, default, 0)]
            };
            var pointer = Keys(confirm) with
            {
                Events = [new(InputEventKind.Pressed, InputDevice.Mouse, confirm, 1, 0, default, 0)]
            };
            selected = selection.Selected;
            foreach (var rejected in new[] { lost, unfocused, held, released, pointer, Keys(InputControl.Numpad8) })
                Check(!WorldCatalogueSelection.ConfirmPressed(rejected) &&
                    selection.Handle(rejected) == WorldCatalogueAction.None && selection.Selected == selected,
                    $"{confirm} admitted focus/transition/held/released/non-keyboard/other-key input");
        }
    }
    private static void VerifyCaptions()
    {
        var operation = Guid.NewGuid();
        var incomplete = new WorldCatalogueMetadata(Guid.NewGuid(), null, (VolumeWorldSlot.WorldProfile)255,
            VolumeSlotStatus.Mismatch, 5, 0, 3, operation, "Unavailable metadata.", DateTimeOffset.UtcNow);
        var caption = GameHost.CatalogueMetadataCaption(incomplete);
        Check(caption.Contains("Seed unavailable", StringComparison.Ordinal) && caption.Contains("Profile unavailable", StringComparison.Ordinal) &&
            caption.Contains("Checkpoint identity: unavailable", StringComparison.Ordinal) && !caption.Replace(" ", "", StringComparison.Ordinal).Contains(operation.ToString("N"), StringComparison.Ordinal),
            "caption displayed unknown profile or unconfirmed checkpoint identity");
        foreach (var status in new[] { VolumeSlotStatus.Empty, VolumeSlotStatus.Busy, VolumeSlotStatus.Corrupt, VolumeSlotStatus.Indeterminate })
            Check(GameHost.CatalogueMetadataCaption(incomplete with { CheckpointStatus = status, Tick = 2 })
                .Contains("Checkpoint identity: unavailable", StringComparison.Ordinal), "nonconfirming status exposed checkpoint identity");
        var confirmed = incomplete with { Seed = 42, Profile = VolumeWorldSlot.WorldProfile.Reference, Tick = 2 };
        Check(GameHost.CatalogueMetadataCaption(confirmed).Replace(" ", "", StringComparison.Ordinal).Contains(operation.ToString("N"), StringComparison.Ordinal),
            "confirmed checkpoint identity disappeared from its caption");
        var saved = new DateTimeOffset(2026, 12, 25, 21, 30, 0, TimeSpan.Zero);
        Check(GameHost.CatalogueMetadataCaption(confirmed with { SavedAt = saved }).StartsWith($"Saved {SaveTime.Format(saved)}\n", StringComparison.Ordinal),
            "confirmed checkpoint did not lead with its save time");
        Check(GameHost.CatalogueMetadataCaption(confirmed).StartsWith("Saved unavailable\n", StringComparison.Ordinal) &&
            GameHost.CatalogueMetadataCaption(incomplete with { SavedAt = saved }).StartsWith("Saved unavailable\n", StringComparison.Ordinal),
            "missing or unconfirmed save time was presented as known");
    }
    private static void VerifyNameInput()
    {
        var id = Guid.NewGuid();
        var page = new WorldCataloguePage([id], false, WorldCatalogueScanStatus.Ready, 1);
        var existing = new WorldCatalogueChoice(WorldCatalogueChoiceKind.Existing, id);
        var selection = new WorldCatalogueSelection(freeTestWorld: false, restricted: true);
        selection.ApplyPage(page);
        Check(selection.Handle(Keys(InputControl.F2)) == WorldCatalogueAction.None, "a new-world row could be renamed");
        selection.ApplyPage(page, existing);
        Check(selection.Handle(Keys(InputControl.F2, InputControl.Enter)) == WorldCatalogueAction.Rename && selection.Selected == existing,
            "rename did not target the selected world or allowed a same-frame open");
        Check(selection.Handle(Keys(InputControl.F2, InputControl.F5)) == WorldCatalogueAction.Refresh &&
            selection.Handle(Keys(InputControl.F2) with { TransitionLoss = true }) == WorldCatalogueAction.None,
            "rename bypassed refresh precedence or input rejection");
        Check(Label(null).StartsWith("Continue world (1/1 on this page)\n", StringComparison.Ordinal) &&
            Label("Red Moon").StartsWith("Continue Red Moon (1/1)\n", StringComparison.Ordinal) &&
            Label("Red Moon").Replace(" ", "", StringComparison.Ordinal).EndsWith(id.ToString("N"), StringComparison.Ordinal),
            "named world lost its name, fallback or identity");

        var editor = new WorldNameEditor(null);
        InputEvent[] shifted =
        [
            Key(InputEventKind.Pressed, InputControl.LeftShift), Key(InputEventKind.Pressed, InputControl.R),
            Key(InputEventKind.Released, InputControl.LeftShift), Key(InputEventKind.Pressed, InputControl.E),
        ];
        Check(editor.Handle(new(1, [.. shifted], [], null, false)) == WorldNameAction.None && editor.Text == "Re",
            "Shift did not follow the order of the key events");
        editor.Handle(Keys(InputControl.D, InputControl.Space, InputControl.Digit7, InputControl.Minus, InputControl.Backspace, InputControl.F5));
        Check(editor.Text == "Red 7", "typed name differed from its keys");
        Check(editor.Handle(Keys(InputControl.A, InputControl.Enter) with { TransitionLoss = true }) == WorldNameAction.None &&
            editor.Text == "Red 7", "lost input changed or accepted the name");
        editor.Handle(Keys(Enumerable.Repeat(InputControl.W, WorldName.MaximumLength * 2).ToArray()));
        Check(editor.Text.Length == WorldName.MaximumLength, "typed name exceeded its limit");
        Check(editor.Handle(Keys(InputControl.Escape, InputControl.Enter)) == WorldNameAction.Cancel &&
            editor.Handle(Keys(InputControl.NumpadEnter)) == WorldNameAction.Accept, "name editor ignored cancel or confirm");

        Check(WorldName.Decode("Käse 7"u8) == "Käse 7", "a valid name was rejected");
        foreach (var bytes in new byte[][] { [], [0xff, 0xfe], "a\nb"u8.ToArray(), "a | b"u8.ToArray(), " a"u8.ToArray(), "a "u8.ToArray(),
            [.. Enumerable.Repeat((byte)'a', WorldName.MaximumLength + 1)] })
            Check(WorldName.Decode(bytes) is null, "an empty, damaged, multi-line or oversized name was shown");

        string Label(string? name) => GameHost.CatalogueChoiceLabel(existing, page, VolumeWorldSlot.WorldProfile.Reference, false, false, name);
        static InputEvent Key(InputEventKind kind, InputControl control) => new(kind, InputDevice.Keyboard, control, 1, 0, default, 0);
    }

    private static void VerifyNameStorage(string root)
    {
        var fixture = Create(root, "named");
        fixture.Write(2);
        var world = Snapshot(fixture.Root);
        var path = Path.Combine(fixture.Root, $"{fixture.Id:N}.name");
        Check(Name() is null, "an unnamed world had a name");
        Check(WorldName.TryWrite(fixture.Root, fixture.Id, "  Red Moon ") && Name() == "Red Moon", "a saved name was not read back");
        File.WriteAllText(path + ".pending", "interrupted");
        Check(Name() == "Red Moon" && WorldName.TryWrite(fixture.Root, fixture.Id, "Blue Moon") && Name() == "Blue Moon" &&
            !File.Exists(path + ".pending"), "an interrupted rename hid the name or blocked the next one");
        Check(!WorldName.TryWrite(fixture.Root, fixture.Id, "two\nlines") &&
            !WorldName.TryWrite(fixture.Root, fixture.Id, new string('a', WorldName.MaximumLength + 1)) && Name() == "Blue Moon",
            "an invalid name replaced the current one");
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            Check(!WorldName.TryWrite(fixture.Root, fixture.Id, "Green Moon"), "a blocked rename was reported as saved");
        Check(Name() == "Blue Moon", "a failed rename lost the previous name");
        using (var reader = new WorldCatalogueReader(fixture.Root))
            Check(reader.ReadNext().Slots.SequenceEqual([fixture.Id]), "a name file was listed as a world");
        var named = Snapshot(fixture.Root);
        using (var opened = VolumeWorldSlot.OpenForCatalogue(fixture.Root, fixture.Id, out var status))
            Check(opened is not null && status == VolumeSlotStatus.Loaded && Name() == "Blue Moon", "a named world could not be opened");
        Preserved(named, fixture.Root);

        using (var file = File.Create(path)) file.SetLength(4 * 1024 * 1024);
        Check(Name() is null && VolumeWorldSlot.ReadCatalogueMetadata(fixture.Root, fixture.Id).Generation == 2,
            "an oversized name was shown or hid its world");
        Check(WorldName.TryWrite(fixture.Root, fixture.Id, "") && WorldName.TryWrite(fixture.Root, fixture.Id, "") && Name() is null,
            "an empty name did not remove the current one");
        File.Delete(path + ".pending");
        Preserved(world, fixture.Root);

        var missing = Guid.NewGuid();
        Check(!WorldName.TryWrite(fixture.Root, missing, "Nowhere"), "a missing world was named");
        Preserved(world, fixture.Root);

        string? Name() => VolumeWorldSlot.ReadCatalogueMetadata(fixture.Root, fixture.Id).Name;
    }

    private static void VerifyCopyInput()
    {
        var id = Guid.NewGuid();
        var page = new WorldCataloguePage([id], false, WorldCatalogueScanStatus.Ready, 1);
        var existing = new WorldCatalogueChoice(WorldCatalogueChoiceKind.Existing, id);
        var selection = new WorldCatalogueSelection(freeTestWorld: false, restricted: true);
        selection.ApplyPage(page);
        Check(selection.Handle(Keys(InputControl.F3)) == WorldCatalogueAction.None, "a new-world row could be copied");
        selection.ApplyPage(page, existing);
        Check(selection.Handle(Keys(InputControl.F3, InputControl.Enter)) == WorldCatalogueAction.Copy && selection.Selected == existing,
            "copy did not target the selected world or allowed a same-frame open");
        Check(selection.Handle(Keys(InputControl.F3, InputControl.F5)) == WorldCatalogueAction.Refresh &&
            selection.Handle(Keys(InputControl.F3) with { TransitionLoss = true }) == WorldCatalogueAction.None,
            "copy bypassed refresh precedence or input rejection");

        foreach (var (name, expected) in new[]
        {
            (null, "World copy"), ("Red Moon", "Red Moon copy"), ("Red Moon copy", "Red Moon copy 2"), ("Red Moon copy 9", "Red Moon copy 10"),
            ("copy", "copy copy"), ("Red copycat", "Red copycat copy"), ("A copy 7b", "A copy 7b copy"), ("A copy 9999", "A copy 9999 copy"),
            ("Eighteen letters X Y", "Eighteen letters X copy"), (new string('a', WorldName.MaximumLength), new string('a', 19) + " copy"),
            (new string('a', 17) + " copy 9", new string('a', 16) + " copy 10"),
        })
            Check(VolumeWorldSlot.CopyName(name) is var copy && copy == expected && WorldName.IsValid(copy),
                $"the copy of '{name}' was named '{VolumeWorldSlot.CopyName(name)}'");
    }

    private static void VerifyCopies(string root)
    {
        var fixture = Create(root, "copied");
        var manual = fixture.Write(2);
        var newer = Autosave(fixture, fixture.Planet).Write(3);
        Check(WorldName.TryWrite(fixture.Root, fixture.Id, "Red Moon"), "the copy fixture could not be named");
        // An incompletely copied source folder still gives a complete copy.
        Directory.Delete(Path.Combine(fixture.Directory, "staging"));
        var parent = Path.GetDirectoryName(fixture.Root)!;
        var before = Snapshot(parent);
        var id = Copied(fixture);
        var copy = VolumeWorldSlot.ReadCatalogueMetadata(fixture.Root, id);
        Check(id != fixture.Id && copy.Name == "Red Moon copy" && copy.Generation == 1 && copy.Seed == fixture.Planet.Seed &&
            copy.Profile == VolumeWorldSlot.WorldProfile.Reference && copy.AutosavedAt is not null,
            "a copied world lost its name, seed, profile, save or autosave");
        using (var opened = VolumeWorldSlot.OpenForCatalogue(fixture.Root, id, out var status))
        {
            Check(status == VolumeSlotStatus.Loaded && Same(opened?.Checkpoint, manual), "a copied world does not hold the last save");
            var offer = VolumeWorldSlot.ReadAutosave(fixture.Root, id, opened!.Checkpoint, settle: false);
            Check(Same(offer.Checkpoint, newer) && opened.TryResume(offer.Checkpoint!), "a copied world cannot continue its autosave");
            Check(opened.OpenWriter() is null, "a copied world cannot be saved");
        }
        Check(before.All(Snapshot(parent).Contains), "copying a world changed its original");

        // A copy of the copy is independent of both.
        before = Snapshot(parent);
        Check(VolumeWorldSlot.ReadCatalogueMetadata(fixture.Root, Copied(fixture with { Id = id })).Name == "Red Moon copy 2" &&
            before.All(Snapshot(parent).Contains), "a copy could not be copied");

        // The surviving older save of a damaged world becomes a writable copy.
        var damaged = Create(root, "copied-recovery");
        damaged.Write(2);
        var bytes = File.ReadAllBytes(damaged.Member(2));
        bytes[^1] ^= 1;
        File.WriteAllBytes(damaged.Member(2), bytes);
        using (var opened = VolumeWorldSlot.OpenForCatalogue(damaged.Root, Copied(damaged), out var status))
            Check(status == VolumeSlotStatus.Loaded && opened?.Checkpoint?.Tick == 101, "a recovered save was not copied");

        // Never saved by hand: the copy keeps that state and offers the autosave.
        var unsaved = Create(root, "copied-unsaved");
        Refused(unsaved, "has no save");
        newer = Autosave(unsaved, unsaved.Planet).Write(1);
        // A leftover intent of an interrupted first save is settled by opening the world, never by copying it.
        var intent = new byte[129];
        intent[0] = 1;
        SHA256.HashData(intent.AsSpan(0, 97)).CopyTo(intent, 97);
        File.WriteAllBytes(Path.Combine(unsaved.Directory, "volume.intent"), intent);
        parent = Path.GetDirectoryName(unsaved.Root)!;
        before = Snapshot(parent);
        id = Copied(unsaved);
        Check(before.All(Snapshot(parent).Contains), "copying an unsaved world changed its original");
        Check(VolumeWorldSlot.OpenForCatalogue(unsaved.Root, id, out var empty) is null && empty == VolumeSlotStatus.Empty &&
            Same(VolumeWorldSlot.ReadAutosave(unsaved.Root, id, null, settle: false).Checkpoint, newer),
            "the autosave of a world without a manual save was not copied");

        // A copy that fails halfway leaves nothing behind.
        var mismatched = Create(root, "copied-mismatch");
        Autosave(mismatched, new ReferencePlanet(Guid.NewGuid(), 7).Descriptor, seed: 7).Write(1);
        Refused(mismatched, "could not be copied");
        var corrupt = Create(root, "copied-corrupt");
        corrupt.Write(1);
        bytes = File.ReadAllBytes(corrupt.Member(1));
        bytes[^1] ^= 1;
        File.WriteAllBytes(corrupt.Member(1), bytes);
        Refused(corrupt, "is damaged and was not copied. Its files were kept.");
        Autosave(corrupt, corrupt.Planet).Write(1);
        Refused(corrupt, "Press Enter to continue its autosave");
        var unlocked = Create(root, "copied-unlocked");
        unlocked.Write(1);
        File.Delete(Path.Combine(unlocked.Directory, "volume.lock"));
        Refused(unlocked, "could not be confirmed");
        Refused(fixture with { Id = Guid.NewGuid() }, "was not copied");
        before = Snapshot(damaged.Root);
        using (File.Open(Path.Combine(damaged.Directory, "volume.lock"), FileMode.Open, FileAccess.Read, FileShare.None))
            Check(VolumeWorldSlot.CopyWorld(damaged.Root, damaged.Id) is { World: null } busy &&
                busy.Message.Contains("busy", StringComparison.Ordinal), "a busy world was copied");
        Preserved(before, damaged.Root);

        static Guid Copied(Fixture source)
        {
            var result = VolumeWorldSlot.CopyWorld(source.Root, source.Id);
            return result.World ?? throw new InvalidOperationException("Catalogue proof: " + result.Message);
        }

        static void Refused(Fixture source, string reason)
        {
            var parent = Path.GetDirectoryName(source.Root)!;
            var before = Snapshot(parent);
            var result = VolumeWorldSlot.CopyWorld(source.Root, source.Id);
            Check(result.World is null && result.Message.Contains(reason, StringComparison.Ordinal),
                $"expected a refused copy ({reason}), got: {result.Message}");
            Preserved(before, parent);
        }

        static bool Same(VolumeCheckpoint? actual, VolumeCheckpoint expected) => actual is not null &&
            actual.Tick == expected.Tick && actual.TerrainRevision == expected.TerrainRevision && actual.Planet == expected.Planet &&
            actual.Player == expected.Player && actual.Overlay.SequenceEqual(expected.Overlay) && actual.Game.SequenceEqual(expected.Game) &&
            actual.Operation.SlotId != expected.Operation.SlotId && actual.Lineage != expected.Lineage;

    }

    private static Fixture Autosave(Fixture world, PlanetDescriptor planet, ulong seed = 42)
    {
        var autosaves = VolumeWorldSlot.AutosaveRoot(world.Root, world.Id);
        Directory.CreateDirectory(autosaves);
        Guid slot = Guid.NewGuid(), lineage = Guid.NewGuid();
        var storage = VolumeCheckpointSlot.Reserve(autosaves, slot, lineage, planet, InventoryCheckpoint.Validate);
        WriteManifest(autosaves, slot, lineage, planet.WorldId, seed, legacy: false);
        return new(autosaves, slot, lineage, planet, storage);
    }

    private static void VerifyTrashInput()
    {
        var id = Guid.NewGuid();
        var page = new WorldCataloguePage([id], false, WorldCatalogueScanStatus.Ready, 1);
        var existing = new WorldCatalogueChoice(WorldCatalogueChoiceKind.Existing, id);
        var worlds = new WorldCatalogueSelection(freeTestWorld: true, restricted: false);
        worlds.ApplyPage(page);
        var ordinary = new WorldCatalogueSelection(freeTestWorld: false, restricted: false);
        ordinary.ApplyPage(page);
        Check(worlds.Choices.Any(static choice => choice.Kind == WorldCatalogueChoiceKind.SummitSea) &&
            ordinary.Choices.Any(static choice => choice.Kind == WorldCatalogueChoiceKind.SummitSea), "Summit Sea was not offered");
        Check(worlds.Handle(Keys(InputControl.Delete)) == WorldCatalogueAction.None &&
            worlds.Choices.All(static choice => choice.Kind != WorldCatalogueChoiceKind.Trash),
            "a new-world row could be deleted, or an empty trash was offered");
        worlds.ApplyPage(page, existing, hasTrash: true);
        Check(worlds.Choices[^1].Kind == WorldCatalogueChoiceKind.Trash, "deleted worlds were not offered");
        Check(worlds.Handle(Keys(InputControl.Delete, InputControl.Enter)) == WorldCatalogueAction.Delete && worlds.Selected == existing &&
            worlds.Handle(Keys(InputControl.Delete, InputControl.F5)) == WorldCatalogueAction.Refresh &&
            worlds.Handle(Keys(InputControl.Delete) with { TransitionLoss = true }) == WorldCatalogueAction.None,
            "delete changed its target, or bypassed refresh precedence or input rejection");

        var trash = new WorldCatalogueSelection(freeTestWorld: true, restricted: false, trash: true);
        trash.ApplyPage(page with { HasMore = true }, existing);
        Check(trash.Choices.Select(static choice => choice.Kind).SequenceEqual(
            [WorldCatalogueChoiceKind.Back, WorldCatalogueChoiceKind.Existing, WorldCatalogueChoiceKind.More]),
            "the deleted worlds offered other entries");
        foreach (var key in new[] { InputControl.F2, InputControl.F3, InputControl.Delete })
            Check(trash.Handle(Keys(key)) == WorldCatalogueAction.None, "a deleted world could be changed");
        Check(trash.Handle(Keys(InputControl.Enter)) == WorldCatalogueAction.Open && trash.Selected == existing, "a deleted world could not be chosen");
    }

    private static void VerifyTrash(string root)
    {
        var fixture = Create(root, "deleted");
        fixture.Write(2);
        Autosave(fixture, fixture.Planet).Write(3);
        Check(WorldName.TryWrite(fixture.Root, fixture.Id, "Red Moon"), "the trash fixture could not be named");
        var trash = WorldTrash.Root(fixture.Root);
        var parent = Path.GetDirectoryName(fixture.Root)!;
        var before = Files();
        Check(!WorldTrash.HasWorlds(fixture.Root), "an unused trash was offered");

        Moves(WorldTrash.Delete);
        Check(Listed(fixture.Root).Length == 0 && Listed(trash).SequenceEqual([fixture.Id]) && WorldTrash.HasWorlds(fixture.Root) &&
            !Directory.Exists(VolumeWorldSlot.AutosaveRoot(fixture.Root, fixture.Id)), "a deleted world was still listed or left files behind");
        Check(VolumeWorldSlot.ReadCatalogueMetadata(trash, fixture.Id) is { Name: "Red Moon", Generation: 2, AutosavedAt: not null },
            "a deleted world lost its name, save or autosave");
        Moves(WorldTrash.Restore);
        Restored("restoring changed the world");
        using (var opened = VolumeWorldSlot.OpenForCatalogue(fixture.Root, fixture.Id, out _))
            Check(opened is { ReadOnly: false } && opened.OpenWriter() is null, "a restored world cannot be saved");
        // Claiming the slot created its writer file.
        before = Files();

        // Files in use, in the world or in an autosave, stop the deletion before anything moves.
        var autosave = Directory.GetDirectories(VolumeWorldSlot.AutosaveRoot(fixture.Root, fixture.Id)).Single();
        foreach (var slot in new[] { fixture.Directory, autosave })
        {
            using (new FileStream(Path.Combine(slot, "volume.lock"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Check(WorldTrash.Delete(fixture.Root, fixture.Id) == WorldMoveResult.Busy, "a world in use was deleted");
            Restored("a refused deletion moved files");
        }

        // A second world with the same identity, for example from a backup, is never replaced.
        Directory.CreateDirectory(trash);
        var occupied = Path.Combine(trash, $"{fixture.Id:N}.wyu");
        File.WriteAllText(occupied, "occupied");
        Check(WorldTrash.Delete(fixture.Root, fixture.Id) == WorldMoveResult.Exists && File.ReadAllText(occupied) == "occupied",
            "a deletion replaced another world");
        File.Delete(occupied);
        // A file in the way of the autosaves fails the second step: the first one is undone.
        occupied = Path.GetDirectoryName(VolumeWorldSlot.AutosaveRoot(trash, fixture.Id))!;
        Directory.CreateDirectory(Path.GetDirectoryName(occupied)!);
        File.WriteAllText(occupied, "occupied");
        Check(WorldTrash.Delete(fixture.Root, fixture.Id) == WorldMoveResult.Failed && File.ReadAllText(occupied) == "occupied",
            "a blocked deletion was reported as done or replaced a file");
        File.Delete(occupied);
        Restored("a failed deletion was not undone");

        // Interrupted before the manifest, then renamed: two names must not keep the world in the trash.
        Moves(WorldTrash.Delete);
        File.Move(Path.Combine(trash, $"{fixture.Id:N}.wyu"), fixture.Manifest);
        Check(WorldName.TryWrite(fixture.Root, fixture.Id, "Blue Moon"), "an interrupted world could not be renamed");
        Moves(WorldTrash.Restore);
        Check(VolumeWorldSlot.ReadCatalogueMetadata(fixture.Root, fixture.Id) is { Name: "Blue Moon", Generation: 2 } &&
            !WorldTrash.HasWorlds(fixture.Root), "a renamed world could not be restored");
        File.Move(Path.Combine(trash, $"{fixture.Id:N}.name"), Path.Combine(fixture.Root, $"{fixture.Id:N}.name"), overwrite: true);
        Restored("two names changed the world");

        // A crash after the first step: deleting again moves the rest, and so does restoring.
        foreach (var finish in new Func<string, Guid, WorldMoveResult>[] { WorldTrash.Delete, WorldTrash.Restore })
        {
            Directory.Move(fixture.Directory, Path.Combine(trash, fixture.Id.ToString("N")));
            Check(Listed(fixture.Root).SequenceEqual([fixture.Id]) && Listed(trash).SequenceEqual([fixture.Id]), "an interrupted deletion was hidden");
            Moves(finish);
            if (Listed(trash).Length != 0)
                Moves(WorldTrash.Restore);
            Restored("an interrupted deletion could not be finished");
        }
        // Another game autosaved the world after its deletion: restoring keeps both autosaves.
        Moves(WorldTrash.Delete);
        Autosave(fixture, fixture.Planet).Write(1);
        Moves(WorldTrash.Restore);
        Check(before.All(Files().Contains) && VolumeWorldSlot.List(VolumeWorldSlot.AutosaveRoot(fixture.Root, fixture.Id)).Length == 2 &&
            !WorldTrash.HasWorlds(fixture.Root), "a later autosave blocked restoring a world or was lost");

        Check(WorldTrash.Delete(fixture.Root, Guid.NewGuid()) == WorldMoveResult.Failed, "a missing world was deleted");

        // A damaged world can be deleted too.
        File.WriteAllBytes(fixture.Member(2), new byte[16]);
        before = Files();
        Moves(WorldTrash.Delete);
        Moves(WorldTrash.Restore);
        Restored("a damaged world changed in the trash");

        // A copy that was killed halfway is listed without a manifest. Deleting removes it from the list with its autosaves.
        File.Delete(fixture.Manifest);
        before = Files();
        Moves(WorldTrash.Delete);
        Check(Listed(fixture.Root).Length == 0 && !Directory.Exists(VolumeWorldSlot.AutosaveRoot(fixture.Root, fixture.Id)),
            "an unfinished world could not be removed from the list");
        Moves(WorldTrash.Restore);
        Restored("an unfinished world changed in the trash");

        void Moves(Func<string, Guid, WorldMoveResult> move) =>
            Check(move(fixture.Root, fixture.Id) == WorldMoveResult.Moved, "a world could not be moved");
        void Restored(string message) => Check(before.SequenceEqual(Files()) && !WorldTrash.HasWorlds(fixture.Root), message);
        string[] Files() => [.. Snapshot(parent).Where(static entry => entry[0] == 'F')];
        static Guid[] Listed(string path)
        {
            using var reader = new WorldCatalogueReader(path);
            return [.. reader.ReadNext().Slots];
        }
    }

    // The start menu does everything through this class, so it has to keep the same files as the text menu.
    private static void VerifyLibrary(string root)
    {
        var (older, newer) = (Create(root, "library"), Create(root, "library"));
        older.Write(2);
        newer.Write(2);
        var time = older.StampMembers();
        File.SetLastWriteTimeUtc(newer.Member(1), time.AddHours(3).UtcDateTime);
        File.SetLastWriteTimeUtc(newer.Member(2), time.AddHours(4).UtcDateTime);
        var (first, second) = (newer.Id.ToString("N"), older.Id.ToString("N"));
        using var library = new WorldLibrary(older.Root);
        Check(library.FindNewest() is { } last && last.Id == first && last.Saved == time.AddHours(4), "Continue does not find the last save");
        var shelf = library.List(deleted: false, "");
        Check(shelf is { More: false, Deleted: false, Problem: "" } && shelf.Worlds.Select(static world => world.Id).SequenceEqual([first, second]), "the worlds are not listed by their last save");
        var world = library.Inspect(deleted: false, shelf.Worlds[1]);
        Check(world is { Condition: WorldCondition.Good, Seed: 42, Profile: ReferencePlanet.DisplayName } && world.Saved == SaveTime.Format(time.AddHours(2)), $"the details are wrong: {world}");

        library.Rename(second, "Red Moon");
        Check(library.List(deleted: false, second).Worlds.Single(entry => entry.Id == second).Name == "Red Moon", "the new name is not listed");
        var copy = library.Copy(second).Id;
        Check(copy != second && library.List(deleted: false, copy).Worlds.Count == 3, "the copy is not listed");
        library.Delete(copy);
        shelf = library.List(deleted: false, copy);
        Check(shelf is { Worlds.Count: 2, Deleted: true } && library.List(deleted: true, "").Worlds.Single().Id == copy, "the deleted world is in the wrong list");
        Check(library.Restore(copy).Id == copy && library.List(deleted: false, copy).Worlds.Count == 3 && library.Restore(copy).Id.Length == 0, "the world did not come back, or came back twice");

        Autosave(older, older.Planet).Write(3);
        Check(library.FindNewest()?.Id == second && library.List(deleted: false, "").Worlds[0].Id == second, "a newer autosave does not count as the last save");
        var unsaved = Create(root, "library-unsaved");
        Autosave(unsaved, unsaved.Planet).Write(1);
        using (var only = new WorldLibrary(unsaved.Root))
            Check(only.FindNewest()?.Id == unsaved.Id.ToString("N"), "Continue misses a world that has only an autosave");
        bool old;
        using (var slot = VolumeWorldSlot.OpenForCatalogue(older.Root, older.Id, out _))
            old = slot!.NeedsInventoryImport;
        var step = library.Open(second);
        Check(step.Opening == (old ? WorldOpening.Import : WorldOpening.Autosave), $"a world with a newer autosave opened as {step.Opening}");
        if (!old)
        {
            Check(step.Autosave is { World: "Red Moon", Autosaved.Length: > 0, Saved.Length: > 0, Damaged: false } && library.Answer(StartPages.LastSave).Opening == WorldOpening.Ready, "the last save did not open");
            using var opened = library.Take();
            Check(opened.Id == older.Id && !opened.ResumesAutosave, "another save opened");
        }
        library.Close();
        File.WriteAllText(newer.Manifest, "damaged");
        Check(library.Open(first) is { Opening: WorldOpening.Refused, Reason.Length: > 0 }, "a damaged world opened");

        var fixedKind = library.Kinds.ToList().FindIndex(static kind => kind.Seed is not null);
        Check(library.Create(fixedKind, "Caves", 7).Opening == WorldOpening.Ready, "a world was not created");
        using (var created = library.Take())
            Check(created.Cave?.Descriptor.Seed == library.Kinds[fixedKind].Seed && WorldName.Read(older.Root, created.Id) == "Caves", "a kind with one seed took another one or lost its name");
        Check(library.Create(1, "", 7).Opening == WorldOpening.Ready, "a second world was not created");
        using (var created = library.Take())
            Check(created.Planet?.Descriptor.Seed == 7 && WorldName.Read(older.Root, created.Id) is null, "the seed is lost");
    }

    private static void VerifyHealthy(string root)
    {
        var fixture = Create(root, "healthy");
        var saved = fixture.Write(2);
        var savedAt = fixture.StampMembers();
        var before = Snapshot(fixture.Root);
        var metadata = VolumeWorldSlot.ReadCatalogueMetadata(fixture.Root, fixture.Id);
        Check(metadata.CheckpointStatus == VolumeSlotStatus.Mismatch, "comparison did not expose the engine's actual winning checkpoint");
        Check(metadata.Seed == fixture.Planet.Seed && metadata.Profile == VolumeWorldSlot.WorldProfile.Reference &&
            metadata.Generation == 2 && metadata.Tick == saved.Tick && metadata.TerrainRevision == saved.TerrainRevision &&
            metadata.OperationNonce == saved.Operation.Nonce && metadata.Slot == fixture.Id && metadata.SavedAt == savedAt.AddHours(2),
            "metadata projected the comparison value instead of the real committed checkpoint");
        Check(metadata.Notice.Length <= 384, "fixed metadata notice became unbounded");
        using (var opened = VolumeWorldSlot.OpenForCatalogue(fixture.Root, fixture.Id, out var status))
            Check(opened?.Checkpoint?.Operation.Nonce == saved.Operation.Nonce && status == VolumeSlotStatus.Loaded,
                "read-only catalogue open lost its actual checkpoint");
        Preserved(before, fixture.Root);
        Check(!File.Exists(Path.Combine(fixture.Directory, "volume.writer")), "inspection created writer ownership");
        var legacy = Create(root, "legacy", legacy: true);
        var old = legacy.Write(1);
        var legacyMetadata = VolumeWorldSlot.ReadCatalogueMetadata(legacy.Root, legacy.Id);
        Check(legacyMetadata.Generation == 1 && legacyMetadata.OperationNonce == old.Operation.Nonce && legacyMetadata.Seed == 42,
            "supported legacy manifest lost its actual checkpoint metadata");
    }

    private static void VerifyRecovery(string root)
    {
        var fixture = Create(root, "recovery");
        fixture.Write(2);
        var first = VolumeCheckpointCodec.Decode(File.ReadAllBytes(fixture.Member(1)), fixture.Id, fixture.Lineage, fixture.Planet).Checkpoint
            ?? throw new InvalidOperationException("Recovery fixture had no first committed member.");
        var bytes = File.ReadAllBytes(fixture.Member(2));
        bytes[^1] ^= 1;
        File.WriteAllBytes(fixture.Member(2), bytes);
        var savedAt = fixture.StampMembers();
        var before = Snapshot(fixture.Root);
        var metadata = VolumeWorldSlot.ReadCatalogueMetadata(fixture.Root, fixture.Id);
        Check(metadata.CheckpointStatus == VolumeSlotStatus.ReadOnlyRecovery && metadata.Generation == 1 &&
            metadata.OperationNonce == first.Operation.Nonce && metadata.SavedAt == savedAt.AddHours(1), "damaged peer did not expose the verified surviving recovery cut");
        using (var opened = VolumeWorldSlot.OpenForCatalogue(fixture.Root, fixture.Id, out var status))
            Check(opened?.Checkpoint?.Operation.Nonce == first.Operation.Nonce && status == VolumeSlotStatus.ReadOnlyRecovery,
                "catalogue open lost the validated recovery checkpoint");
        Preserved(before, fixture.Root);
    }

    private static void VerifyIntents(string root)
    {
        var fixture = Create(root, "intent");
        fixture.Write(2);
        var intent = new byte[129];
        intent[0] = 2;
        HashFile(fixture.Member(1)).CopyTo(intent, 1);
        HashFile(fixture.Member(2)).CopyTo(intent, 65);
        SHA256.HashData(intent.AsSpan(0, 97)).CopyTo(intent, 97);
        var path = Path.Combine(fixture.Directory, "volume.intent");
        File.WriteAllBytes(path, intent);
        var before = Snapshot(fixture.Root);
        Check(VolumeWorldSlot.ReadCatalogueMetadata(fixture.Root, fixture.Id).Generation == 2, "valid retained publication intent was not recognized");
        Preserved(before, fixture.Root);
        Check(File.Exists(path), "read-only inspection cleared the valid retained intent");
        using (var opened = VolumeWorldSlot.OpenForCatalogue(fixture.Root, fixture.Id, out var status))
            Check(opened?.Checkpoint?.Generation == 2 && status == VolumeSlotStatus.Loaded,
                "catalogue open did not reuse the actual read-only validated checkpoint");
        Preserved(before, fixture.Root);
        intent[^1] ^= 1;
        File.WriteAllBytes(path, intent);
        before = Snapshot(fixture.Root);
        var uncertain = VolumeWorldSlot.ReadCatalogueMetadata(fixture.Root, fixture.Id);
        Check(uncertain.CheckpointStatus == VolumeSlotStatus.Indeterminate && uncertain.Generation is null && uncertain.OperationNonce is null,
            "unresolved intent published unconfirmed metadata");
        using (var opened = VolumeWorldSlot.OpenForCatalogue(fixture.Root, fixture.Id, out var status))
            Check(opened is null && status == VolumeSlotStatus.Indeterminate, "unresolved intent was adopted by catalogue open");
        Preserved(before, fixture.Root);
    }

    private static void VerifyLocks(string root)
    {
        var fixture = Create(root, "locks");
        fixture.Write(1);
        var before = Snapshot(fixture.Root);
        using (File.Open(Path.Combine(fixture.Directory, "volume.lock"), FileMode.Open, FileAccess.Read, FileShare.None))
            Check(VolumeWorldSlot.ReadCatalogueMetadata(fixture.Root, fixture.Id).CheckpointStatus == VolumeSlotStatus.Busy,
                "actual protocol-lease contention was not reported");
        Preserved(before, fixture.Root);
        File.Delete(Path.Combine(fixture.Directory, "volume.lock"));
        before = Snapshot(fixture.Root);
        var missing = VolumeWorldSlot.ReadCatalogueMetadata(fixture.Root, fixture.Id);
        Check(missing.CheckpointStatus == VolumeSlotStatus.Indeterminate && missing.Generation is null,
            "missing read-only lease was treated as confirmed metadata");
        Preserved(before, fixture.Root);
        using (var opened = VolumeWorldSlot.OpenForCatalogue(fixture.Root, fixture.Id, out var status))
            Check(opened is null && status == VolumeSlotStatus.Indeterminate, "catalogue open created or bypassed its missing read-only lease");
        Preserved(before, fixture.Root);
        Check(!File.Exists(Path.Combine(fixture.Directory, "volume.lock")), "inspection recreated the missing lock");

        var writerFixture = Create(root, "writer");
        writerFixture.Write(1);
        File.WriteAllBytes(Path.Combine(writerFixture.Directory, "volume.writer"), []);
        before = Snapshot(writerFixture.Root);
        using (var writer = writerFixture.Storage.OpenWriter(out var opened))
        {
            Check(writer is not null && opened.Status == VolumeSlotStatus.Loaded, "writer fixture could not claim its independent ownership lease");
            Check(VolumeWorldSlot.ReadCatalogueMetadata(writerFixture.Root, writerFixture.Id).Generation == 1,
                "metadata reading incorrectly inferred persistent writer contention from a distinct lease");
        }
        Preserved(before, writerFixture.Root);
    }

    private static void VerifyFailures(string root)
    {
        var empty = Create(root, "empty");
        var before = Snapshot(empty.Root);
        Check(VolumeWorldSlot.ReadCatalogueMetadata(empty.Root, empty.Id).CheckpointStatus == VolumeSlotStatus.Empty,
            "empty reserved world did not remain distinguishable");
        Preserved(before, empty.Root);
        var damaged = Create(root, "damaged");
        damaged.Write(1);
        var bytes = File.ReadAllBytes(damaged.Member(1)); bytes[^1] ^= 1; File.WriteAllBytes(damaged.Member(1), bytes);
        before = Snapshot(damaged.Root);
        Check(VolumeWorldSlot.ReadCatalogueMetadata(damaged.Root, damaged.Id).CheckpointStatus == VolumeSlotStatus.Corrupt,
            "damaged checkpoint was labelled known/empty");
        using (var opened = VolumeWorldSlot.OpenForCatalogue(damaged.Root, damaged.Id, out var status))
            Check(opened is null && status == VolumeSlotStatus.Corrupt, "corrupt checkpoint opened through the catalogue");
        Preserved(before, damaged.Root);
        bytes[0] ^= 1; File.WriteAllBytes(damaged.Member(1), bytes);
        before = Snapshot(damaged.Root);
        var incompatible = VolumeWorldSlot.ReadCatalogueMetadata(damaged.Root, damaged.Id);
        Check(incompatible.CheckpointStatus == VolumeSlotStatus.Incompatible && incompatible.Generation is null,
            "incompatible checkpoint exposed a generation");
        Preserved(before, damaged.Root);

        var missing = Create(root, "missing-manifest");
        File.Delete(missing.Manifest);
        before = Snapshot(missing.Root);
        Check(VolumeWorldSlot.ReadCatalogueMetadata(missing.Root, missing.Id) is { Seed: null, Profile: null, Generation: null },
            "missing manifest supplied invented metadata");
        Preserved(before, missing.Root);
        var orphanRoot = Path.Combine(root, "orphan", "v2"); Directory.CreateDirectory(orphanRoot);
        var orphanId = Guid.NewGuid(); WriteManifest(orphanRoot, orphanId, Guid.NewGuid(), Guid.NewGuid(), 42, false);
        before = Snapshot(orphanRoot);
        using var reader = new WorldCatalogueReader(orphanRoot);
        Check(reader.ReadNext().Slots.Contains(orphanId), "orphan manifest was hidden");
        Check(VolumeWorldSlot.ReadCatalogueMetadata(orphanRoot, orphanId).Generation is null, "missing world directory exposed a checkpoint");
        Preserved(before, orphanRoot);
    }

    private static void VerifyOversized(string root)
    {
        var fixture = Create(root, "oversized-member");
        using (var file = File.Create(fixture.Member(1))) file.SetLength(VolumeCheckpointCodec.MaximumBytes + 1L);
        var before = Snapshot(fixture.Root);
        Check(VolumeWorldSlot.ReadCatalogueMetadata(fixture.Root, fixture.Id) is { CheckpointStatus: VolumeSlotStatus.Incompatible, Generation: null },
            "oversized member bypassed the existing codec bound");
        Preserved(before, fixture.Root);
        var manifest = Create(root, "oversized-manifest");
        using (var file = File.Create(manifest.Manifest)) file.SetLength(4 * 1024 * 1024);
        before = Snapshot(manifest.Root);
        Check(VolumeWorldSlot.ReadCatalogueMetadata(manifest.Root, manifest.Id) is { Seed: null, Profile: null, Generation: null },
            "oversized manifest supplied partial unverified values");
        Preserved(before, manifest.Root);
    }

    private static void VerifyNamespaces(string root)
    {
        var id = Guid.NewGuid();
        var normal = Create(root, "normal", 42, id);
        var test = Create(root, "test", 99, id);
        var normalCut = normal.Write(1); var testCut = test.Write(1);
        var normalBefore = Snapshot(normal.Root); var testBefore = Snapshot(test.Root);
        var normalMetadata = VolumeWorldSlot.ReadCatalogueMetadata(normal.Root, id);
        var testMetadata = VolumeWorldSlot.ReadCatalogueMetadata(test.Root, id);
        Check(normalMetadata.Seed == 42 && testMetadata.Seed == 99 &&
            normalMetadata.OperationNonce == normalCut.Operation.Nonce && testMetadata.OperationNonce == testCut.Operation.Nonce,
            "same GUID crossed its normal/test-world root boundary");
        Preserved(normalBefore, normal.Root); Preserved(testBefore, test.Root);
        var invalid = Create(root, "failed-open");
        var bytes = File.ReadAllBytes(invalid.Manifest); bytes[48] = byte.MaxValue; File.WriteAllBytes(invalid.Manifest, bytes);
        var before = Snapshot(invalid.Root);
        var result = VolumeWorldSlot.ReadCatalogueMetadata(invalid.Root, invalid.Id);
        Check(result.Seed is null && result.Profile is null && result.Generation is null, "invalid profile was presented as known metadata");
        using var opened = VolumeWorldSlot.OpenForCatalogue(invalid.Root, invalid.Id, out var status);
        Check(opened is null && status == VolumeSlotStatus.Incompatible, "unsupported profile opened a world");
        Preserved(before, invalid.Root);
    }

    private static void VerifyRootBoundary(string root)
    {
        var fixture = Create(root, "junction-target");
        fixture.Write(1);
        var before = Snapshot(fixture.Root);
        var targetParent = Path.GetDirectoryName(fixture.Root)!;
        var link = Path.Combine(root, "junction-alias");
        Junction(link, targetParent);
        AssertRejected(Path.Combine(link, "v2"), fixture.Id);
        // These are rejected lexically. No UNC share lookup is an acceptable prerequisite.
        AssertRejected(@"\\localhost\unavailable-wyu-catalogue-proof\v2", fixture.Id);
        AssertRejected(@"\\?\UNC\localhost\unavailable-wyu-catalogue-proof\v2", fixture.Id);
        Preserved(before, fixture.Root);

        // A linked trash, or a linked autosave folder in it, never receives a world.
        var elsewhere = Path.Combine(root, "junction-elsewhere");
        Directory.CreateDirectory(elsewhere);
        foreach (var name in new[] { "trash", Path.Combine("trash", "autosave") })
        {
            var linked = Path.Combine(targetParent, name);
            Directory.CreateDirectory(Path.GetDirectoryName(linked)!);
            Junction(linked, elsewhere);
            Check(WorldTrash.Delete(fixture.Root, fixture.Id) == WorldMoveResult.Failed, "a world was deleted through a link");
            Preserved(before, fixture.Root);
            Directory.Delete(linked);
        }

        static void Junction(string link, string target)
        {
            var start = new System.Diagnostics.ProcessStartInfo
            {
                FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "cmd.exe"),
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            start.Arguments = $"/d /c mklink /J \"{link}\" \"{target}\"";
            using (var command = System.Diagnostics.Process.Start(start) ?? throw new InvalidOperationException("Could not start junction fixture setup."))
            {
                var output = command.StandardOutput.ReadToEnd();
                var error = command.StandardError.ReadToEnd();
                command.WaitForExit();
                Check(command.ExitCode == 0 && (File.GetAttributes(link) & FileAttributes.ReparsePoint) != 0,
                    $"Junction fixture prerequisite failed (exit {command.ExitCode}): {output} {error}");
            }
        }

        static void AssertRejected(string path, Guid selected)
        {
            using var reader = new WorldCatalogueReader(path);
            var page = reader.ReadNext();
            Check(page.Status == WorldCatalogueScanStatus.Unavailable && page.Slots.IsEmpty && !page.HasMore,
                "unsupported root exposed world identities");
            page = reader.Refresh(selected);
            Check(page.Status == WorldCatalogueScanStatus.Unavailable && page.Slots.IsEmpty,
                "refresh retained an identity through an unsupported root");
            var metadata = VolumeWorldSlot.ReadCatalogueMetadata(path, selected);
            Check(metadata is { Seed: null, Profile: null, Generation: null, OperationNonce: null },
                "unsupported root exposed seed/profile/checkpoint identity");
            using var opened = VolumeWorldSlot.OpenForCatalogue(path, selected, out _);
            Check(opened is null, "unsupported root opened a world");
        }
    }
    private static Fixture Create(string root, string name, ulong seed = 42, Guid? id = null, bool legacy = false)
    {
        var directory = Path.Combine(root, name, "v2"); Directory.CreateDirectory(directory);
        var slot = id ?? Guid.NewGuid(); var lineage = Guid.NewGuid(); var world = legacy ? slot : Guid.NewGuid();
        var planet = new ReferencePlanet(world, seed).Descriptor;
        var storage = VolumeCheckpointSlot.Reserve(directory, slot, lineage, planet, InventoryCheckpoint.Validate);
        WriteManifest(directory, slot, lineage, world, seed, legacy);
        return new(directory, slot, lineage, planet, storage);
    }

    private static void WriteManifest(string root, Guid id, Guid lineage, Guid world, ulong seed, bool legacy)
    {
        var bytes = new byte[legacy ? 32 : 49];
        (legacy ? "WYUVOL01"u8 : "WYUVOL05"u8).CopyTo(bytes);
        WriteUInt64LittleEndian(bytes.AsSpan(8), seed); lineage.TryWriteBytes(bytes.AsSpan(16));
        if (!legacy) { world.TryWriteBytes(bytes.AsSpan(32)); bytes[48] = (byte)VolumeWorldSlot.WorldProfile.Reference; }
        File.WriteAllBytes(Path.Combine(root, $"{id:N}.wyu"), bytes);
    }

    private sealed record Fixture(string Root, Guid Id, Guid Lineage, PlanetDescriptor Planet, VolumeCheckpointSlot Storage)
    {
        internal string Directory => Path.Combine(Root, Id.ToString("N"));
        internal string Manifest => Path.Combine(Root, $"{Id:N}.wyu");
        internal string Member(ulong generation) => Path.Combine(Directory, generation % 2 == 1 ? "volume.a" : "volume.b");
        internal DateTimeOffset StampMembers()
        {
            var start = new DateTimeOffset(2026, 12, 25, 12, 0, 0, TimeSpan.Zero);
            File.SetLastWriteTimeUtc(Member(1), start.AddHours(1).UtcDateTime);
            File.SetLastWriteTimeUtc(Member(2), start.AddHours(2).UtcDateTime);
            return start;
        }
        internal VolumeCheckpoint Write(ulong generation)
        {
            VolumeCheckpoint? latest = null;
            var player = new PlanetWalkState(new(0, Planet.RadiusMeters, 0), new(1, 0, 0), default);
            Span<byte> game = stackalloc byte[512];
            for (ulong current = 1; current <= generation; current++)
            {
                var length = InventoryCheckpoint.Write(InventoryState.Starter, null, player, 7, 123, game);
                Check(length > 0, "fixture game payload could not be encoded");
                latest = new(new(Id, current - 1, Guid.NewGuid()), Lineage, Planet, 100 + current, 7,
                    new byte[8], game[..length], player: player);
                Check(InventoryCheckpoint.Validate(latest) == SaveGameValidation.Valid, "fixture checkpoint was not valid game data");
                File.WriteAllBytes(Member(current), VolumeCheckpointCodec.Encode(latest));
            }
            return latest ?? throw new InvalidOperationException("Positive generation required.");
        }
    }

    private static string[] Snapshot(string root) => Directory.EnumerateFileSystemEntries(root, "*", SearchOption.AllDirectories)
        .Select(path => (File.GetAttributes(path) & FileAttributes.Directory) != 0
            ? "D " + Path.GetRelativePath(root, path)
            : "F " + Path.GetRelativePath(root, path) + " " + new FileInfo(path).Length + " " + Convert.ToHexString(HashFile(path)))
        .Order(StringComparer.Ordinal).ToArray();
    private static byte[] HashFile(string path) { using var file = File.OpenRead(path); return SHA256.HashData(file); }
    private static void Preserved(string[] before, string root) => Check(before.SequenceEqual(Snapshot(root)), "browsing or failed open changed existing files/bytes");
    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException("Catalogue proof: " + message); }
    private static InputSnapshot Keys(params InputControl[] controls) => new(1,
        controls.Select((control, index) => new InputEvent(InputEventKind.Pressed, InputDevice.Keyboard, control,
            (ulong)index + 1, 0, default, 0)).ToImmutableArray(), controls.ToImmutableArray(), null, false);
}
