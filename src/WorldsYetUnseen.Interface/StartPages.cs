using System.Globalization;
using System.Text;

namespace WorldsYetUnseen.Interface;

/// <summary>The first page of the game.</summary>
public sealed record StartState
{
    /// <summary>The last saved world or mission, or null when nothing was saved yet.</summary>
    public SavedGame? Last { get; init; }
    public string Notice { get; init; } = "";
}

/// <param name="Name">What the player called it.</param>
/// <param name="Saved">When it was saved, in the words of the host.</param>
public sealed record SavedGame(string Name, string Saved);

public enum WorldCondition : byte
{
    /// <summary>The details are not read yet.</summary>
    Unknown,
    Good,
    /// <summary>Opens, but can only be looked at.</summary>
    ReadOnly,
    /// <summary>Was made but never saved by hand.</summary>
    Unsaved,
    /// <summary>Cannot be opened at the moment.</summary>
    Busy,
    /// <summary>Comes from a newer version or has unknown data.</summary>
    Newer,
    Damaged,
}

/// <summary>One world in the list.</summary>
/// <param name="Id">The same for as long as the world exists.</param>
/// <param name="Name">What the player called it, or nothing.</param>
public sealed record WorldEntry(string Id, string Name)
{
    public WorldCondition Condition { get; init; }
    public string Profile { get; init; } = "";
    public ulong? Seed { get; init; }
    public string Saved { get; init; } = "";
    /// <summary>When a newer automatic save was made, or nothing.</summary>
    public string Autosaved { get; init; } = "";
    /// <summary>What the last check found out, in the words of the host.</summary>
    public string Finding { get; init; } = "";

    /// <summary>A world without a name is called by the beginning of its identity.</summary>
    public string Title => Name.Length > 0 ? Name : $"World {Id[..Math.Min(8, Id.Length)]}";
}

public sealed record WorldsState(ValueList<WorldEntry> Worlds)
{
    public string Title { get; init; } = "Worlds";
    /// <summary>The world that the actions belong to, from <see cref="MenuState.Selected"/>.</summary>
    public string Selected { get; init; } = "";
    /// <summary>True when the list goes on and the next part is not read yet.</summary>
    public bool More { get; init; }
    /// <summary>True while there are deleted worlds to restore.</summary>
    public bool Deleted { get; init; }
    /// <summary>Why the list could not be read, or nothing.</summary>
    public string Problem { get; init; } = "";
    public string Notice { get; init; } = "";
}

/// <summary>A kind of world.</summary>
/// <param name="Name">Short name.</param>
/// <param name="Detail">One sentence about it.</param>
/// <param name="Seed">The only seed of this kind, or null when the player chooses.</param>
public sealed record WorldKind(string Name, string Detail, ulong? Seed = null);

public sealed record NewWorldState(ValueList<WorldKind> Kinds, int Kind)
{
    public string Name { get; init; } = "";
    /// <summary>As typed. Empty means a random one.</summary>
    public string Seed { get; init; } = "";
    public string Notice { get; init; } = "";
}

/// <param name="Saved">When it was saved, or nothing.</param>
public sealed record MissionEntry(string Id, string Name, string Detail, string Saved = "");

/// <param name="Name">One or two words.</param>
public sealed record MissionStep(string Name, string Detail);

/// <summary>The choice between an automatic save and the last save by hand.</summary>
/// <param name="World">Name of the world.</param>
public sealed record AutosaveState(string World)
{
    /// <summary>When the automatic save was made, or null when it cannot be read.</summary>
    public string? Autosaved { get; init; }
    /// <summary>When the world was last saved by hand, or null when it never was.</summary>
    public string? Saved { get; init; }
    /// <summary>The save by hand cannot be written any more. The automatic save then goes on in a new world.</summary>
    public bool Damaged { get; init; }
}

/// <summary>The pages before a world opens. They only describe. The host reads, writes and answers the requests.</summary>
public static class StartPages
{
    public const string Continue = "continue", NewWorld = "new", Worlds = "worlds", Mission = "mission", Settings = "settings", Controls = "controls", Exit = "exit";
    public const string Rename = "rename", Copy = "copy", Delete = "delete", Deleted = "deleted", Refresh = "refresh", More = "more", Restore = "restore";
    public const string Kind = "kind", Name = "name", Seed = "seed", Random = "random", Create = "create";
    public const string Autosave = "autosave", LastSave = "last-save", Retry = "retry", Import = "import", Start = "start", TestWorlds = "test-worlds";
    /// <summary>Stands before the id of a world, so no world can share the id of an action.</summary>
    private const string World = "world:";
    private const string NoWorld = "There is no world here.";

    public const int NameLength = 24;
    /// <summary>The digits of the largest seed.</summary>
    public const int SeedLength = 20;

