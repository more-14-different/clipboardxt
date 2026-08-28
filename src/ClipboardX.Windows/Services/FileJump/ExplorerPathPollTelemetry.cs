namespace ClipboardManager;

internal readonly record struct ExplorerPathPollTelemetrySnapshot(
    IntPtr TargetHwnd,
    int ReadCount,
    int BaselineSignals,
    int TimerSignals,
    int NavigationHintSignals,
    int CoalescedSignals,
    int TimerReads,
    int NavigationHintReads,
    int NavigationHintChangedObservations,
    int BaselineObservations,
    int UnchangedObservations,
    int UnavailableObservations,
    int ChangedObservations,
    long P50Milliseconds,
    long P90Milliseconds,
    long P99Milliseconds,
    long MaxMilliseconds);

/// <summary>
/// Accumulates a bounded batch of Explorer path-read evidence. All calls are made
/// on the coordinator's UI thread; the class performs no logging or platform IO.
/// </summary>
internal sealed class ExplorerPathPollTelemetry
{
    private readonly int _batchSize;
    private readonly List<long> _elapsedMilliseconds;
    private IntPtr _targetHwnd;
    private int _baselineSignals;
    private int _timerSignals;
    private int _navigationHintSignals;
    private int _coalescedSignals;
    private int _timerReads;
    private int _navigationHintReads;
    private int _navigationHintChangedObservations;
    private int _baselineObservations;
    private int _unchangedObservations;
    private int _unavailableObservations;
    private int _changedObservations;

    internal ExplorerPathPollTelemetry(int batchSize = 30)
    {
        if (batchSize <= 0) throw new ArgumentOutOfRangeException(nameof(batchSize));
        _batchSize = batchSize;
        _elapsedMilliseconds = new List<long>(batchSize);
    }

    internal void Start(IntPtr targetHwnd)
    {
        _targetHwnd = targetHwnd;
        ResetBatch();
    }

    internal void RecordSignal(ExplorerPathReadTrigger trigger, bool coalesced)
    {
        if (_targetHwnd == IntPtr.Zero) return;
        switch (trigger)
        {
            case ExplorerPathReadTrigger.Baseline:
                _baselineSignals++;
                break;
            case ExplorerPathReadTrigger.Timer:
                _timerSignals++;
                break;
            case ExplorerPathReadTrigger.NavigationHint:
                _navigationHintSignals++;
                break;
        }

        if (coalesced) _coalescedSignals++;
    }

    internal ExplorerPathPollTelemetrySnapshot? RecordObservation(
        IntPtr targetHwnd,
        ExplorerPathReadTrigger trigger,
        ExplorerPathObservationKind kind,
        long elapsedMilliseconds)
    {
        if (_targetHwnd == IntPtr.Zero
            || targetHwnd != _targetHwnd
            || kind == ExplorerPathObservationKind.Rejected)
        {
            return null;
        }

        _elapsedMilliseconds.Add(Math.Max(0, elapsedMilliseconds));
        if (trigger == ExplorerPathReadTrigger.Timer)
            _timerReads++;
        else if (trigger == ExplorerPathReadTrigger.NavigationHint)
        {
            _navigationHintReads++;
            if (kind == ExplorerPathObservationKind.Changed)
                _navigationHintChangedObservations++;
        }
        switch (kind)
        {
            case ExplorerPathObservationKind.Baseline:
                _baselineObservations++;
                break;
            case ExplorerPathObservationKind.Unchanged:
                _unchangedObservations++;
                break;
            case ExplorerPathObservationKind.Unavailable:
                _unavailableObservations++;
                break;
            case ExplorerPathObservationKind.Changed:
                _changedObservations++;
                break;
        }

        return _elapsedMilliseconds.Count >= _batchSize
            ? CreateSnapshotAndReset()
            : null;
    }

    internal ExplorerPathPollTelemetrySnapshot? Stop()
    {
        if (_targetHwnd == IntPtr.Zero) return null;
        ExplorerPathPollTelemetrySnapshot? snapshot = HasBatchData()
            ? CreateSnapshotAndReset()
            : null;
        _targetHwnd = IntPtr.Zero;
        return snapshot;
    }

    private bool HasBatchData() =>
        _elapsedMilliseconds.Count > 0
        || _baselineSignals > 0
        || _timerSignals > 0
        || _navigationHintSignals > 0;

    private ExplorerPathPollTelemetrySnapshot CreateSnapshotAndReset()
    {
        var sorted = _elapsedMilliseconds.Order().ToArray();
        var snapshot = new ExplorerPathPollTelemetrySnapshot(
            _targetHwnd,
            sorted.Length,
            _baselineSignals,
            _timerSignals,
            _navigationHintSignals,
            _coalescedSignals,
            _timerReads,
            _navigationHintReads,
            _navigationHintChangedObservations,
            _baselineObservations,
            _unchangedObservations,
            _unavailableObservations,
            _changedObservations,
            Percentile(sorted, 0.50),
            Percentile(sorted, 0.90),
            Percentile(sorted, 0.99),
            sorted.Length == 0 ? 0 : sorted[^1]);
        ResetBatch();
        return snapshot;
    }

    private static long Percentile(long[] sorted, double percentile)
    {
        if (sorted.Length == 0) return 0;
        var index = Math.Clamp(
            (int)Math.Ceiling(percentile * sorted.Length) - 1,
            0,
            sorted.Length - 1);
        return sorted[index];
    }

    private void ResetBatch()
    {
        _elapsedMilliseconds.Clear();
        _baselineSignals = 0;
        _timerSignals = 0;
        _navigationHintSignals = 0;
        _coalescedSignals = 0;
        _timerReads = 0;
        _navigationHintReads = 0;
        _navigationHintChangedObservations = 0;
        _baselineObservations = 0;
        _unchangedObservations = 0;
        _unavailableObservations = 0;
        _changedObservations = 0;
    }
}
