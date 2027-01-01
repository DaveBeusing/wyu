using System.Text.Json;

namespace WorldsYetUnseen.Client;

internal readonly record struct AlphaSettings(int SizeIndex, int Sensitivity, bool InvertVertical,
    float MasterVolume = 1, float EffectsVolume = 1, float EnvironmentVolume = 1, bool Muted = false,
    SkyEffects Sky = default, int Brightness = AlphaSettings.StandardBrightness, bool Autosave = true,
    KeyBindings? Keys = null, bool FullScreen = false, bool Sea = true, ImageEffects Image = default)
{
    /// <summary>Percent of the authored exposure. The range keeps nights darker than days and highlights readable.</summary>
    internal const int StandardBrightness = 100;
    internal const int MinimumBrightness = 50;
    internal const int MaximumBrightness = 200;
    private static readonly (int Width, int Height)[] Sizes = [(960, 540), (1280, 720), (1600, 900)];
    internal static AlphaSettings Defaults => new(0, 100, false);
    /// <summary>The keys in use. <see cref="Keys"/> is null while all of them are standard.</summary>
    internal KeyBindings KeyMap => Keys ?? KeyBindings.Standard;
    internal static int SizeCount => Sizes.Length;
    internal (int Width, int Height) Size => Sizes[SizeIndex];
    internal WindowLayout Window => new(Size, FullScreen);
    internal bool IsValid => SizeIndex >= 0 && SizeIndex < SizeCount && Sensitivity is >= 25 and <= 300 &&
        ValidVolume(MasterVolume) && ValidVolume(EffectsVolume) && ValidVolume(EnvironmentVolume) && Sky.IsValid &&
        Brightness is >= MinimumBrightness and <= MaximumBrightness && KeyMap.FindConflict() is null;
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
            var settings = Read(document.RootElement, out var keysRejected);
            return settings is { } valid ?
                (valid, keysRejected ? "Invalid keys; using standard keys. Original preserved." : null) :
                (AlphaSettings.Defaults, "Invalid or incompatible settings; using defaults. Original preserved.");
        }
        catch (JsonException)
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
                    ambientShade = settings.Image.AmbientShade,
                    plantLight = settings.Image.PlantLight,
                    plantShadows = settings.Image.PlantShadows,
                    cloudShadows = settings.Image.CloudShadows,
                    caveLight = settings.Image.CaveLight,
                    seaWaves = settings.Image.SeaWaves,
                    groundTextures = settings.Image.Ground,
                    steadyDetail = settings.Image.SteadyDetail,
                    softDetail = settings.Image.SoftDetail,
                    stoneBark = settings.Image.Surfaces,
                    wetGround = settings.Image.WetGround,
                    seabedLight = settings.Image.SeabedLight,
                    cloudDetail = settings.Image.CloudDetail,
                    brightness = settings.Brightness,
                    autosave = settings.Autosave,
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

    private static AlphaSettings? Read(JsonElement root, out bool keysRejected)
    {
        keysRejected = false;
        if (root.ValueKind != JsonValueKind.Object || !ReadInt("version", out var version) || version != 1 ||
            !ReadInt("sizeIndex", out var size) || !ReadInt("sensitivity", out var sensitivity) ||
            !root.TryGetProperty("invertVertical", out var invert) ||
            invert.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            return null;

        if (!ReadVolume("masterVolume", out var master) || !ReadVolume("effectsVolume", out var effects) ||
            !ReadVolume("environmentVolume", out var environment)) return null;
        // Files from before these settings existed keep the window, effects off, and autosave and the sea on.
        if (!ReadFlag("muted", out var muted) || !ReadFlag("groundFog", out var fog) || !ReadFlag("distantHills", out var hills) ||
            !ReadFlag("rain", out var rain) || !ReadFlag("propShadows", out var propShadows) || !ReadFlag("fullScreen", out var fullScreen) ||
            !ReadFlag("autosave", out var autosave, missing: true) || !ReadFlag("sea", out var sea, missing: true) ||
            !ReadFlag("ambientShade", out var shade) || !ReadFlag("plantLight", out var plantLight) || !ReadFlag("plantShadows", out var plantShadows) ||
            !ReadFlag("cloudShadows", out var cloudShadows) || !ReadFlag("caveLight", out var caveLight) || !ReadFlag("seaWaves", out var waves) ||
            !ReadFlag("groundTextures", out var ground) || !ReadFlag("steadyDetail", out var steady) || !ReadFlag("softDetail", out var soft) ||
            !ReadFlag("stoneBark", out var surfaces) ||
            !ReadFlag("wetGround", out var wetGround) ||
            !ReadFlag("seabedLight", out var seabed) || !ReadFlag("cloudDetail", out var cloudDetail) ||
            !ReadName<NightSkyEffect>("nightSky", out var night) || !ReadName<CloudEffect>("clouds", out var clouds)) return null;
        var brightness = AlphaSettings.StandardBrightness;
        if (root.TryGetProperty("brightness", out _) && !ReadInt("brightness", out brightness)) return null;
        KeyBindings? keys = null;
        // Unusable keys must not cost the player the other settings.
        if (root.TryGetProperty("keys", out var chosen)) keysRejected = !KeyBindings.TryRead(chosen, out keys);
        var settings = new AlphaSettings(size, sensitivity, invert.GetBoolean(), master, effects, environment, muted,
            new(night, clouds, fog, hills, rain, propShadows), brightness, autosave, keys, fullScreen, sea,
            new(shade, plantLight, plantShadows, cloudShadows, caveLight, waves, ground, steady, soft, surfaces, wetGround, seabed, cloudDetail));
        return settings.IsValid ? settings : null;

        bool ReadVolume(string name, out float value)
        {
            value = 1;
            return !root.TryGetProperty(name, out var property) ||
                property.ValueKind == JsonValueKind.Number && property.TryGetSingle(out value) &&
                float.IsFinite(value) && value is >= 0 and <= 1;
        }

        bool ReadFlag(string name, out bool value, bool missing = false)
        {
            value = missing;
            if (!root.TryGetProperty(name, out var property)) return true;
            value = property.ValueKind == JsonValueKind.True;
            return property.ValueKind is JsonValueKind.True or JsonValueKind.False;
        }

        // Exact names only: the enum parser would also take numbers and combinations.
        bool ReadName<T>(string name, out T value) where T : struct, Enum
        {
            value = default;
            if (!root.TryGetProperty(name, out var property)) return true;
            if (property.ValueKind != JsonValueKind.String) return false;
            var index = Array.IndexOf(Enum.GetNames<T>(), property.GetString());
            if (index < 0) return false;
            value = Enum.GetValues<T>()[index];
            return true;
        }

        bool ReadInt(string name, out int value)
        {
            value = 0;
            return root.TryGetProperty(name, out var property) && property.ValueKind == JsonValueKind.Number &&
                property.TryGetInt32(out value);
        }
    }
}
