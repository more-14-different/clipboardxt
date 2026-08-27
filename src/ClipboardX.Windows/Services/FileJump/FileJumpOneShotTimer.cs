using System.Threading;
using System.Windows.Threading;

namespace ClipboardManager;

internal interface IFileJumpOneShotTimerHandle
{
    void Start();
    void Stop();
}

internal sealed class FileJumpOneShotTimer
{
    private readonly Func<TimeSpan, Action, IFileJumpOneShotTimerHandle> _timerFactory;
    private readonly Action? _completionClaimed;
    private IFileJumpOneShotTimerHandle? _pending;

    public FileJumpOneShotTimer()
        : this(static (delay, tick) => new DispatcherTimerHandle(delay, tick))
    {
    }

    internal FileJumpOneShotTimer(
        Func<TimeSpan, Action, IFileJumpOneShotTimerHandle> timerFactory)
        : this(timerFactory, null)
    {
    }

    internal FileJumpOneShotTimer(
        Func<TimeSpan, Action, IFileJumpOneShotTimerHandle> timerFactory,
        Action? completionClaimed)
    {
        _timerFactory = timerFactory;
        _completionClaimed = completionClaimed;
    }

    public void Schedule(TimeSpan delay, Action callback)
    {
        Cancel();

        IFileJumpOneShotTimerHandle? timer = null;
        timer = _timerFactory(delay, () => Complete(timer!, callback));
        var replaced = Interlocked.Exchange(ref _pending, timer);
        replaced?.Stop();
        timer.Start();
    }

    public void Cancel()
    {
        var pending = Interlocked.Exchange(ref _pending, null);
        pending?.Stop();
    }

    private void Complete(IFileJumpOneShotTimerHandle timer, Action callback)
    {
        var claimed = Interlocked.CompareExchange(ref _pending, null, timer);
        if (!ReferenceEquals(claimed, timer)) return;

        _completionClaimed?.Invoke();
        timer.Stop();
        callback();
    }

    private sealed class DispatcherTimerHandle : IFileJumpOneShotTimerHandle
    {
        private readonly DispatcherTimer _timer;

        public DispatcherTimerHandle(TimeSpan delay, Action tick)
        {
            _timer = new DispatcherTimer { Interval = delay };
            _timer.Tick += (_, _) => tick();
        }

        public void Start() => _timer.Start();

        public void Stop() => _timer.Stop();
    }
}
