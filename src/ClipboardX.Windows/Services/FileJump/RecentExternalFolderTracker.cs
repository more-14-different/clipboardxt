namespace ClipboardManager;

internal sealed record RecentExternalFolderSnapshot(IntPtr RootHwnd, string Path);

internal sealed class RecentExternalFolderTracker
{
    public RecentExternalFolderSnapshot? Current { get; private set; }

    public bool TryRemember(IntPtr rootHwnd, string? folder)
    {
        var normalized = folder?.Trim();
        if (rootHwnd == IntPtr.Zero || string.IsNullOrEmpty(normalized))
            return false;

        if (Current is { } current
            && current.RootHwnd == rootHwnd
            && string.Equals(current.Path, normalized, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        Current = new RecentExternalFolderSnapshot(rootHwnd, normalized);
        return true;
    }
}
