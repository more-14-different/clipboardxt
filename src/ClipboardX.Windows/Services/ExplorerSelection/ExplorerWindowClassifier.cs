namespace ClipboardManager.Services;

internal static class ExplorerWindowClassifier
{
    internal static bool IsDesktopHost(string? windowClass) =>
        string.Equals(windowClass, "Progman", StringComparison.OrdinalIgnoreCase)
        || string.Equals(windowClass, "WorkerW", StringComparison.OrdinalIgnoreCase);

    internal static bool IsExplorerHost(string? windowClass) =>
        string.Equals(windowClass, "CabinetWClass", StringComparison.OrdinalIgnoreCase)
        || string.Equals(windowClass, "ExploreWClass", StringComparison.OrdinalIgnoreCase)
        || IsDesktopHost(windowClass);
}
