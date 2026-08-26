namespace ClipboardManager.Services;

internal sealed class ExplorerSelectionCaptureCoordinator(
    Func<IReadOnlyList<string>> captureDesktopSelection,
    Func<IntPtr, IReadOnlyList<string>> readExplorerAutomationSelection,
    Func<IntPtr, IReadOnlyList<string>> readClipboardFallback)
{
    internal IReadOnlyList<string> Capture(IntPtr sourceRoot, bool isDesktopHost)
    {
        if (sourceRoot == IntPtr.Zero)
            return Array.Empty<string>();

        if (isDesktopHost)
            return captureDesktopSelection();

        var automationPaths = readExplorerAutomationSelection(sourceRoot);
        return automationPaths.Count > 0
            ? automationPaths
            : readClipboardFallback(sourceRoot);
    }
}
