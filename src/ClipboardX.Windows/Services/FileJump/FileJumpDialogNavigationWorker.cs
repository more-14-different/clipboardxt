namespace ClipboardManager;

internal sealed record FileJumpDialogNavigationRequest(
    IntPtr DialogHwnd,
    string RequestedPath,
    bool AllowInject,
    bool AllowKeyboardFallback,
    string? RememberedFolder,
    IReadOnlyList<string> RecentFolders);

internal sealed record FileJumpDialogNavigationResult(
    bool Navigated,
    string? FolderForSettings,
    List<FileJumpCandidate>? Candidates);

/// <summary>
/// Performs the blocking native dialog navigation and candidate collection.
/// The caller owns the STA thread and UI result coordination.
/// </summary>
internal sealed class FileJumpDialogNavigationWorker
{
    private readonly Func<IntPtr, string, bool, bool, bool> _navigate;
    private readonly Func<IntPtr, string?> _readCurrentFolder;
    private readonly Func<IntPtr, string?, IReadOnlyList<string>, List<FileJumpCandidate>> _collect;

    internal FileJumpDialogNavigationWorker()
        : this(
            FileDialogJumpHelper.TryNavigateToFolder,
            ReadCurrentFolder,
            static (dialogHwnd, memoryFolder, recentFolders) =>
                FileManagerPathCollector.CollectCandidates(
                    dialogHwnd,
                    memoryFolder,
                    recentFolders: recentFolders))
    {
    }

    internal FileJumpDialogNavigationWorker(
        Func<IntPtr, string, bool, bool, bool> navigate,
        Func<IntPtr, string?> readCurrentFolder,
        Func<IntPtr, string?, IReadOnlyList<string>, List<FileJumpCandidate>> collect)
    {
        _navigate = navigate;
        _readCurrentFolder = readCurrentFolder;
        _collect = collect;
    }

    internal FileJumpDialogNavigationResult Execute(FileJumpDialogNavigationRequest request)
    {
        try
        {
            if (!_navigate(
                    request.DialogHwnd,
                    request.RequestedPath,
                    request.AllowInject,
                    request.AllowKeyboardFallback))
                return new FileJumpDialogNavigationResult(false, null, null);
        }
        catch
        {
            return new FileJumpDialogNavigationResult(false, null, null);
        }

        string? folderAfter = null;
        try
        {
            folderAfter = _readCurrentFolder(request.DialogHwnd);
        }
        catch
        {
            // Reading the resulting folder is best effort; collection can use memory.
        }

        var memoryForCollection = !string.IsNullOrEmpty(folderAfter?.Trim())
            ? folderAfter.Trim()
            : request.RememberedFolder;
        var folderForSettings = !string.IsNullOrEmpty(folderAfter)
            ? folderAfter
            : request.RequestedPath;

        try
        {
            var candidates = _collect(
                request.DialogHwnd,
                memoryForCollection,
                request.RecentFolders);
            return new FileJumpDialogNavigationResult(true, folderForSettings, candidates);
        }
        catch
        {
            return new FileJumpDialogNavigationResult(true, folderForSettings, null);
        }
    }

    private static string? ReadCurrentFolder(IntPtr dialogHwnd)
    {
        return FileDialogJumpHelper.TryReadCurrentFolder(dialogHwnd, out var folder)
            && !string.IsNullOrEmpty(folder)
            ? folder
            : null;
    }
}
