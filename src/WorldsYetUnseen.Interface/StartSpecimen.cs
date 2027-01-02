using System.Globalization;

namespace WorldsYetUnseen.Interface;

/// <summary>The pages before a world opens in every state, for previews and tests.</summary>
public static class StartSpecimen
{
    private const string Time = "2027-01-01 20:15";
    private static readonly MenuShortcut F2 = new(1, "F2"), F3 = new(2, "F3"), Del = new(3, "Del"), F5 = new(4, "F5");

    public static ValueList<WorldKind> Kinds { get; } =
    [
        new("Far Horizon", "Biomes, weather, sky, shadows and vegetation."),
        new("Summit Sea", "Preview with continents, coasts, mountains and climate zones."),
        new("Ember Caves", "Caves below a small world.", 4217),
    ];

    public static WorldEntry Longest { get; } = new("ffffffffffffffffffffffffffffffff", "WWWWWWWWWWWWWWWWWWWWWWWW")
    {
        Condition = WorldCondition.ReadOnly, Profile = "Summit Sea", Seed = ulong.MaxValue, Saved = Time, Autosaved = Time,
        Finding = "Verified recovery checkpoint; opening is read-only.",
    };

    public static ValueList<WorldEntry> Worlds(int count) =>
    [
        .. Enumerable.Range(1, count).Select(index => new WorldEntry(index.ToString("x8", CultureInfo.InvariantCulture) + new string('0', 24), index % 4 == 0 ? "" : $"World number {index}")
        {
            Condition = WorldCondition.Good, Profile = "Far Horizon", Seed = (ulong)index * 7919, Saved = Time,
        }),
    ];

    /// <param name="selected">Place of the selected world.</param>
    public static MenuPage List(ValueList<WorldEntry> worlds, int selected = 0, string notice = "", string problem = "", bool more = false) =>
        StartPages.WorldsPage(new(worlds)
        {
            Selected = selected < worlds.Count ? worlds[selected].Id : "", Deleted = worlds.Count > 1, More = more, Notice = notice, Problem = problem,
        }, F2, F3, Del, F5);

    /// <summary>Every page, with the row that has the focus.</summary>
    public static IEnumerable<(string Name, MenuPage Page, string? Row)> Pages()
    {
        yield return ("first", StartPages.StartPage(new()), null);
        yield return ("again", StartPages.StartPage(new() { Last = new("Summit Sea", Time) }), null);
        yield return ("notice", StartPages.StartPage(new() { Notice = "Full screen is not available; using a window" }), null);

        yield return ("worlds-none", List([]), null);
        yield return ("worlds-problem", List([], problem: "The world list is unavailable. Check storage access, then refresh."), null);
        yield return ("worlds-one", List(Worlds(1)), null);
        yield return ("worlds-many", List(Worlds(60), 29, more: true), At(Worlds(60)[29]));
        ValueList<WorldEntry> mixed =
        [
            Longest,
            new("0123456789abcdef0123456789abcdef", "From tomorrow") { Condition = WorldCondition.Newer },
            new("1123456789abcdef0123456789abcdef", "Broken") { Condition = WorldCondition.Damaged, Profile = "Far Horizon", Seed = 7, Autosaved = Time },
            new("2123456789abcdef0123456789abcdef", "") { Condition = WorldCondition.Unsaved, Profile = "Far Horizon", Seed = 8 },
            new("3123456789abcdef0123456789abcdef", "Just seen") { Condition = WorldCondition.Unknown },
        ];
        for (var index = 0; index < mixed.Count; index++)
            yield return ($"worlds-{mixed[index].Condition.ToString().ToLowerInvariant()}", List(mixed, index), At(mixed[index]));
        yield return ("worlds-notice", List(mixed, notice: "The name could not be saved. Its world files were kept. Check storage access, then try again."), null);
        yield return ("deleted", StartPages.DeletedPage(new(mixed) { Selected = Longest.Id }, F5), null);

        yield return ("new", StartPages.NewWorldPage(new(Kinds, 0)), null);
        yield return ("new-fixed", StartPages.NewWorldPage(new(Kinds, 2)), StartPages.Seed);
        yield return ("new-too-large", StartPages.NewWorldPage(new(Kinds, 1) { Name = "WWWWWWWWWWWWWWWWWWWWWWWW", Seed = "99999999999999999999" }), StartPages.Seed);

        yield return ("autosave", StartPages.AutosavePage(new("Summit Sea") { Autosaved = Time, Saved = Time }), null);
        yield return ("autosave-only", StartPages.AutosavePage(new("Summit Sea") { Autosaved = Time }), null);
        yield return ("autosave-damaged", StartPages.AutosavePage(new("Summit Sea") { Autosaved = Time, Saved = Time, Damaged = true }), null);
        yield return ("autosave-unreadable", StartPages.AutosavePage(new("Summit Sea") { Saved = Time }), null);

        yield return ("import", StartPages.ImportPage("Summit Sea"), null);
        yield return ("rename", StartPages.RenamePage(Longest.Title, Longest.Name), null);
        yield return ("briefing", StartPages.BriefingPage("Rescue: ready for flight",
        [
            new("Move", "Move with W, A, S and D. Look and aim with the mouse."),
            new("Mine", "Follow the objective marker. Aim at orange stone and press E to mine."),
            new("Build", "Follow the build marker. Aim at the marked pad and press E to build and activate."),
            new("Save", "Esc opens Pause. Select Save to keep progress. Continue resumes it from this menu."),
        ]), null);
        yield return ("missions", StartPages.MissionPage(
        [
            new("0", "Rescue", "The whole mission from the start.", Time), new("1", "Rescue: three stone", "Starts with the stone in the pack."),
            new("2", "Rescue: built beacon", "Starts after the building."), new("3", "Rescue: ready for flight", "Starts next to the craft."),
        ]), null);

        static string At(WorldEntry world) => StartPages.RowOf(world.Id);
    }

    public static IEnumerable<(string Name, LoadingState State)> Loading()
    {
        yield return ("loading", new("Summit Sea", "Shaping the ground") { Seed = 7919, Ready = 12, Total = 40 });
        yield return ("loading-unknown", new(Longest.Name, "Starting the graphics") { Seed = ulong.MaxValue });
    }

    /// <summary>The page as the menu shows it in this window.</summary>
    public static MenuState Show(MenuPage page, string? row, in InterfacePage room)
    {
        var menu = new Menu();
        menu.Show(page, room);
        if (row is not null)
            menu.Select(row);
        return menu.Show(page, room);
    }
}
