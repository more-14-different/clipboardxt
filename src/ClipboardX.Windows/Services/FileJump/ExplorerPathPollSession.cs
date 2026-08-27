namespace ClipboardManager;

internal readonly record struct ExplorerPathReadLease(
    long Generation,
    IntPtr TargetHwnd);

internal enum ExplorerPathObservationKind
{
    Rejected,
    Unavailable,
    Baseline,
    Unchanged,
    Changed,
}

internal readonly record struct ExplorerPathObservation(
    ExplorerPathObservationKind Kind,
    string? Path);

/// <summary>
/// Owns the generation, target, single-flight lease and last valid path for one
/// Explorer monitoring session. Threading, timers and path resolution live outside.
/// </summary>
internal sealed class ExplorerPathPollSession
{
    private long _generation;
    private bool _readInFlight;
    private bool _hasObservedPath;
    private string? _currentPath;

    public IntPtr TargetHwnd { get; private set; }
    public string? CurrentPath => _currentPath;

    public void Start(IntPtr targetHwnd)
    {
        Invalidate();
        TargetHwnd = targetHwnd;
    }

    public void Stop() => Invalidate();

    public bool TryBeginRead(out ExplorerPathReadLease lease)
    {
        if (TargetHwnd == IntPtr.Zero || _readInFlight)
        {
            lease = default;
            return false;
        }

        _readInFlight = true;
        lease = new ExplorerPathReadLease(_generation, TargetHwnd);
        return true;
    }

    public ExplorerPathObservation Complete(
        ExplorerPathReadLease lease,
        string? observedPath)
    {
        if (!_readInFlight
            || TargetHwnd == IntPtr.Zero
            || lease.Generation != _generation
            || lease.TargetHwnd != TargetHwnd)
        {
            return new ExplorerPathObservation(
                ExplorerPathObservationKind.Rejected,
                null);
        }

        _readInFlight = false;
        if (string.IsNullOrWhiteSpace(observedPath))
        {
            return new ExplorerPathObservation(
                ExplorerPathObservationKind.Unavailable,
                null);
        }

        if (!_hasObservedPath)
        {
            _hasObservedPath = true;
            _currentPath = observedPath;
            return new ExplorerPathObservation(
                ExplorerPathObservationKind.Baseline,
                observedPath);
        }

        if (string.Equals(
                _currentPath,
                observedPath,
                StringComparison.OrdinalIgnoreCase))
        {
            return new ExplorerPathObservation(
                ExplorerPathObservationKind.Unchanged,
                _currentPath);
        }

        _currentPath = observedPath;
        return new ExplorerPathObservation(
            ExplorerPathObservationKind.Changed,
            observedPath);
    }

    private void Invalidate()
    {
        _generation = unchecked(_generation + 1);
        TargetHwnd = IntPtr.Zero;
        _readInFlight = false;
        _hasObservedPath = false;
        _currentPath = null;
    }
}
