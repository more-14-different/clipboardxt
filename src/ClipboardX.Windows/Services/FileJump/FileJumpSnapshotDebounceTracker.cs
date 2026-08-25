namespace ClipboardManager;

internal sealed class FileJumpSnapshotDebounceTracker
{
    private IntPtr _lastDialog;
    private long _lastAcceptedAt;

    public bool TryAccept(IntPtr dialog, long now, long debounceMilliseconds)
    {
        if (dialog == _lastDialog && now - _lastAcceptedAt < debounceMilliseconds)
            return false;

        _lastDialog = dialog;
        _lastAcceptedAt = now;
        return true;
    }
}
