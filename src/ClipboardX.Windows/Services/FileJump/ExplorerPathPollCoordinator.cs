namespace ClipboardManager;

internal enum ExplorerPathReadTrigger
{
    Baseline,
    Timer,
    NavigationHint,
}

/// <summary>
/// Coordinates the timer, one background read, generation validation and changed-path
/// notification. All methods except the resolver delegate execute on the UI thread.
/// </summary>
internal sealed class ExplorerPathPollCoordinator : IDisposable
{
    internal static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(600);

    private readonly IFileJumpRepeatingTimer _timer;
    private readonly IExplorerPathReadWorker _worker;
    private readonly Func<IntPtr, bool> _canMonitor;
    private readonly Func<IntPtr, string?> _readFreshPath;
    private readonly Action<Action> _dispatch;
    private readonly Action<IntPtr, string> _pathChanged;
    private readonly ExplorerPathPollSession _session = new();
    private bool _workerBusy;
    private bool _readRequestedWhileBusy;
    private bool _disposed;

    internal ExplorerPathPollCoordinator(
        IFileJumpRepeatingTimer timer,
        IExplorerPathReadWorker worker,
        Func<IntPtr, bool> canMonitor,
        Func<IntPtr, string?> readFreshPath,
        Action<Action> dispatch,
        Action<IntPtr, string> pathChanged)
    {
        _timer = timer;
        _worker = worker;
        _canMonitor = canMonitor;
        _readFreshPath = readFreshPath;
        _dispatch = dispatch;
        _pathChanged = pathChanged;
    }

    public void Start(IntPtr explorerHwnd)
    {
        if (_disposed) return;

        if (_session.TargetHwnd != IntPtr.Zero)
            _timer.Stop();
        _session.Start(explorerHwnd);
        _readRequestedWhileBusy = false;

        if (explorerHwnd == IntPtr.Zero || !_canMonitor(explorerHwnd))
        {
            _session.Stop();
            return;
        }

        _timer.Start(Interval, () => RequestRead(ExplorerPathReadTrigger.Timer));
        RequestRead(ExplorerPathReadTrigger.Baseline);
    }

    public void Stop()
    {
        if (_session.TargetHwnd != IntPtr.Zero)
            _timer.Stop();
        _session.Stop();
        _readRequestedWhileBusy = false;
    }

    public void RequestRead(ExplorerPathReadTrigger trigger)
    {
        _ = trigger;
        if (_disposed) return;

        var target = _session.TargetHwnd;
        if (target == IntPtr.Zero) return;
        if (!_canMonitor(target))
        {
            Stop();
            return;
        }

        if (_workerBusy)
        {
            _readRequestedWhileBusy = true;
            return;
        }

        if (!_session.TryBeginRead(out var lease)) return;
        _workerBusy = true;
        if (_worker.Schedule(() => ReadAndPost(lease))) return;

        _workerBusy = false;
        _session.Complete(lease, null);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Stop();
        _worker.Dispose();
    }

    private void ReadAndPost(ExplorerPathReadLease lease)
    {
        string? path = null;
        try
        {
            path = _readFreshPath(lease.TargetHwnd);
        }
        catch
        {
            // An unavailable observation is retried by a later timer/event signal.
        }

        try
        {
            _dispatch(() => CompleteRead(lease, path));
        }
        catch
        {
            // Dispatcher shutdown makes the coordinator irrelevant; disposal invalidates it.
        }
    }

    private void CompleteRead(ExplorerPathReadLease lease, string? path)
    {
        _workerBusy = false;
        if (_disposed) return;

        var currentTarget = _session.TargetHwnd;
        if (currentTarget == IntPtr.Zero)
        {
            _readRequestedWhileBusy = false;
            return;
        }

        if (!_canMonitor(currentTarget))
        {
            Stop();
            return;
        }

        var observation = _session.Complete(lease, path);
        if (observation.Kind == ExplorerPathObservationKind.Changed
            && observation.Path is { } changedPath)
        {
            _pathChanged(lease.TargetHwnd, changedPath);
        }

        if (!_readRequestedWhileBusy) return;
        _readRequestedWhileBusy = false;
        RequestRead(ExplorerPathReadTrigger.Timer);
    }
}
