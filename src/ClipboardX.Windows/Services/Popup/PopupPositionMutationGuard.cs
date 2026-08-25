namespace ClipboardManager;

/// <summary>
/// Coordinates internal HWND moves with temporary DPI move allowance and the
/// presentation lock used while the popup is being shown.
/// </summary>
internal sealed class PopupPositionMutationGuard
{
    private int _dpiMoveAllowance;

    public bool IsInternalMove { get; private set; }

    public bool IsPresentationLocked { get; private set; }

    public int RemainingDpiMoveAllowance => _dpiMoveAllowance;

    public void SetInternalMove(bool active) => IsInternalMove = active;

    public void SetPresentationLock(bool locked) => IsPresentationLocked = locked;

    public void AllowDpiMoves(int count) => _dpiMoveAllowance = Math.Max(0, count);

    public bool TryConsumeDpiMoveAllowance()
    {
        if (_dpiMoveAllowance <= 0 || IsInternalMove)
            return false;

        _dpiMoveAllowance--;
        return true;
    }

    public bool ShouldBlockExternalMove(
        bool isResizing,
        bool isDragging,
        bool popupVisible) =>
        !IsInternalMove
        && !isResizing
        && (isDragging || popupVisible || IsPresentationLocked);
}
