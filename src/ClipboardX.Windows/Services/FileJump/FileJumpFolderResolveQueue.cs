namespace ClipboardManager;

internal readonly record struct FileJumpFolderResolveRequest(
    IntPtr DialogPreviousHwnd,
    IntPtr ExternalPreviousHwnd,
    IntPtr ExternalCurrentHwnd);

internal sealed class FileJumpFolderResolveQueue
{
    private readonly object _gate = new();
    private IntPtr _pendingDialogPrevious;
    private IntPtr _pendingExternalPrevious;
    private IntPtr _pendingExternalCurrent;
    private bool _workerRunning;
    private bool _stopping;

    public bool IsStopping
    {
        get
        {
            lock (_gate)
                return _stopping;
        }
    }

    public bool EnqueueDialog(IntPtr previousHwnd)
    {
        lock (_gate)
        {
            if (_stopping) return false;
            _pendingDialogPrevious = previousHwnd;
            return ClaimWorkerStart();
        }
    }

    public bool EnqueueExternal(IntPtr previousHwnd, IntPtr currentHwnd)
    {
        lock (_gate)
        {
            if (_stopping) return false;
            _pendingExternalPrevious = previousHwnd;
            _pendingExternalCurrent = currentHwnd;
            return ClaimWorkerStart();
        }
    }

    public bool TryTake(out FileJumpFolderResolveRequest request)
    {
        lock (_gate)
        {
            if (_stopping)
            {
                _workerRunning = false;
                request = default;
                return false;
            }

            request = new FileJumpFolderResolveRequest(
                _pendingDialogPrevious,
                _pendingExternalPrevious,
                _pendingExternalCurrent);
            _pendingDialogPrevious = IntPtr.Zero;
            _pendingExternalPrevious = IntPtr.Zero;
            _pendingExternalCurrent = IntPtr.Zero;

            if (request == default)
            {
                _workerRunning = false;
                return false;
            }

            return true;
        }
    }

    public void Stop()
    {
        lock (_gate)
        {
            _stopping = true;
            _pendingDialogPrevious = IntPtr.Zero;
            _pendingExternalPrevious = IntPtr.Zero;
            _pendingExternalCurrent = IntPtr.Zero;
        }
    }

    private bool ClaimWorkerStart()
    {
        if (_workerRunning) return false;
        _workerRunning = true;
        return true;
    }
}
