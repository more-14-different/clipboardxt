using System.Diagnostics;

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
    private readonly Action<ExplorerPathPollTelemetrySnapshot>? _telemetryReported;
    private readonly ExplorerPathPollSession _session = new();
    private readonly ExplorerPathPollTelemetry _telemetry = new();
    private bool _workerBusy;
    private bool _readRequestedWhileBusy;
    private ExplorerPathReadTrigger _pendingTrigger;
    private bool _disposed;

    internal ExplorerPathPollCoordinator(
        IFileJumpRepeatingTimer timer,
        IExplorerPathReadWorker worker,
        Func<IntPtr, bool> canMonitor,
        Func<IntPtr, string?> readFreshPath,
        Action<Action> dispatch,
        Action<IntPtr, string> pathChanged,
        Action<ExplorerPathPollTelemetrySnapshot>? telemetryReported = null)
    {
        _timer = timer;
        _worker = worker;
        _canMonitor = canMonitor;
        _readFreshPath = readFreshPath;
        _dispatch = dispatch;
        _pathChanged = pathChanged;
        _telemetryReported = telemetryReported;
    }

    public void Start(IntPtr explorerHwnd)
    {
        if (_disposed) return;

        if (_session.TargetHwnd != IntPtr.Zero)
        {
            _timer.Stop();
            Report(_telemetry.Stop());
        }
        _session.Start(explorerHwnd);
        _readRequestedWhileBusy = false;

        if (explorerHwnd == IntPtr.Zero || !_canMonitor(explorerHwnd))
        {
            _session.Stop();
            return;
        }

        _telemetry.Start(explorerHwnd);
        _timer.Start(Interval, () => RequestRead(ExplorerPathReadTrigger.Timer));
        RequestRead(ExplorerPathReadTrigger.Baseline);
    }

    public void Stop()
    {
        if (_session.TargetHwnd != IntPtr.Zero)
            _timer.Stop();
        _session.Stop();
        _readRequestedWhileBusy = false;
        Report(_telemetry.Stop());
    }

    public void RequestRead(ExplorerPathReadTrigger trigger)
        => RequestReadCore(trigger, recordSignal: true);

    private void RequestReadCore(
        ExplorerPathReadTrigger trigger,
        bool recordSignal)
    {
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
            if (recordSignal)
                _telemetry.RecordSignal(trigger, coalesced: true);
            _pendingTrigger = _readRequestedWhileBusy
                ? MergePendingTrigger(_pendingTrigger, trigger)
                : trigger;
            _readRequestedWhileBusy = true;
            return;
        }

        if (!_session.TryBeginRead(out var lease)) return;
        if (recordSignal)
            _telemetry.RecordSignal(trigger, coalesced: false);
        _workerBusy = true;
        if (_worker.Schedule(() => ReadAndPost(lease, trigger))) return;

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

    private void ReadAndPost(
        ExplorerPathReadLease lease,
        ExplorerPathReadTrigger trigger)
    {
        var stopwatch = Stopwatch.StartNew();
        string? path = null;
        try
        {
            path = _readFreshPath(lease.TargetHwnd);
        }
        catch
        {
            // An unavailable observation is retried by a later timer/event signal.
        }
        stopwatch.Stop();

        try
        {
            var elapsedMilliseconds = stopwatch.ElapsedMilliseconds;
            _dispatch(() => CompleteRead(lease, trigger, path, elapsedMilliseconds));
        }
        catch
        {
            // Dispatcher shutdown makes the coordinator irrelevant; disposal invalidates it.
        }
    }

    private void CompleteRead(
        ExplorerPathReadLease lease,
        ExplorerPathReadTrigger trigger,
        string? path,
        long elapsedMilliseconds)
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
        Report(_telemetry.RecordObservation(
            lease.TargetHwnd,
            trigger,
            observation.Kind,
            elapsedMilliseconds));
        if (observation.Kind == ExplorerPathObservationKind.Changed
            && observation.Path is { } changedPath)
        {
            _pathChanged(lease.TargetHwnd, changedPath);
        }

        if (!_readRequestedWhileBusy) return;
        _readRequestedWhileBusy = false;
        var pendingTrigger = _pendingTrigger;
        _pendingTrigger = ExplorerPathReadTrigger.Timer;
        RequestReadCore(pendingTrigger, recordSignal: false);
    }

    private void Report(ExplorerPathPollTelemetrySnapshot? snapshot)
    {
        if (snapshot is not { } value || _telemetryReported == null) return;
        try { _telemetryReported(value); }
        catch { }
    }

    private static ExplorerPathReadTrigger MergePendingTrigger(
        ExplorerPathReadTrigger current,
        ExplorerPathReadTrigger incoming)
    {
        if (current == ExplorerPathReadTrigger.Baseline
            || incoming == ExplorerPathReadTrigger.Baseline)
        {
            return ExplorerPathReadTrigger.Baseline;
        }

        return current == ExplorerPathReadTrigger.NavigationHint
               || incoming == ExplorerPathReadTrigger.NavigationHint
            ? ExplorerPathReadTrigger.NavigationHint
            : ExplorerPathReadTrigger.Timer;
    }
}
