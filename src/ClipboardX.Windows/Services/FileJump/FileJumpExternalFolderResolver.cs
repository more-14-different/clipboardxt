using System.IO;

namespace ClipboardManager;

/// <summary>
/// Resolves the preferred folder from the window that preceded a file dialog.
/// Callers execute this potentially blocking policy on a background STA thread.
/// </summary>
internal sealed class FileJumpExternalFolderResolver
{
    private readonly Func<IntPtr, bool> _isWindow;
    private readonly Func<IntPtr, bool> _isFileDialog;
    private readonly Func<IntPtr, bool, string?> _readFolder;
    private readonly Func<string, bool> _directoryExists;

    public FileJumpExternalFolderResolver()
        : this(
            Win32.IsWindow,
            FileDialogJumpHelper.IsLikelyFileDialog,
            static (hwnd, fresh) => FileManagerPathCollector.TryGetFolderForWindow(hwnd, fresh),
            Directory.Exists)
    {
    }

    internal FileJumpExternalFolderResolver(
        Func<IntPtr, bool> isWindow,
        Func<IntPtr, bool> isFileDialog,
        Func<IntPtr, bool, string?> readFolder,
        Func<string, bool> directoryExists)
    {
        _isWindow = isWindow;
        _isFileDialog = isFileDialog;
        _readFolder = readFolder;
        _directoryExists = directoryExists;
    }

    public string Resolve(
        IntPtr previousHwnd,
        IntPtr popupHwnd,
        string? recentFolder)
    {
        if (previousHwnd == IntPtr.Zero
            || previousHwnd == popupHwnd
            || !_isWindow(previousHwnd)
            || _isFileDialog(previousHwnd))
        {
            return "";
        }

        string? cachedPath;
        try
        {
            cachedPath = _readFolder(previousHwnd, false);
        }
        catch
        {
            return "";
        }

        if (string.IsNullOrWhiteSpace(cachedPath)) return "";

        try
        {
            var freshPath = _readFolder(previousHwnd, true);
            if (!string.IsNullOrWhiteSpace(freshPath))
            {
                var normalized = freshPath.Trim();
                if (_directoryExists(normalized)) return normalized;
            }
        }
        catch
        {
            // Preserve the last confirmed snapshot when a fresh platform read fails.
        }

        return recentFolder?.Trim() ?? "";
    }
}
