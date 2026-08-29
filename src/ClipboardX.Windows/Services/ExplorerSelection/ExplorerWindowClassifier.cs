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

    /// <summary>
    /// Everything 1.4 uses EVERYTHING. Named instances and Everything 1.5 alpha
    /// append an instance suffix, for example EVERYTHING_(1.5a).
    /// </summary>
    internal static bool IsEverythingHost(string? windowClass) =>
        !string.IsNullOrWhiteSpace(windowClass)
        && windowClass.StartsWith("EVERYTHING", StringComparison.OrdinalIgnoreCase)
        && !windowClass.StartsWith("EVERYTHING_TASKBAR_NOTIFICATION", StringComparison.OrdinalIgnoreCase);

    internal static bool IsFileSelectionHost(string? windowClass) =>
        IsExplorerHost(windowClass) || IsEverythingHost(windowClass);
}
