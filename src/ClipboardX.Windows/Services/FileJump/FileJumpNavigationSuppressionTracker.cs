namespace ClipboardManager;

/// <summary>
/// Tracks the short suppression window after programmatic navigation so
/// foreground callbacks do not immediately navigate the same dialog again.
/// </summary>
internal sealed class FileJumpNavigationSuppressionTracker
{
    private IntPtr _dialogRoot;
    private string _path = "";
    private long _expiresAtTick;

    public void Mark(IntPtr dialogRoot, string? path, long now, long durationMilliseconds)
    {
        _dialogRoot = dialogRoot;
        _path = FileJumpPathComparer.Normalize(path);
        _expiresAtTick = now + durationMilliseconds;
    }

    public bool IsSuppressed(IntPtr dialogRoot, string? path, long now)
    {
        if (_dialogRoot == IntPtr.Zero)
            return false;

        if (_expiresAtTick != 0 && now > _expiresAtTick)
        {
            Clear();
            return false;
        }

        if (dialogRoot == IntPtr.Zero || dialogRoot != _dialogRoot)
            return false;

        var normalizedPath = FileJumpPathComparer.Normalize(path);
        return string.IsNullOrEmpty(normalizedPath)
            || string.IsNullOrEmpty(_path)
            || string.Equals(normalizedPath, _path, StringComparison.OrdinalIgnoreCase);
    }

    public void Clear()
    {
        _dialogRoot = IntPtr.Zero;
        _path = "";
        _expiresAtTick = 0;
    }
}
