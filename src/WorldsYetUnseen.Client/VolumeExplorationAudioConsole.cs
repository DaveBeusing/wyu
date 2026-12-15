using System.Globalization;

namespace WorldsYetUnseen.Client;

internal sealed partial class VolumeExploration
{
    private ConsoleCommand AudioConsoleCommand(Func<bool> measuring) => new("audio", "audio [option]", "Audio levels, mute and device status", value => SetAudioOption(value, measuring),
        "status", "master", "effects", "environment", "mute on", "mute off")
    {
        CurrentValue = ReadAudioOptions,
        UsageDetails = "audio status\naudio master <0..100>\naudio effects <0..100>\naudio environment <0..100>\naudio mute <on|off>",
        Example = "audio master 70",
    };

    private string ReadAudioOptions() => FormattableString.Invariant(
        $"Master {AudioSettings.MasterVolume:P0}; Effects {AudioSettings.EffectsVolume:P0}; Environment {AudioSettings.EnvironmentVolume:P0}; Mute {(AudioSettings.Muted ? "on" : "off")}\n{AudioStatus}");

    private string SetAudioOption(string value, Func<bool> measuring)
    {
        if (value is "" or "status") return ReadAudioOptions();
        // Match the existing profile/trace gate before disk publication or live mutation.
        if (measuring()) return "Audio changes unavailable while a profile or trace is active.";
        string[] words = value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length != 2) return "Usage: audio <master|effects|environment> <0..100> / audio mute <on|off>";
        var draft = AudioSettings;
        if (words[0] == "mute" && words[1] is "on" or "off")
            draft = draft with { Muted = words[1] == "on" };
        else if (float.TryParse(words[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float percent) &&
            float.IsFinite(percent) && percent is >= 0 and <= 100)
        {
            draft = words[0] switch
            {
                "master" => draft with { MasterVolume = percent / 100 },
                "effects" => draft with { EffectsVolume = percent / 100 },
                "environment" => draft with { EnvironmentVolume = percent / 100 },
                _ => draft,
            };
            if (words[0] is not ("master" or "effects" or "environment")) return "Unknown audio option.";
        }
        else return "Use a finite volume from 0 to 100, or audio mute on/off.";
        if (AudioSettingsStore is not { } store) return "Audio settings unavailable: no settings directory for this session.";
        try { store.Publish(draft); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        { return "Audio settings could not be saved; previous levels kept."; }
        ApplyAudioSettings(draft);
        return "Audio settings saved.\n" + ReadAudioOptions();
    }
}
