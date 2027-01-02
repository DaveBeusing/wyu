using System.Text.Json;
using WorldsYetUnseen.Interface;

namespace WorldsYetUnseen.Client;

/// <summary>How the interface looks. Sizes and opacities are percent.</summary>
internal sealed record InterfaceSettings(int Size = InterfaceSettings.MinimumSize, HudMode Hud = HudMode.Contextual, bool HighContrast = false,
    int Opacity = Palette.MinimumOpacity, bool ReducedMotion = false)
{
    internal const int MinimumSize = 100, MaximumSize = 200;
    internal static InterfaceSettings Standard { get; } = new();
    internal bool IsValid => Size is >= MinimumSize and <= MaximumSize && Enum.IsDefined(Hud) && Opacity is >= Palette.MinimumOpacity and <= Palette.MaximumOpacity;

    /// <summary>Null for the standard, so that equal settings stay equal.</summary>
    internal InterfaceSettings? OrStandard() => this == Standard ? null : this;
}

internal readonly record struct AlphaSettings(int SizeIndex, int Sensitivity, bool InvertVertical,
    float MasterVolume = 1, float EffectsVolume = 1, float EnvironmentVolume = 1, bool Muted = false,
    SkyEffects Sky = default, int Brightness = AlphaSettings.StandardBrightness, bool Autosave = true,
    KeyBindings? Keys = null, bool FullScreen = false, bool Sea = true,
    InterfaceSettings? Interface = null, bool SeaWaves = false)
{
    /// <summary>Percent of the authored exposure. The range keeps nights darker than days and highlights readable.</summary>
    internal const int StandardBrightness = 100;
    internal const int MinimumSensitivity = 25, MaximumSensitivity = 300;
    internal const int MinimumBrightness = 50;
    internal const int MaximumBrightness = 200;
    private static readonly (int Width, int Height)[] Sizes = [(960, 540), (1280, 720), (1600, 900)];
    internal static AlphaSettings Defaults => new(0, 100, false);
    /// <summary>The keys in use. <see cref="Keys"/> is null while all of them are standard.</summary>
    internal KeyBindings KeyMap => Keys ?? KeyBindings.Standard;
    /// <summary>The look in use. <see cref="Interface"/> is null while it is standard.</summary>
    internal InterfaceSettings Look => Interface ?? InterfaceSettings.Standard;
    internal static int SizeCount => Sizes.Length;
    internal (int Width, int Height) Size => Sizes[SizeIndex];
    internal WindowLayout Window => new(Size, FullScreen);
    internal bool IsValid => SizeIndex >= 0 && SizeIndex < SizeCount && Sensitivity is >= MinimumSensitivity and <= MaximumSensitivity &&
        ValidVolume(MasterVolume) && ValidVolume(EffectsVolume) && ValidVolume(EnvironmentVolume) && Sky.IsValid &&
        Brightness is >= MinimumBrightness and <= MaximumBrightness && KeyMap.FindConflict() is null &&
        Look.IsValid;
    private static bool ValidVolume(float value) => float.IsFinite(value) && value is >= 0 and <= 1;
}

internal sealed class AlphaSettingsStore(string directory)
{
    // Limits apply to UTF-8 bytes before JSON materialization, including whitespace.
    internal const int MaximumFileBytes = 64 * 1024;
    internal const int MaximumJsonDepth = 16;
    private string PathName => Path.Combine(directory, "settings.json");

    internal (AlphaSettings Value, string? Notice) Load()
    {
        try
        {
            using var stream = File.OpenRead(PathName);
            return LoadFrom(stream);
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            return (AlphaSettings.Defaults, null);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return Unreadable();
        }
    }

