namespace WorldsYetUnseen.Client;

/// <summary>Inactive startup preparation for the existing immutable tree appearance. Main/host routing
/// remains separate and must configure selectors before any static prop or material factory is touched.</summary>
internal static class VolumeTreeMaterialPreview
{
    // Safe before Main's mode-specific catch: malformed or differently scoped arguments never throw
    // and never gain permission to bypass the existing isolated-tree environment rejection.
    internal static bool IsRequested(string[] args)
    {
        if (args is not ["--volume-aurora", .. var options]) return false;
        try { return VolumeAuroraOptions.Parse(options).PreviewTreeCutouts; }
        catch (ArgumentException) { return false; }
    }

    internal static void Configure(string[] args)
    {
        if (args is not ["--volume-aurora", .. var tail])
            throw new ArgumentException("Tree cutout selection requires explicit --volume-aurora scope.", nameof(args));
        var options = VolumeAuroraOptions.Parse(tail); // Reject malformed/duplicate options before side effects.
        if (!options.PreviewTreeCutouts)
            throw new ArgumentException("Tree cutout selection requires --preview-tree-cutouts.", nameof(args));
        Environment.SetEnvironmentVariable("WYU_TREE_CUTOUT_MATERIALS", "1");
        Environment.SetEnvironmentVariable("WYU_TREE_UV_MATERIALS", "1");
        Environment.SetEnvironmentVariable("WYU_PROP_UV_MATERIALS", "1");
        Environment.SetEnvironmentVariable("WYU_ORBIT_PBR", "1");
        Environment.SetEnvironmentVariable("WYU_ORBIT_BOULDER", "1");
        Environment.SetEnvironmentVariable("WYU_STATIC_PROP_ASSETS", "cooked");
        Environment.SetEnvironmentVariable("GROUNDWORK_TWILIGHT_PREVIEW", "1");
    }
}
