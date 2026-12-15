using WorldsYetUnseen.Client;

namespace WorldsYetUnseen.Client.Tests
{
    // Compile the actual handler against its small UI/runtime contracts. No device,
    // renderer or engine source is substituted into the shipping client.
    internal static class AudioConsoleGuardTests
    {
        internal static void MeasuredStatesKeepDiskAndLiveSettings()
        {
            string directory = Path.Combine(Path.GetTempPath(), "wyu-audio-console-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                var store = new AlphaSettingsStore(directory);
                var initial = new AlphaSettings(2,175,true,0.8f,0.7f,0.6f,false);
                store.Publish(initial);
                var host = new VolumeExploration { AudioSettings = initial, AudioSettingsStore = store };
                bool profile = false, trace = false;
                var command = host.Command(() => profile || trace);
                string path = Path.Combine(directory,"settings.json");
                foreach (string state in new[] {"profile","trace","A/B"})
                {
                    profile = state != "trace"; trace = state == "trace";
                    byte[] before = File.ReadAllBytes(path);
                    // A publication attempt would fail this deny-delete handle and
                    // return the save-error path, rather than the measurement denial.
                    using (var locked = new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
                    {
                        foreach(string mutation in new[] {"master 25","effects 0","environment 10","mute on"})
                        {
                            string result = command.Execute(mutation);
                            Check(result == "Audio changes unavailable while a profile or trace is active.", state+": mutation was not denied before publication");
                            Check(host.AudioSettings == initial && host.ApplyCount == 0,state+": live settings changed");
                            Check(File.ReadAllBytes(path).AsSpan().SequenceEqual(before),state+": saved settings changed");
                        }
                        Check(command.Execute("status").Contains("Audio test status",StringComparison.Ordinal),"Measured status unavailable");
                        Check(command.Execute("").Contains("Master",StringComparison.Ordinal),"Measured level read unavailable");
                    }
                    Check(Directory.GetFiles(directory).Length==1,"Blocked edit created a backup or temporary file");
                }
                profile=false; trace=false; // The same registered command reads the live gate.
                Check(command.Execute("master 25").StartsWith("Audio settings saved.",StringComparison.Ordinal),"Unmeasured edit refused");
                Check(host.ApplyCount==1 && host.AudioSettings.MasterVolume==0.25f,"Unmeasured edit not applied once");
                Check(store.Load().Value==host.AudioSettings && host.AudioSettings.EffectsVolume==initial.EffectsVolume,
                    "Saved edit changed unrelated settings");
                profile=true;
                Check(command.Execute("mute on").Contains("unavailable",StringComparison.Ordinal) && host.ApplyCount==1,
                    "Live gate did not resume protection");
            }
            finally { Directory.Delete(directory,recursive:true); }
        }
        private static void Check(bool success,string message) { if(!success)throw new InvalidOperationException(message); }
    }
}

namespace WorldsYetUnseen.Client
{
    // Same command surface used by the linked shipping handler; no execution logic.
    internal sealed record ConsoleCommand(string Name,string Usage,string Description,
        Func<string,string> Execute,params string[] Values)
    {
        internal string? Example {get;init;}
        internal string? UsageDetails {get;init;}
        internal Func<string>? CurrentValue {get;init;}
        internal Func<string,IEnumerable<string>>? CompleteValue {get;init;}
    }
    internal sealed partial class VolumeExploration
    {
        internal AlphaSettings AudioSettings {get;set;}
        internal AlphaSettingsStore? AudioSettingsStore {get;set;}
        internal string AudioStatus { get; } = "Audio test status";
        internal int ApplyCount {get;private set;}
        internal void ApplyAudioSettings(AlphaSettings value) { AudioSettings=value;ApplyCount++; }
        internal ConsoleCommand Command(Func<bool> measuring)=>AudioConsoleCommand(measuring);
    }
}
