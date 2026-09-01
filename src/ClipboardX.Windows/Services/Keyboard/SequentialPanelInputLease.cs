namespace ClipboardManager.Services;

/// <summary>
/// Coordinates input ownership for sequential panels. Each child pushes one lease;
/// only the top lease owns input, and covered parents are restored in LIFO order.
/// </summary>
internal sealed class SequentialPanelInputStack
{
    private readonly object _gate = new();
    private readonly List<SequentialPanelInputLease> _leases = [];

    internal SequentialPanelInputLease Begin(
        Action<bool> setParentCovered,
        Func<bool>? isParentInputContextCurrent = null)
    {
        ArgumentNullException.ThrowIfNull(setParentCovered);
        var lease = new SequentialPanelInputLease(
            this,
            setParentCovered,
            isParentInputContextCurrent ?? (() => true));
        lock (_gate)
            _leases.Add(lease);

        try
        {
            setParentCovered(true);
            return lease;
        }
        catch
        {
            lease.Dispose();
            throw;
        }
    }

    internal bool IsTop(SequentialPanelInputLease lease)
    {
        lock (_gate)
            return _leases.Count > 0
                && ReferenceEquals(_leases[^1], lease)
                && !lease.IsDisposeRequested;
    }

    internal void Release(SequentialPanelInputLease lease)
    {
        List<Action<bool>>? restoreParents = null;
        lock (_gate)
        {
            if (!_leases.Contains(lease)) return;
            while (_leases.Count > 0 && _leases[^1].IsDisposeRequested)
            {
                restoreParents ??= [];
                restoreParents.Add(_leases[^1].TakeParentCoverageCallback());
                _leases.RemoveAt(_leases.Count - 1);
            }
        }

        if (restoreParents == null) return;
        foreach (var restoreParent in restoreParents)
            restoreParent(false);
    }
}

internal sealed class SequentialPanelInputLease : IDisposable
{
    private readonly SequentialPanelInputStack _owner;
    private readonly Func<bool> _isParentInputContextCurrent;
    private Action<bool>? _setParentCovered;
    private int _disposeRequested;

    internal SequentialPanelInputLease(
        SequentialPanelInputStack owner,
        Action<bool> setParentCovered,
        Func<bool> isParentInputContextCurrent)
    {
        _owner = owner;
        _setParentCovered = setParentCovered;
        _isParentInputContextCurrent = isParentInputContextCurrent;
    }

    internal bool OwnsInput
    {
        get
        {
            if (!_owner.IsTop(this)) return false;
            try { return _isParentInputContextCurrent(); }
            catch { return false; }
        }
    }

    internal bool IsDisposeRequested => Volatile.Read(ref _disposeRequested) != 0;

    internal Action<bool> TakeParentCoverageCallback() =>
        Interlocked.Exchange(ref _setParentCovered, null) ?? (_ => { });

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposeRequested, 1) != 0) return;
        _owner.Release(this);
    }
}
