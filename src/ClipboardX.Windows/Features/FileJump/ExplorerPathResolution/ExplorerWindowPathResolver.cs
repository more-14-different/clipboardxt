namespace ClipboardManager;

internal readonly record struct ExplorerPathResolveOptions(
    bool AllowBlockingRefresh,
    bool AllowStaleCache,
    bool AllowUiAutomation,
    bool Fresh)
{
    public static ExplorerPathResolveOptions CachedRead => new(
        AllowBlockingRefresh: true,
        AllowStaleCache: false,
        AllowUiAutomation: true,
        Fresh: false);

    public static ExplorerPathResolveOptions FreshRead => new(
        AllowBlockingRefresh: true,
        AllowStaleCache: false,
        AllowUiAutomation: true,
        Fresh: true);
}

/// <summary>
/// Resolves one Explorer frame to a path by matching a Shell catalog snapshot and,
/// when needed, merging the visible UI Automation path.
/// </summary>
internal sealed class ExplorerWindowPathResolver
{
    private readonly ExplorerShellWindowCatalog _catalog;
    private readonly Func<IntPtr, IntPtr, bool> _isChild;
    private readonly Func<IntPtr, IntPtr> _getParent;
    private readonly Func<IntPtr, IntPtr> _getRoot;
    private readonly Func<IntPtr, bool, string?> _readUiPath;

    public ExplorerWindowPathResolver(
        ExplorerShellWindowCatalog catalog,
        Func<IntPtr, IntPtr, bool>? isChild = null,
        Func<IntPtr, IntPtr>? getParent = null,
        Func<IntPtr, IntPtr>? getRoot = null,
        Func<IntPtr, bool, string?>? readUiPath = null)
    {
        _catalog = catalog;
        _isChild = isChild ?? Win32.IsChild;
        _getParent = getParent ?? Win32.GetParent;
        _getRoot = getRoot ?? (static hwnd => Win32.GetAncestor(hwnd, Win32.GA_ROOT));
        _readUiPath = readUiPath ?? ReadUiPath;
    }

    public string? Resolve(
        IntPtr explorerFrameHwnd,
        ExplorerPathResolveOptions options,
        IReadOnlyList<ExplorerShellWindowEntry>? prebuiltEntries = null)
    {
        if (explorerFrameHwnd == IntPtr.Zero) return null;

        var entries = prebuiltEntries
            ?? (options.Fresh
                ? _catalog.GetFreshEntries()
                : _catalog.GetEntries(
                    options.AllowBlockingRefresh,
                    options.AllowStaleCache,
                    out _));
        var (comPath, matchScore) = FindBestComPath(explorerFrameHwnd, entries);

        string? uiPath = null;
        if (options.AllowUiAutomation && (comPath == null || matchScore < 4))
        {
            try
            {
                uiPath = _readUiPath(explorerFrameHwnd, comPath == null);
            }
            catch
            {
                // A failed UI read leaves the Shell COM result authoritative.
            }
        }

        return ExplorerPathMergePolicy.Merge(comPath, uiPath);
    }

    private (string? Path, int Score) FindBestComPath(
        IntPtr explorerFrameHwnd,
        IReadOnlyList<ExplorerShellWindowEntry> entries)
    {
        var bestScore = int.MinValue;
        string? bestPath = null;
        foreach (var entry in entries)
        {
            var score = GetMatchScore(explorerFrameHwnd, entry.ReportedHwnd);
            if (score < 0 || score < bestScore || string.IsNullOrEmpty(entry.Path))
                continue;

            if (score > bestScore
                || string.IsNullOrEmpty(bestPath)
                || entry.Path.Length > bestPath.Length)
            {
                bestScore = score;
                bestPath = entry.Path;
            }
        }

        return (bestPath, bestScore);
    }

    private int GetMatchScore(IntPtr frame, IntPtr shellReportedHwnd)
    {
        if (frame == IntPtr.Zero || shellReportedHwnd == IntPtr.Zero) return -1;
        if (frame == shellReportedHwnd) return 4;
        if (_isChild(frame, shellReportedHwnd)) return 3;

        for (var window = shellReportedHwnd;
             window != IntPtr.Zero;
             window = _getParent(window))
        {
            if (window == frame) return 2;
        }

        if (_getRoot(shellReportedHwnd) == frame) return 1;
        var frameRoot = _getRoot(frame);
        var shellRoot = _getRoot(shellReportedHwnd);
        if (frameRoot != IntPtr.Zero && frameRoot == shellRoot) return 0;
        return -1;
    }

    private static string? ReadUiPath(IntPtr hwnd, bool relaxed)
    {
        return FileDialogJumpHelper.TryReadCurrentFolder(hwnd, out var path, relaxed)
               && !string.IsNullOrEmpty(path)
            ? path
            : null;
    }
}
