namespace ClipboardManager;

/// <summary>
/// Tracks an application-owned clipboard write and the sequence/time marker
/// used to suppress its delayed WM_CLIPBOARDUPDATE echo.
/// </summary>
internal sealed class ClipboardWriteEchoTracker
{
    private int _writeActive;
    private uint _lastSequence;
    private long _lastWriteTick;

    public bool IsWriteActive => Volatile.Read(ref _writeActive) != 0;

    public bool HasRecordedWrite => _lastSequence != 0;

    public void BeginWrite() => Volatile.Write(ref _writeActive, 1);

    public void EndWrite() => Volatile.Write(ref _writeActive, 0);

    public void RestoreWriteState(bool active) =>
        Volatile.Write(ref _writeActive, active ? 1 : 0);

    public void MarkWriteCompleted(uint clipboardSequence, long now)
    {
        _lastSequence = clipboardSequence;
        _lastWriteTick = now;
    }

    public bool IsRecentEcho(
        uint clipboardSequence,
        long now,
        long echoWindowMilliseconds,
        out long ageMilliseconds)
    {
        ageMilliseconds = now - _lastWriteTick;
        return _lastSequence != 0
            && clipboardSequence == _lastSequence
            && ageMilliseconds >= 0
            && ageMilliseconds <= echoWindowMilliseconds;
    }
}
