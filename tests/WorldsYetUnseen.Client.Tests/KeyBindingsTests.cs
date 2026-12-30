using System.Text;
using Groundwork.Core;

namespace WorldsYetUnseen.Client.Tests;

internal static class KeyBindingsTests
{
    private const string Settings = "{\"version\":1,\"sizeIndex\":0,\"sensitivity\":100,\"invertVertical\":false,\"keys\":";

    internal static void ChangedKeysSurviveARestart()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"wyu-keys-{Guid.NewGuid():N}");
        try
        {
            var keys = KeyBindings.Standard.With(GameKey.Dig, InputControl.G).With(GameKey.Second, InputControl.RightControl);
            var settings = AlphaSettings.Defaults with { Keys = keys };
            new AlphaSettingsStore(directory).Publish(settings);
            var text = File.ReadAllText(Path.Combine(directory, "settings.json"));
            Check(text.Contains("\"keys\":{\"Second\":\"LeftControl\",\"Dig\":\"G\"}", StringComparison.Ordinal), $"The file holds more than the changed keys: {text}");
            Check(new AlphaSettingsStore(directory).Load() == (settings, null), "Changed keys were lost.");
            new AlphaSettingsStore(directory).Publish(AlphaSettings.Defaults);
            Check(new AlphaSettingsStore(directory).Load() == (AlphaSettings.Defaults, null), "Standard keys were not restored.");
        }
        finally
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }
    }

    internal static void StandardKeysHaveNoConflictsAndStay()
    {
        Check(KeyBindings.Standard.FindConflict() is null, $"Standard keys conflict: {KeyBindings.Standard.FindConflict()}");
        foreach (var key in Enum.GetValues<GameKey>())
            Check(KeyBindings.Refuse(key, KeyBindings.Standard[key]) is null && KeyBindings.Label(key).Length != 0, $"{key} has no usable standard key.");
        (GameKey Key, InputControl Control)[] expected =
        [
            (GameKey.MoveForward, InputControl.W), (GameKey.MoveLeft, InputControl.A), (GameKey.MoveBack, InputControl.S), (GameKey.MoveRight, InputControl.D),
            (GameKey.Dig, InputControl.E), (GameKey.Fill, InputControl.Q), (GameKey.Scan, InputControl.F), (GameKey.Inventory, InputControl.I),
            (GameKey.Waypoints, InputControl.M), (GameKey.Build, InputControl.B), (GameKey.UseDevice, InputControl.U), (GameKey.Flight, InputControl.F6),
            (GameKey.Save, InputControl.F5), (GameKey.SaveAndLeave, InputControl.F10), (GameKey.TestActions, InputControl.F2),
            (GameKey.Diagnostics, InputControl.F1), (GameKey.Console, InputControl.F3), (GameKey.Climb, InputControl.Space),
        ];
        foreach (var (key, control) in expected)
            Check(KeyBindings.Standard[key] == control, $"The standard key of {key} changed.");
        Check(KeyBindings.Pages.Sum(static page => KeyBindings.OnPage(page).Count()) == Enum.GetValues<GameKey>().Length, "An action is on no page.");
    }

    internal static void OldAndDamagedKeysAreHandled()
    {
        Check(Load("{}") == (AlphaSettings.Defaults, null), "Settings without changed keys are not standard.");
        Check(Load("{\"Dig\":\"E\",\"FutureAction\":\"FutureKey\"}") == (AlphaSettings.Defaults, null), "An unknown action rejected the settings.");
        foreach (var damaged in (string[])["null", "[]", "{\"Dig\":1}", "{\"Dig\":\"5\"}", "{\"Dig\":\"g\"}", "{\"Dig\":\"Escape\"}",
            "{\"Dig\":\"G\",\"Dig\":\"H\"}", "{\"Dig\":\"G\",\"Fill\":\"G\"}", "{\"Console\":\"K\"}"])
        {
            var (value, notice) = Load(damaged);
            Check(value == AlphaSettings.Defaults && notice is not null, $"Damaged keys were accepted: {damaged}");
        }

        // Unusable keys do not cost the other settings.
        var (kept, reason) = Load("{\"Dig\":\"G\",\"Fill\":\"G\"},\"masterVolume\":0.5,\"brightness\":150");
        Check(kept == AlphaSettings.Defaults with { MasterVolume = 0.5f, Brightness = 150 } && reason is not null,
            $"Damaged keys changed the other settings: {kept}");
    }

    internal static void ConflictsDependOnThePlace()
    {
        // Placing a block and digging share E, because building replaces digging.
        var standard = KeyBindings.Standard;
        Check(standard[GameKey.Place] == standard[GameKey.Dig], "The shared standard key is gone.");
        var keys = standard.With(GameKey.Dig, InputControl.F);
        Check(keys.FindConflict(GameKey.Dig) == GameKey.Scan && keys.FindConflict(GameKey.Scan) == GameKey.Dig, "Two actions on foot share a key unnoticed.");
        Check(!(AlphaSettings.Defaults with { Keys = keys }).IsValid, "Settings with a conflict are valid.");
        Check(keys.With(GameKey.Scan, InputControl.E).FindConflict() is null, "Two keys cannot be swapped.");
        // Walking goes on while building, so both must stay apart.
        Check(standard.With(GameKey.Cable, InputControl.W).FindConflict(GameKey.Cable) == GameKey.MoveForward, "Walking and building share a key unnoticed.");
        Check(standard.With(GameKey.MoveForward, InputControl.Up).FindConflict(GameKey.MoveForward) == GameKey.PitchUp, "Craft keys share a key unnoticed.");
        Check(keys.With(GameKey.Dig, InputControl.E).OrStandard() is null && standard.With(GameKey.Dig, InputControl.F).WithStandard("World").Equals(standard),
            "Standard keys are not recognized.");
    }

    internal static void NewActionsNeverTakeAChosenKey()
    {
        // As if waypoints were new and the player had already put the inventory on their key.
        var (settings, notice) = Load("{\"Inventory\":\"M\"}");
        Check(notice is null && settings.KeyMap[GameKey.Inventory] == InputControl.M && settings.KeyMap[GameKey.Waypoints] == InputControl.None,
            "A new action took a chosen key or rejected the settings.");
        Check(settings.KeyMap.Write()[nameof(GameKey.Waypoints)] == "None" && Load("{\"Inventory\":\"M\",\"Waypoints\":\"None\"}") == (settings, null),
            "An action without a key does not survive a restart.");
        // Devices once accepted arrow keys. The use key now also closes the recipes, where arrows select.
        (settings, notice) = Load("{\"UseDevice\":\"Up\",\"Dig\":\"G\"}");
        Check(notice is null && settings.KeyMap[GameKey.UseDevice] == InputControl.U && settings.KeyMap[GameKey.Dig] == InputControl.G,
            "An arrow key that a list needs cost the other keys.");
    }

    internal static void ReservedKeysAreRefused()
    {
        foreach (var control in (InputControl[])[InputControl.None, InputControl.Escape, InputControl.Enter, InputControl.NumpadEnter, InputControl.LeftAlt,
            InputControl.LeftSystem, InputControl.PointerPrimary, InputControl.WheelVertical, (InputControl)500])
            Check(Enum.GetValues<GameKey>().All(key => KeyBindings.Refuse(key, control) is not null), $"{control} can be assigned.");
        Check(KeyBindings.Refuse(GameKey.MoveForward, InputControl.Up) is null && KeyBindings.Refuse(GameKey.Drop, InputControl.Up) is not null,
            "Arrow keys are not kept for lists.");
        Check(KeyBindings.Refuse(GameKey.Console, InputControl.K) is not null && KeyBindings.Refuse(GameKey.Console, InputControl.Grave) is null &&
            KeyBindings.Refuse(GameKey.Dig, InputControl.K) is null, "A key for typing can close the console.");
    }

    private static (AlphaSettings Value, string? Notice) Load(string keys)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes($"{Settings}{keys}}}"));
        return AlphaSettingsStore.LoadFrom(stream);
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
