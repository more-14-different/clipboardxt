namespace ClipboardManager;

internal sealed class HotkeyChordCleanupTracker
{
    public bool IsPending { get; private set; }

    public long DeadlineTick { get; private set; }

    public void SetPending(bool pending, long now, long timeoutMilliseconds)
    {
        if (pending)
            Arm(now, timeoutMilliseconds);
        else
            Clear();
    }

    public void Arm(long now, long timeoutMilliseconds)
    {
        IsPending = true;
        DeadlineTick = now + timeoutMilliseconds;
    }

    public void Clear()
    {
        IsPending = false;
        DeadlineTick = 0;
    }

    public bool TryExpire(long now)
    {
        if (!IsPending || DeadlineTick == 0 || now <= DeadlineTick)
            return false;

        Clear();
        return true;
    }
}
