using System.Globalization;

namespace WorldsYetUnseen.Interface;

/// <summary>Every setting except the keys. Volumes, sizes and opacities are percent.</summary>
public sealed record SettingsValues
{
    /// <summary>Place in <see cref="SettingsState.Windows"/>.</summary>
    public int Window { get; init; }
    public int Brightness { get; init; } = 100;
    public int Size { get; init; } = 100;
    public HudMode Hud { get; init; }
    public bool HighContrast { get; init; }
    public int Opacity { get; init; } = Palette.MinimumOpacity;
    public bool ReducedMotion { get; init; }
    public int Master { get; init; } = 100;
    public int Effects { get; init; } = 100;
    public int Environment { get; init; } = 100;
    public bool Muted { get; init; }
    public int Sensitivity { get; init; } = 100;
    public bool InvertVertical { get; init; }
    public bool Autosave { get; init; } = true;
    /// <summary>Place in <see cref="SettingsState.NightSkies"/>.</summary>
    public int NightSky { get; init; }
    /// <summary>Place in <see cref="SettingsState.CloudKinds"/>. Rain needs the last one.</summary>
    public int Clouds { get; init; }
    public bool GroundFog { get; init; }
    public bool DistantHills { get; init; }
    public bool PropShadows { get; init; }
    public bool Rain { get; init; }
    public bool Sea { get; init; } = true;
    public bool SeaWaves { get; init; }
}

/// <param name="Saved">What is in use and in the settings file.</param>
/// <param name="Draft">What the player has chosen on the page.</param>
public sealed record SettingsState(SettingsValues Saved, SettingsValues Draft)
{
    public string Tab { get; init; } = SettingsPages.Display;
    /// <summary>The window sizes that fit this display, then full screen when it is available.</summary>
    public ValueList<string> Windows { get; init; } = [];
    public ValueList<string> NightSkies { get; init; } = ["Off", "Stars", "Stars and aurora"];
    public ValueList<string> CloudKinds { get; init; } = ["Off", "Low", "High", "Layers"];
    /// <summary>Why the brightness does nothing here, or null.</summary>
    public string? BrightnessFixed { get; init; }
    public bool StandardKeys { get; init; } = true;
    /// <summary>True when the keys differ from the saved ones.</summary>
    public bool KeysEdited { get; init; }
    /// <summary>Two actions that share a key, in the words of the host, or null. Such keys cannot be saved.</summary>
    public string? KeyConflict { get; init; }
    public string Notice { get; init; } = "";
    /// <summary>What the sky of the running world shows now, or nothing.</summary>
    public string SkyNow { get; init; } = "";

    public bool Edited => KeysEdited || !Draft.Equals(Saved);
}

/// <summary>The settings in groups. A choice changes the draft. Apply or Cancel decides, and the host does both.</summary>
public static class SettingsPages
{
    public const string Display = "display", Interface = "interface", Sound = "sound", Controls = "controls", World = "world";
    public const string Apply = "apply", Undo = "undo", Standard = "standard", Keys = "keys";
    private const string Later = "Takes effect when you next open a world.";
    private const string SkyLater = "Takes effect when you next open a Far Horizon or Summit Sea world.";
    private const string Now = "Takes effect at once.";

    public static MenuPage SettingsPage(SettingsState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return new("settings", "Settings")
        {
            Tabs = [new(Display, "DISPLAY"), new(Interface, "INTERFACE"), new(Sound, "SOUND"), new(Controls, "CONTROLS"), new(World, "WORLD")],
            ActiveTab = state.Tab,
            Items = Items(state),
            Actions =
            [
                new(Apply, "Apply") { Unavailable = state.KeyConflict ?? (state.Edited ? null : "Nothing has changed.") },
                new(Undo, "Undo changes") { Unavailable = state.Edited ? null : "Nothing has changed." },
                new(Standard, "Standard settings") { Detail = "Sets every group and all keys. Apply saves them." },
            ],
            Notice = state.Notice,
            Back = state.Edited ? "Cancel" : "Back",
        };
    }

