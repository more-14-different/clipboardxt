using System.Threading;

namespace ClipboardManager;

/// <summary>
/// Issues changing tokens so asynchronous work can discard
/// results superseded by a newer operation.
/// </summary>
internal sealed class LatestOperationTracker
{
    private int _current;

    public int Current => Volatile.Read(ref _current);

    public int Advance() => Interlocked.Increment(ref _current);

    public bool IsCurrent(int token) => token == Volatile.Read(ref _current);
}
