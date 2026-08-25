namespace ClipboardManager;

internal sealed class PopupToggleDebounceGate
{
    private long _lastAcceptedAt;

    public bool TryAccept(long now, long debounceMilliseconds)
    {
        if (now - _lastAcceptedAt < debounceMilliseconds)
            return false;

        _lastAcceptedAt = now;
        return true;
    }
}
