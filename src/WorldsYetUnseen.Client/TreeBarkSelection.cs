namespace WorldsYetUnseen.Client;

// Startup-only fixed embedded material choice. Only the selected atlas is loaded.
internal static class TreeBarkSelection
{
    internal static readonly bool Brown = Environment.GetEnvironmentVariable("WYU_TREE_BARK_BROWN") == "1";
}
