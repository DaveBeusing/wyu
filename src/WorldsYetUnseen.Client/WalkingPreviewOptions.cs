namespace WorldsYetUnseen.Client;

// One isolated interactive Reference-world launch, never a generic root override.
internal sealed class WalkingPreviewOptions
{
    private WalkingPreviewOptions(string root) { Root = root; }
    internal string Root { get; }
    internal string SettingsDirectory => Path.Combine(Root, "settings");
    internal string SaveRoot => Path.Combine(Root, "worlds", "v2");
    internal VolumeAuroraOptions Aurora { get; } = new(FreeTestWorld: true, PreviewCertifiedWalking: true);
    internal const string Title = "Worlds Yet Unseen — Walking Preview (Unqualified)";

    internal static WalkingPreviewOptions Parse(string[] args)
    {
        if (args is not ["--walking-preview", var directory] || string.IsNullOrWhiteSpace(directory) ||
            directory.StartsWith("--", StringComparison.Ordinal) || !Path.IsPathFullyQualified(directory) ||
            directory.StartsWith(@"\\?\", StringComparison.Ordinal) || directory.StartsWith(@"\\.\", StringComparison.Ordinal))
            throw Usage();
        var root = Path.GetFullPath(directory);
        var relative = root[(Path.GetPathRoot(root)?.Length ?? 0)..];
        foreach (var component in relative.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries))
            if (component.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) throw Usage();
        return new(root);
    }

    internal void RequireHostMode(VolumeAuroraOptions? aurora, string? settingsDirectory, string? saveRoot,
        bool freeTestWorld, bool incompatibleMode)
    {
        if (aurora != Aurora || !freeTestWorld || incompatibleMode ||
            !string.Equals(settingsDirectory, SettingsDirectory, StringComparison.Ordinal) ||
            !string.Equals(saveRoot, SaveRoot, StringComparison.Ordinal))
            throw new InvalidOperationException("Walking preview requires its isolated settings/world roots and only the certified Reference world selector.");
    }

    private static ArgumentException Usage() => new("Usage: --walking-preview <absolute-preview-root> [--preview-spatial-audio]; do not combine preview modes.");
}
