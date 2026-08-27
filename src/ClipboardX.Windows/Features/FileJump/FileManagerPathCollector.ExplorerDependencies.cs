namespace ClipboardManager;

/// <summary>Composition boundary between general file-manager collection and Explorer resolution.</summary>
internal static partial class FileManagerPathCollector
{
    private static readonly ExplorerShellWindowCatalog s_explorerShellWindowCatalog = new();
    private static readonly ExplorerWindowPathResolver s_explorerWindowPathResolver = new(
        s_explorerShellWindowCatalog);

    internal static string? MergeExplorerComPathWithUiPath(
        string? comPath,
        string? uiPath) =>
        ExplorerPathMergePolicy.Merge(comPath, uiPath);
}
