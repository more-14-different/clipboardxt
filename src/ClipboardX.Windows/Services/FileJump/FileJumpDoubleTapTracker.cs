namespace ClipboardManager;

/// <summary>Tracks the dialog and time window used by the second-press direct-jump gesture.</summary>
internal sealed class FileJumpDoubleTapTracker
{
    private long _armedAtTick;

    public IntPtr DialogHwnd { get; private set; }

    public void RememberDialog(IntPtr dialogHwnd) => DialogHwnd = dialogHwnd;

    public void Arm(IntPtr dialogHwnd, long now)
    {
        DialogHwnd = dialogHwnd;
        _armedAtTick = now;
    }

    public bool IsSecondTap(IntPtr dialogHwnd, long now, long windowMilliseconds)
    {
        var elapsed = now - _armedAtTick;
        return dialogHwnd == DialogHwnd
            && _armedAtTick != 0
            && elapsed >= 0
            && elapsed <= windowMilliseconds;
    }

    public void CancelWindow() => _armedAtTick = 0;

    public void Clear()
    {
        _armedAtTick = 0;
        DialogHwnd = IntPtr.Zero;
    }
}
