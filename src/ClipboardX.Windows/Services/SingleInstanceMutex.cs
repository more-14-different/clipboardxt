namespace ClipboardManager.Services;

/// <summary>
/// Owns the handle for one named-mutex acquisition attempt and releases the
/// mutex only when this attempt created and acquired it.
/// </summary>
internal sealed class SingleInstanceMutex : IDisposable
{
    private Mutex? _mutex;

    private SingleInstanceMutex(Mutex mutex, bool ownsMutex)
    {
        _mutex = mutex;
        OwnsMutex = ownsMutex;
    }

    internal bool OwnsMutex { get; }

    internal static SingleInstanceMutex Acquire(string name)
    {
        var mutex = new Mutex(initiallyOwned: true, name, out var createdNew);
        return new SingleInstanceMutex(mutex, createdNew);
    }

    public void Dispose()
    {
        var mutex = Interlocked.Exchange(ref _mutex, null);
        if (mutex == null) return;

        try
        {
            if (OwnsMutex)
                mutex.ReleaseMutex();
        }
        finally
        {
            mutex.Dispose();
        }
    }
}