    private static ValueList<MenuControl> Items(SettingsState state)
    {
        var draft = state.Draft;
        var skyLater = state.SkyNow.Length > 0 ? $"{SkyLater}\nNow: {state.SkyNow}" : SkyLater;
        return state.Tab switch
        {
            Interface =>
            [
                Percent(nameof(draft.Size), "Size", draft.Size, 100, 200, 25, $"Makes all text and icons larger. A small window limits it.\n{Now}"),
                new MenuChoice(nameof(draft.Hud), "HUD", ["When needed", "Always", "Warnings only"], (int)draft.Hud) { Detail = $"{Explain(draft.Hud)}\n{Now}" },
                Switch(nameof(draft.HighContrast), "High contrast", draft.HighContrast, $"Solid panels behind every text.\n{Now}"),
                Percent(nameof(draft.Opacity), "Panel opacity", draft.Opacity, Palette.MinimumOpacity, Palette.MaximumOpacity, 2, $"How much of the world shines through the panels.\n{Now}") with
                {
                    Unavailable = draft.HighContrast ? "High contrast keeps the panels solid." : null,
                },
                Switch(nameof(draft.ReducedMotion), "Reduced motion", draft.ReducedMotion, $"Panels appear and leave without a transition.\n{Now}"),
            ],
            Sound =>
            [
                Volume(nameof(draft.Master), "Everything", draft.Master),
                Volume(nameof(draft.Effects), "Effects", draft.Effects),
                Volume(nameof(draft.Environment), "Environment", draft.Environment),
                Switch(nameof(draft.Muted), "Mute", draft.Muted, "Turns off all sound and keeps the volumes."),
            ],
            Controls =>
            [
                new MenuButton(Keys, "Keys")
                {
                    Value = state.StandardKeys ? "Standard" : "Changed", Error = state.KeyConflict, Detail = "See and change the key of every action.",
                },
                Percent(nameof(draft.Sensitivity), "Mouse speed", draft.Sensitivity, 25, 300, 25, "How fast the view follows the mouse."),
                Switch(nameof(draft.InvertVertical), "Invert the mouse", draft.InvertVertical, "Moving the mouse forward looks down."),
            ],
            World =>
            [
                Switch(nameof(draft.Autosave), "Autosave", draft.Autosave, "Saves the world from time to time, apart from your own save."),
                Choice(nameof(draft.NightSky), "Night sky", state.NightSkies, draft.NightSky, skyLater),
                Choice(nameof(draft.Clouds), "Clouds", state.CloudKinds, draft.Clouds, skyLater),
                Switch(nameof(draft.Rain), "Rain", draft.Rain,
                    draft.Rain && draft.Clouds != state.CloudKinds.Count - 1 ? $"Falls only with the clouds \"{state.CloudKinds[^1]}\".\n{skyLater}" : skyLater),
                Switch(nameof(draft.GroundFog), "Ground fog", draft.GroundFog, skyLater),
                Switch(nameof(draft.DistantHills), "Distant hills", draft.DistantHills, skyLater),
                Switch(nameof(draft.PropShadows), "Tree and rock shadows", draft.PropShadows, skyLater),
                Switch(nameof(draft.Sea), "Sea", draft.Sea, $"The sea of Summit Sea worlds.\n{Now}"),
                Switch(nameof(draft.SeaWaves), "Sea waves", draft.SeaWaves,
                    $"{(draft.Sea ? "Waves with height, foam, spray and light on the seabed. Costs more." : "Shows only with the sea.")}\n{Now}"),
            ],
            _ =>
            [
                Choice(nameof(draft.Window), "Window", state.Windows, draft.Window, "Sizes that do not fit this display are left out."),
                Percent(nameof(draft.Brightness), "Brightness", draft.Brightness, 50, 200, 10, Later) with { Unavailable = state.BrightnessFixed },
            ],
        };

        static MenuSlider Percent(string id, string label, int value, int minimum, int maximum, int step, string detail) => new(id, label, value, minimum, maximum, step)
        {
            Text = string.Create(CultureInfo.InvariantCulture, $"{value} %"), Detail = detail,
        };
        static MenuSlider Volume(string id, string label, int value) => Percent(id, label, value, 0, 100, 10, "");
        static MenuSwitch Switch(string id, string label, bool on, string detail) => new(id, label, on) { Detail = detail };
        static MenuChoice Choice(string id, string label, ValueList<string> options, int index, string detail) => new(id, label, options, index) { Detail = detail };
    }

    private static string Explain(HudMode mode) => mode switch
    {
        HudMode.Always => "All instruments stay visible.",
        HudMode.Essential => "Only the reticle, warnings and lost health.",
        _ => "Instruments appear while they matter.",
    };

    /// <summary>The draft after a change on the page. Requests for anything else leave it as it is.</summary>
    public static SettingsValues Change(SettingsValues draft, MenuRequest request)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(request);
        if (request.Kind != MenuRequestKind.Change)
            return draft;
        var (value, on) = (request.Value, request.Value != 0);
        return request.Id switch
        {
            nameof(draft.Window) => draft with { Window = value },
            nameof(draft.Brightness) => draft with { Brightness = value },
            nameof(draft.Size) => draft with { Size = value },
            nameof(draft.Hud) => draft with { Hud = (HudMode)value },
            nameof(draft.HighContrast) => draft with { HighContrast = on },
            nameof(draft.Opacity) => draft with { Opacity = value },
            nameof(draft.ReducedMotion) => draft with { ReducedMotion = on },
            nameof(draft.Master) => draft with { Master = value },
            nameof(draft.Effects) => draft with { Effects = value },
            nameof(draft.Environment) => draft with { Environment = value },
            nameof(draft.Muted) => draft with { Muted = on },
            nameof(draft.Sensitivity) => draft with { Sensitivity = value },
            nameof(draft.InvertVertical) => draft with { InvertVertical = on },
            nameof(draft.Autosave) => draft with { Autosave = on },
            nameof(draft.NightSky) => draft with { NightSky = value },
            nameof(draft.Clouds) => draft with { Clouds = value },
            nameof(draft.GroundFog) => draft with { GroundFog = on },
            nameof(draft.DistantHills) => draft with { DistantHills = on },
            nameof(draft.PropShadows) => draft with { PropShadows = on },
            nameof(draft.Rain) => draft with { Rain = on },
            nameof(draft.Sea) => draft with { Sea = on },
            nameof(draft.SeaWaves) => draft with { SeaWaves = on },
            _ => draft,
        };
    }
}