    public static MenuPage StartPage(StartState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new("start", "Worlds Yet Unseen")
        {
            Items =
            [
                .. state.Last is { } last ? [new MenuButton(Continue, "Continue") { Value = last.Saved, Detail = last.Name }] : Array.Empty<MenuControl>(),
                new MenuButton(NewWorld, "New World") { Detail = "Choose a kind of world and explore it." },
                new MenuButton(Worlds, "Worlds") { Detail = "Open, rename, copy or delete your worlds." },
                new MenuButton(Mission, "Test mission") { Detail = "A short rescue mission, apart from your worlds." },
                new MenuButton(Controls, "Controls") { Detail = "Which keys do what." },
                new MenuButton(Settings, "Settings") { Detail = "Picture, sound and keys." },
                new MenuButton(Exit, "Exit"),
            ],
            Notice = state.Notice,
            // Leaving the game takes a row of its own, so a repeated Escape never closes it.
            Back = "",
        };
    }

    /// <param name="state">The worlds.</param>
    /// <param name="rename">Key for <see cref="Rename"/>, from the host.</param>
    /// <param name="copy">Key for <see cref="Copy"/>.</param>
    /// <param name="delete">Key for <see cref="Delete"/>.</param>
    /// <param name="refresh">Key for <see cref="Refresh"/>.</param>
    public static MenuPage WorldsPage(WorldsState state, MenuShortcut? rename = null, MenuShortcut? copy = null, MenuShortcut? delete = null, MenuShortcut? refresh = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        var world = state.Worlds.FirstOrDefault(entry => entry.Id == state.Selected);
        var missing = world is null ? state.Worlds.Count == 0 ? NoWorld : "Select a world first." : null;
        return new("worlds", state.Title)
        {
            Items = Rows(state, ""),
            Actions =
            [
                new(NewWorld, "New World"),
                new(Rename, "Rename") { Shortcut = rename, Unavailable = missing },
                new(Copy, "Copy") { Shortcut = copy, Unavailable = missing },
                new(Delete, "Delete")
                {
                    Shortcut = delete, Unavailable = missing,
                    Question = new($"Delete the world \"{world?.Title}\"? You can restore it from the deleted worlds.", "Delete", "Keep"),
                },
                new(Deleted, "Deleted worlds") { Unavailable = state.Deleted ? null : "There are no deleted worlds." },
                new(Refresh, "Refresh") { Shortcut = refresh },
            ],
            Empty = state.Problem.Length > 0 ? state.Problem : "No worlds yet. Create the first one.",
            Notice = state.Notice,
        };
    }

    public static MenuPage DeletedPage(WorldsState state, MenuShortcut? refresh = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new("deleted", "Deleted worlds")
        {
            Items = Rows(state, "Enter restores this world.\n"),
            Actions =
            [
                new(Restore, "Restore") { Unavailable = state.Worlds.Any(entry => entry.Id == state.Selected) ? null : state.Worlds.Count == 0 ? NoWorld : "Select a world first." },
                new(Refresh, "Refresh") { Shortcut = refresh },
            ],
            Empty = state.Problem.Length > 0 ? state.Problem : "No deleted worlds.",
            Notice = state.Notice,
        };
    }

    public static MenuPage NewWorldPage(NewWorldState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var kind = state.Kinds[state.Kind];
        var digits = state.Seed.Length == 0 || ulong.TryParse(state.Seed, NumberStyles.None, CultureInfo.InvariantCulture, out _);
        var seed = kind.Seed is null;
        return new("new-world", "New World")
        {
            Items =
            [
                new MenuChoice(Kind, "Kind", [.. state.Kinds.Select(entry => entry.Name)], state.Kind) { Detail = kind.Detail },
                NameField(state.Name),
                new MenuTextField(Seed, "Seed", kind.Seed?.ToString(CultureInfo.InvariantCulture) ?? state.Seed, SeedLength)
                {
                    Placeholder = "Random", Detail = "The same seed always gives the same world.\nLeave it empty for a random one.", Accepts = InSeed,
                    Unavailable = seed ? null : "This kind has only one world.",
                    Error = digits || !seed ? null : $"The largest seed is {ulong.MaxValue.ToString(CultureInfo.InvariantCulture)}.",
                },
            ],
            Actions =
            [
                new(Random, "Random seed") { Unavailable = seed ? null : "This kind has only one world." },
                new(Create, "Create world") { Unavailable = digits || !seed ? null : "The seed is too large." },
            ],
            Notice = state.Notice,
        };
    }

    /// <summary>One text field. The host opens it with <see cref="Menu.Edit"/>.</summary>
    /// <param name="world">What the world is called now.</param>
    /// <param name="name">Its name, or nothing.</param>
    public static MenuPage RenamePage(string world, string name) => new("rename", "Rename world")
    {
        Items = [NameField(name) with { Detail = $"{world}\nUp to {NameLength} letters, digits, spaces and . , -\nLeave it empty to remove the name." }],
    };

