namespace ClipboardManager;

internal sealed class RecentFileDialogTracker
{
    private long _lastSeenTick;

    public void MarkSeen(long now) => _lastSeenTick = now;

    public bool WasSeenWithin(long now, long windowMilliseconds)
    {
        var elapsed = now - _lastSeenTick;
        return elapsed >= 0 && elapsed < windowMilliseconds;
    }
}
