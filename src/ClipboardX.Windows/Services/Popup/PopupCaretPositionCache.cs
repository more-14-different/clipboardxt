namespace ClipboardManager;

internal readonly record struct PopupCaretPosition(
    int X,
    int Y,
    long AgeMilliseconds);

/// <summary>Stores the latest successful physical caret position for one target window.</summary>
internal sealed class PopupCaretPositionCache
{
    private IntPtr _targetHwnd;
    private int _x;
    private int _y;
    private long _updatedAtTick;

    public void Store(IntPtr targetHwnd, int x, int y, long now)
    {
        _targetHwnd = targetHwnd;
        _x = x;
        _y = y;
        _updatedAtTick = now;
    }

    public bool TryGet(
        IntPtr targetHwnd,
        long now,
        long maxAgeMilliseconds,
        out PopupCaretPosition position)
    {
        var age = now - _updatedAtTick;
        if (_targetHwnd == IntPtr.Zero
            || targetHwnd != _targetHwnd
            || age > maxAgeMilliseconds)
        {
            position = default;
            return false;
        }

        position = new PopupCaretPosition(_x, _y, age);
        return true;
    }
}
