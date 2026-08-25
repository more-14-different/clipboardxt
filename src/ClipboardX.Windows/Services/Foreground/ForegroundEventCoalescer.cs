namespace ClipboardManager;

internal readonly record struct ForegroundDispatch(
    int Sequence,
    IntPtr PreviousHwnd,
    IntPtr CurrentHwnd);

internal readonly record struct ForegroundDispatchStats(
    int NativeBurst,
    int SupersededDispatches);

/// <summary>
/// Coalesces native foreground-event bursts so only the newest queued UI
/// dispatch performs the expensive window and file-dialog work.
/// </summary>
internal sealed class ForegroundEventCoalescer
{
    private readonly object _foregroundGate = new();
    private IntPtr _lastForegroundHwnd;
    private int _sequence;
    private int _nativeBurst;
    private int _supersededDispatches;

    public void Initialize(IntPtr foregroundHwnd)
    {
        lock (_foregroundGate)
            _lastForegroundHwnd = foregroundHwnd;
    }

    public ForegroundDispatch Begin(IntPtr foregroundHwnd)
    {
        Interlocked.Increment(ref _nativeBurst);
        lock (_foregroundGate)
        {
            var previousHwnd = _lastForegroundHwnd;
            _lastForegroundHwnd = foregroundHwnd;
            var sequence = Interlocked.Increment(ref _sequence);
            return new ForegroundDispatch(sequence, previousHwnd, foregroundHwnd);
        }
    }

    public bool TryComplete(
        ForegroundDispatch dispatch,
        out ForegroundDispatchStats stats)
    {
        if (dispatch.Sequence != Volatile.Read(ref _sequence))
        {
            Interlocked.Increment(ref _supersededDispatches);
            stats = default;
            return false;
        }

        stats = new ForegroundDispatchStats(
            Interlocked.Exchange(ref _nativeBurst, 0),
            Interlocked.Exchange(ref _supersededDispatches, 0));
        return true;
    }
}