    // Also accepts non-seekable/short-reading streams: a Length snapshot cannot bound
    // a file which grows while being read. One extra byte detects the overflow.
    internal static (AlphaSettings Value, string? Notice) LoadFrom(Stream stream)
    {
        try
        {
            var bytes = new byte[MaximumFileBytes + 1];
            int count = 0;
            while (count < bytes.Length)
            {
                int read = stream.Read(bytes.AsSpan(count));
                if (read == 0) break;
                count += read;
            }
            if (count > MaximumFileBytes)
                return (AlphaSettings.Defaults, "Settings exceed 64 KiB; using defaults. Original preserved.");
            // Match stream parsing's UTF-8 BOM support; its bytes still count toward the cap.
            int start = count >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf ? 3 : 0;
            using var document = JsonDocument.Parse(bytes.AsMemory(start, count - start),
                new JsonDocumentOptions { MaxDepth = MaximumJsonDepth });
            var settings = Read(document.RootElement, out var notice);
            return settings is { } valid ?
                (valid, notice) :
                (AlphaSettings.Defaults, "Invalid or incompatible settings; using defaults. Original preserved.");
        }
        // The reader throws the second one for a name that is no text. Then nobody knows what else is wrong.
        catch (Exception error) when (error is JsonException or InvalidOperationException)
        {
            return (AlphaSettings.Defaults, "Invalid settings; using defaults. Original preserved.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return Unreadable();
        }
    }

    private static (AlphaSettings Value, string? Notice) Unreadable() =>
        (AlphaSettings.Defaults, "Settings unreadable; using defaults. Original preserved.");

    internal void Publish(AlphaSettings settings)
    {
        if (!settings.IsValid)
            throw new ArgumentOutOfRangeException(nameof(settings));

        Directory.CreateDirectory(directory);
        var temporary = Path.Combine(directory, $"settings-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, new
                {
                    version = 1,
                    sizeIndex = settings.SizeIndex,
                    fullScreen = settings.FullScreen,
                    sensitivity = settings.Sensitivity,
                    invertVertical = settings.InvertVertical,
                    masterVolume = settings.MasterVolume,
                    effectsVolume = settings.EffectsVolume,
                    environmentVolume = settings.EnvironmentVolume,
                    muted = settings.Muted,
                    nightSky = settings.Sky.NightSky.ToString(),
                    clouds = settings.Sky.Clouds.ToString(),
                    groundFog = settings.Sky.GroundFog,
                    distantHills = settings.Sky.DistantHills,
                    rain = settings.Sky.Rain,
                    propShadows = settings.Sky.PropShadows,
                    sea = settings.Sea,
                    seaWaves = settings.SeaWaves,
                    brightness = settings.Brightness,
                    autosave = settings.Autosave,
                    interfaceSize = settings.Look.Size,
                    hudMode = settings.Look.Hud.ToString(),
                    highContrast = settings.Look.HighContrast,
                    panelOpacity = settings.Look.Opacity,
                    reducedMotion = settings.Look.ReducedMotion,
                    keys = settings.KeyMap.Write()
                });
                stream.Flush(flushToDisk: true);
            }

            if (File.Exists(PathName))
            {
                // Preserve the actual displaced file atomically, rather than copying a
                // preflight snapshot which can be huge or change before publication.
                var rejected = Path.Combine(directory, $"settings-rejected-{Guid.NewGuid():N}.json");
                File.Replace(temporary, PathName, rejected);
                DeleteCompatibleBackup(rejected);
            }
            else
            {
                // A concurrent creator must survive: an unsuccessful save can be retried.
                File.Move(temporary, PathName);
            }
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // Cleanup is optional: preserve the publication result or its original error.
            }
        }
    }

    /// <summary>The text of a value, or null when it is none. Half of a character pair is valid JSON, but no text.</summary>
    internal static string? ReadText(JsonElement value)
    {
        try
        {
            return value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private static void DeleteCompatibleBackup(string path)
    {
        try
        {
            bool compatible;
            using (var stream = File.OpenRead(path))
                compatible = LoadFrom(stream).Notice is null;
            if (compatible) File.Delete(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Publication succeeded. Retain the displaced original on uncertain I/O.
        }
    }

    // One bad value costs only its own setting. Null means that the file as a whole cannot be understood.
    private static AlphaSettings? Read(JsonElement root, out string? notice)
    {
        notice = null;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("version", out var version) ||
            version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var number) || number != 1)
            return null;

        var rejected = false;
        // Files from before a setting existed do not have it, and then it keeps its standard as well.
        var standard = AlphaSettings.Defaults;
        var look = standard.Look;
        var settings = new AlphaSettings(
            Integer("sizeIndex", standard.SizeIndex, 0, AlphaSettings.SizeCount - 1, required: true),
            Integer("sensitivity", standard.Sensitivity, AlphaSettings.MinimumSensitivity, AlphaSettings.MaximumSensitivity, required: true),
            Flag("invertVertical", standard.InvertVertical, required: true),
            Volume("masterVolume", standard.MasterVolume), Volume("effectsVolume", standard.EffectsVolume),
            Volume("environmentVolume", standard.EnvironmentVolume), Flag("muted", standard.Muted),
            new(Name("nightSky", standard.Sky.NightSky), Name("clouds", standard.Sky.Clouds), Flag("groundFog", standard.Sky.GroundFog),
                Flag("distantHills", standard.Sky.DistantHills), Flag("rain", standard.Sky.Rain), Flag("propShadows", standard.Sky.PropShadows)),
            Integer("brightness", standard.Brightness, AlphaSettings.MinimumBrightness, AlphaSettings.MaximumBrightness),
            Flag("autosave", standard.Autosave), FullScreen: Flag("fullScreen", standard.FullScreen), Sea: Flag("sea", standard.Sea),
            Interface: new InterfaceSettings(Integer("interfaceSize", look.Size, InterfaceSettings.MinimumSize, InterfaceSettings.MaximumSize), Name("hudMode", look.Hud),
                Flag("highContrast", look.HighContrast), Integer("panelOpacity", look.Opacity, Palette.MinimumOpacity, Palette.MaximumOpacity),
                Flag("reducedMotion", look.ReducedMotion)).OrStandard(),
            SeaWaves: Flag("seaWaves", standard.SeaWaves));
        var keysRejected = false;
        if (root.TryGetProperty("keys", out var chosen))
        {
            keysRejected = !KeyBindings.TryRead(chosen, out var keys);
            settings = settings with { Keys = keys };
        }
        if (!settings.IsValid)
            return null;
        notice = (rejected, keysRejected) switch
        {
            (true, true) => "Some settings and the keys are invalid and use their standard. Original preserved.",
            (true, false) => "Some settings are invalid and use their standard. Original preserved.",
            (false, true) => "Invalid keys; using standard keys. Original preserved.",
            _ => null,
        };
        return settings;

        bool Found(string name, bool required, out JsonElement value)
        {
            var found = root.TryGetProperty(name, out value);
            rejected |= required && !found;
            return found;
        }

        T Reject<T>(T fallback)
        {
            rejected = true;
            return fallback;
        }

        float Volume(string name, float fallback) => !Found(name, false, out var value) ? fallback :
            value.ValueKind == JsonValueKind.Number && value.TryGetSingle(out var volume) && volume is >= 0 and <= 1 ? volume : Reject(fallback);

        int Integer(string name, int fallback, int minimum, int maximum, bool required = false) => !Found(name, required, out var value) ? fallback :
            value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var integer) && integer >= minimum && integer <= maximum ? integer : Reject(fallback);

        bool Flag(string name, bool fallback, bool required = false) => !Found(name, required, out var value) ? fallback :
            value.ValueKind is JsonValueKind.True or JsonValueKind.False ? value.GetBoolean() : Reject(fallback);

        // Exact names only: the enum parser would also take numbers and combinations.
        T Name<T>(string name, T fallback) where T : struct, Enum
        {
            if (!Found(name, false, out var value)) return fallback;
            var index = Array.IndexOf(Enum.GetNames<T>(), ReadText(value));
            return index >= 0 ? Enum.GetValues<T>()[index] : Reject(fallback);
        }
    }
}
