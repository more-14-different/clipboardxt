namespace ClipboardManager;

/// <summary>
/// Tracks the Alt-key gestures used to open and close popup menus without
/// coupling the low-level keyboard hook to WPF popup state.
/// </summary>
internal sealed class MenuAltGestureTracker
{
    private bool _combinationDetected;

    public bool IsAwaitingOpenRelease { get; private set; }

    public bool IsCloseReleaseArmed { get; private set; }

    public bool IsSwallowedAltLatched { get; private set; }

    public void LatchSwallowedAlt() => IsSwallowedAltLatched = true;

    public void ReleaseSwallowedAlt() => IsSwallowedAltLatched = false;

    public void BeginOpenGesture()
    {
        IsSwallowedAltLatched = true;
        IsAwaitingOpenRelease = true;
        _combinationDetected = false;
    }

    public void MarkOpenGestureCombination()
    {
        if (IsAwaitingOpenRelease)
            _combinationDetected = true;
    }

    public void ArmCloseGesture()
    {
        IsCloseReleaseArmed = true;
        _combinationDetected = false;
    }

    public void MarkCloseGestureCombination()
    {
        if (IsCloseReleaseArmed)
            _combinationDetected = true;
    }

    public bool CompleteOpenGesture()
    {
        var shouldOpen = IsAwaitingOpenRelease && !_combinationDetected;
        IsAwaitingOpenRelease = false;
        _combinationDetected = false;
        return shouldOpen;
    }

    public bool CompleteCloseGesture()
    {
        var shouldClose = IsCloseReleaseArmed && !_combinationDetected;
        IsCloseReleaseArmed = false;
        IsAwaitingOpenRelease = false;
        _combinationDetected = false;
        return shouldClose;
    }

    public void CancelOpenGesture()
    {
        IsAwaitingOpenRelease = false;
        _combinationDetected = false;
    }

    public void CancelCloseGesture() => IsCloseReleaseArmed = false;

    public void Reset()
    {
        IsAwaitingOpenRelease = false;
        IsCloseReleaseArmed = false;
        IsSwallowedAltLatched = false;
        _combinationDetected = false;
    }
}
