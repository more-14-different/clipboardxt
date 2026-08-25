namespace ClipboardManager;

internal sealed record ExplorerPathPollSnapshot(IntPtr TargetHwnd, string Path);

internal sealed class ExplorerPathPollTracker
{
    public ExplorerPathPollSnapshot? Current { get; private set; }

    public void Start(IntPtr targetHwnd, string? initialPath)
    {
        Current = targetHwnd == IntPtr.Zero
            ? null
            : new ExplorerPathPollSnapshot(targetHwnd, initialPath ?? "");
    }

    public void Stop() => Current = null;

    public bool TryObservePath(string? path)
    {
        if (Current is not { } current) return false;

        var observedPath = path ?? "";
        if (string.Equals(current.Path, observedPath, StringComparison.OrdinalIgnoreCase))
            return false;

        Current = current with { Path = observedPath };
        return true;
    }
}
