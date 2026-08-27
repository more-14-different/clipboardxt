using System.Collections.Concurrent;
using System.Threading;

namespace ClipboardManager;

internal interface IExplorerPathReadWorker : IDisposable
{
    bool Schedule(Action work);
}

/// <summary>
/// Executes Explorer Shell/UIA reads serially on one lazily-created STA thread.
/// Session validity and result dispatch remain the coordinator's responsibility.
/// </summary>
internal sealed class ExplorerPathReadWorker : IExplorerPathReadWorker
{
    private readonly object _gate = new();
    private readonly BlockingCollection<Action> _queue = new(
        new ConcurrentQueue<Action>(),
        boundedCapacity: 1);
    private readonly string _threadName;
    private Thread? _thread;
    private bool _disposed;

    public ExplorerPathReadWorker(string threadName = "ClipboardX-ExplorerPath-Read")
    {
        _threadName = threadName;
    }

    public bool Schedule(Action work)
    {
        ArgumentNullException.ThrowIfNull(work);

        lock (_gate)
        {
            if (_disposed) return false;
            EnsureThreadStarted();
            return _queue.TryAdd(work);
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _queue.CompleteAdding();
        }
    }

    private void EnsureThreadStarted()
    {
        if (_thread != null) return;

        _thread = new Thread(Run)
        {
            IsBackground = true,
            Name = _threadName,
            Priority = ThreadPriority.BelowNormal,
        };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
    }

    private void Run()
    {
        foreach (var work in _queue.GetConsumingEnumerable())
        {
            lock (_gate)
            {
                if (_disposed) break;
            }

            try
            {
                work();
            }
            catch
            {
                // One failed platform read must not terminate the persistent worker.
            }
        }
    }
}
