namespace ClipboardManager;

/// <summary>Limits candidate-collection retries independently for each dialog root.</summary>
internal sealed class FileJumpAutoOpenRetryTracker
{
    private const int MaxRetryCount = 2;

    private IntPtr _dialogRoot;
    private int _retryCount;

    public void ObserveRoot(IntPtr dialogRoot)
    {
        if (_dialogRoot == dialogRoot)
            return;

        _dialogRoot = dialogRoot;
        _retryCount = 0;
    }

    public bool TryGetNextDelay(IntPtr dialogRoot, out int delayMilliseconds)
    {
        ObserveRoot(dialogRoot);
        if (_retryCount >= MaxRetryCount)
        {
            delayMilliseconds = 0;
            return false;
        }

        _retryCount++;
        delayMilliseconds = _retryCount == 1 ? 160 : 260;
        return true;
    }

    public void Clear()
    {
        _dialogRoot = IntPtr.Zero;
        _retryCount = 0;
    }
}