    public static MenuPage AutosavePage(AutosaveState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var (title, note) = state.Autosaved is null ? ("Autosave unavailable", "The autosave could not be read. Its files stay until it can be read.")
            : state.Damaged ? ("Last save damaged", "The autosave is intact. The damaged files are kept.")
            : state.Saved is null ? ("Autosave found", "This world was never saved by hand.")
            : ("Autosave found", "It holds progress that your last save does not. Your last save stays as it is until you save. If you continue it, the next autosave replaces this one.");
        return new("autosave", title)
        {
            Items =
            [
                state.Autosaved is { } autosaved
                    ? new MenuButton(Autosave, state.Damaged ? "Continue autosave in a new world" : "Continue autosave") { Value = autosaved, Detail = $"{state.World}\n{note}" }
                    : new MenuButton(Retry, "Read the autosave again") { Detail = $"{state.World}\n{note}" },
                .. state.Saved is { } saved
                    ? [new MenuButton(LastSave, state.Damaged ? "Open last save read-only" : "Continue last save") { Value = saved, Detail = $"{state.World}\n{note}" }]
                    : Array.Empty<MenuControl>(),
            ],
        };
    }

    /// <summary>The question before a save of an old version opens. The old one stays.</summary>
    public static MenuPage ImportPage(string world) => new("import", "Import saved world")
    {
        Items = [new MenuButton(Import, "Import into a new world") { Detail = $"{world}\nThis save comes from an older version. The original is kept." }],
    };

    /// <summary>The missions to try out, each with the time of its own save.</summary>
    public static MenuPage MissionPage(ValueList<MissionEntry> missions, string notice = "") => new("missions", "Test mission")
    {
        Items = [.. missions.Select(mission => new MenuButton(mission.Id, mission.Name) { Value = mission.Saved, Detail = mission.Detail })],
        Notice = notice,
    };

    /// <summary>What to do in a mission, before it starts. The ids of the steps are their numbers.</summary>
    public static MenuPage BriefingPage(string mission, ValueList<MissionStep> steps) => new("briefing", mission)
    {
        Items =
        [
            new MenuButton(Start, "Start mission") { Detail = "The steps below say what to do." },
            .. steps.Select((step, index) => new MenuButton(index.ToString(CultureInfo.InvariantCulture), $"{index + 1}  {step.Name}") { Detail = step.Detail }),
        ],
    };

    /// <summary>The world of a row, or null when the row is no world.</summary>
    public static string? WorldOf(string? control) => control?.StartsWith(World, StringComparison.Ordinal) == true ? control[World.Length..] : null;

    /// <summary>The row of a world, for <see cref="Menu.Select"/>.</summary>
    public static string RowOf(string world) => World + world;

    private static ValueList<MenuControl> Rows(WorldsState state, string hint) =>
    [
        .. state.Worlds.Select(world => new MenuButton(RowOf(world.Id), world.Title)
        {
            Value = world.Saved, SelectsFirst = true,
            Icon = world.Condition is WorldCondition.ReadOnly or WorldCondition.Busy ? Icon.Warning : Icon.None,
            Error = world.Condition switch
            {
                WorldCondition.Newer => "This version cannot read the world. Its files are kept.",
                WorldCondition.Damaged => "The save is damaged. Its files are kept.",
                _ => null,
            },
            Detail = hint + Describe(world),
        }),
        .. state.More ? [new MenuButton(More, "More worlds") { Detail = "Show the next group of worlds." }] : Array.Empty<MenuControl>(),
    ];

    private static string Describe(WorldEntry world)
    {
        if (world.Condition == WorldCondition.Unknown)
            return "Reading the world…";
        var text = new StringBuilder();
        Line(world.Condition switch
        {
            WorldCondition.ReadOnly => "Recovered save. You can look around, but not save.",
            WorldCondition.Busy => "In use or being recovered. Try again.",
            WorldCondition.Unsaved => "Never saved by hand.",
            _ => "",
        });
        Line(world.Profile);
        Line(world.Seed is { } seed ? $"Seed {seed.ToString(CultureInfo.InvariantCulture)}" : "");
        Line(world.Saved.Length > 0 ? $"Saved {world.Saved}" : "");
        Line(world.Autosaved.Length > 0 ? $"Newer autosave {world.Autosaved}" : "");
        Line(world.Finding);
        return text.ToString();

        void Line(string line)
        {
            if (line.Length > 0)
                text.Append(text.Length > 0 ? "\n" : "").Append(line);
        }
    }

    private static MenuTextField NameField(string name) => new(Name, "Name", name, NameLength)
    {
        Placeholder = "No name", Detail = $"Up to {NameLength} letters, digits, spaces and . , -", Accepts = InName,
    };

    // The rule of the names on disk. A space at the edge is removed when the name is saved.
    private static bool InName(Rune character) => Rune.IsLetterOrDigit(character) && character.IsBmp || character.Value is ' ' or '.' or ',' or '-';

    private static bool InSeed(Rune character) => character.IsAscii && Rune.IsDigit(character);
}
