namespace ClipboardManager;

internal readonly record struct PopupPhysicalPosition(int X, int Y);

/// <summary>
/// Owns throttled drag positions and the authoritative physical position used
/// to correct shell or DWM drift after a drag.
/// </summary>
internal sealed class PopupDragPositionTracker
{
    private long _lastAppliedTick;
    private PopupPhysicalPosition _pendingPosition;
    private bool _hasPendingPosition;
    private PopupPhysicalPosition? _postDragAuthoritativePosition;

    public PopupPhysicalPosition AuthoritativePosition { get; private set; }

    public void Begin(PopupPhysicalPosition authoritativePosition)
    {
        _lastAppliedTick = 0;
        _hasPendingPosition = false;
        _postDragAuthoritativePosition = null;
        AuthoritativePosition = authoritativePosition;
    }

    public bool TryScheduleMove(
        PopupPhysicalPosition position,
        long now,
        long minimumIntervalMilliseconds,
        out PopupPhysicalPosition positionToApply)
    {
        if (now - _lastAppliedTick < minimumIntervalMilliseconds)
        {
            _pendingPosition = position;
            _hasPendingPosition = true;
            positionToApply = default;
            return false;
        }

        _lastAppliedTick = now;
        _hasPendingPosition = false;
        positionToApply = position;
        return true;
    }

    public bool TryTakePending(out PopupPhysicalPosition position)
    {
        if (!_hasPendingPosition)
        {
            position = default;
            return false;
        }

        position = _pendingPosition;
        _hasPendingPosition = false;
        return true;
    }

    public void SetAuthoritative(PopupPhysicalPosition position) =>
        AuthoritativePosition = position;

    public bool HasDrifted(PopupPhysicalPosition actualPosition, int tolerancePixels) =>
        Math.Abs(actualPosition.X - AuthoritativePosition.X) > tolerancePixels
        || Math.Abs(actualPosition.Y - AuthoritativePosition.Y) > tolerancePixels;

    public void RememberPostDragAuthoritative() =>
        _postDragAuthoritativePosition = AuthoritativePosition;

    public void ClearPostDragAuthoritative() =>
        _postDragAuthoritativePosition = null;

    public bool TryTakePostDragAuthoritative(out PopupPhysicalPosition position)
    {
        if (_postDragAuthoritativePosition is not { } authoritativePosition)
        {
            position = default;
            return false;
        }

        position = authoritativePosition;
        _postDragAuthoritativePosition = null;
        return true;
    }
}
