using System.Text.Json;
using System.Text.RegularExpressions;

internal static partial class NativeOrbitCaptureVerifier
{
    private sealed record VolumePresentBridge(int Registration, int Process, ulong Sequence,
        ulong PresentedSequence, ulong DrawFence, ulong PresentFence, long After);

    private static List<VolumePresentBridge> ReadVolumePresentBridges(string root, JsonElement volume,
        JsonElement full, string manifestHash, int process, ulong frequency, bool stopped, out ulong lost)
    {
        lost = 0;
        var result = new List<VolumePresentBridge>();
        // Historical captures cannot gain a bridge retroactively, even if a nearby
        // native fence or timestamp looks plausible.
        const string filename = "full-frame-present-bridges-inventory.json";
        if (!File.Exists(Path.Combine(root, filename))) return result;
        using var document = Parse(Read(root, filename, FileLimit));
        var inventory = document.RootElement;
        Require(Text(inventory, "schema") == "wyu.full-frame-present-bridges.v1" &&
            Text(inventory, "qualification") == "UNQUALIFIED" && Text(inventory, "physicalDisplay") == "UNAVAILABLE" &&
            Text(inventory, "geometryAuthority") == "NONE" && Text(inventory, "scheduling") == "asynchronous-fence-retirement" &&
            Text(inventory, "observationScope") == "successful-native-present-call-bridge" &&
            Integer(inventory, "capacity") == FrameLimit && Integer(inventory, "rendererCapacity") == TimingOwnerLimit &&
            Boolean(inventory, "collectionSealed") && Boolean(inventory, "stopped") == stopped,
            "Unsupported or unsealed Present bridge scope/storage.");
        Require(Digest(inventory, "nativeManifestSha256") == manifestHash &&
            Digest(inventory, "fullFrameInventorySha256") == Hash(Read(root, "full-frame-timing-inventory.json", FileLimit)) &&
            Digest(inventory, "volumeHostInventorySha256") == Hash(Read(root, "volume-frame-hosts-inventory.json", FileLimit)) &&
            Digest(inventory, "clientSha256") == Digest(full, "clientSha256") &&
            Digest(inventory, "rendererSha256") == Digest(full, "rendererSha256") &&
            Digest(volume, "nativeManifestSha256") == manifestHash &&
            Integer(inventory, "processId") == process && Unsigned(inventory, "qpcFrequency") == frequency,
            "Present bridge input, binary, process or clock identity mismatch.");
        var registrations = Integer(inventory, "rendererRegistrations");
        Require(registrations is >= 0 and <= TimingOwnerLimit, "Invalid renderer registration bound.");
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var page in Array(inventory, "pages", 64))
        {
            var name = Text(page, "name");
            Require(VolumeBridgePageName().IsMatch(name) && names.Add(name), "Unsafe or duplicate bridge page.");
            foreach (var line in VolumeLines(ReadBound(root, page, name), page))
            {
                Require(result.Count < FrameLimit, "Too many Present bridges.");
                using var rowDocument = Parse(StrictUtf8.GetBytes(line));
                var row = rowDocument.RootElement;
                Require(Text(row, "schema") == "wyu.full-frame-present-bridge-row.v1", "Unknown Present bridge row.");
                var b = Property(row, "bridge");
                var bridge = new VolumePresentBridge(Integer(b, "rendererRegistration"), Integer(b, "processId"),
                    Unsigned(b, "sourceFrameSequence"), Unsigned(b, "presentedSequence"), Unsigned(b, "drawFence"),
                    Unsigned(b, "presentFence"), Signed(b, "afterQpc"));
                Require(Integer(b, "attachmentId") == 1 && bridge.Registration > 0 && bridge.Registration <= registrations &&
                    bridge.Process == process && bridge.Sequence > 0 && bridge.Sequence == bridge.PresentedSequence &&
                    bridge.DrawFence > 0 && bridge.PresentFence > 0 && bridge.After > 0,
                    "Invalid coherent Present bridge identity.");
                result.Add(bridge);
            }
        }
        Require((ulong)result.Count == Unsigned(inventory, "rows"), "Present bridge denominator mismatch.");
        foreach (var field in new[] { "lost", "missingSnapshots", "lateCallbacks" }) lost = checked(lost + Unsigned(inventory, field));
        _ = Unsigned(inventory, "startupPresents");
        return result;
    }

    [GeneratedRegex("^full-frame-present-bridges-[0-9]{3}\\.jsonl$", RegexOptions.CultureInvariant)]
    private static partial Regex VolumeBridgePageName();
}
