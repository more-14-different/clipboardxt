namespace ClipboardManager.Services;

internal sealed class DesktopSelectionCaptureStrategy(
    Func<ExplorerSelectionReadResult> readNativeSelection,
    Func<IReadOnlyList<string>> readLegacySelection,
    Func<IReadOnlyList<string>> readClipboardFallback)
{
    internal IReadOnlyList<string> Capture()
    {
        var nativeResult = readNativeSelection();
        if (nativeResult.IsAvailable)
            return nativeResult.Paths;

        var legacyPaths = readLegacySelection();
        return legacyPaths.Count > 0
            ? legacyPaths
            : readClipboardFallback();
    }
}
