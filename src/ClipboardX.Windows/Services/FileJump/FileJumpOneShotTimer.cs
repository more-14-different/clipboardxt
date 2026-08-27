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
    private IFileJumpOneShotTimerHandle? _pending;

    public FileJumpOneShotTimer()
        : this(static (delay, tick) => new DispatcherTimerHandle(delay, tick))
    {
    }

    internal FileJumpOneShotTimer(
        Func<TimeSpan, Action, IFileJumpOneShotTimerHandle> timerFactory)
    {
        _timerFactory = timerFactory;
    }

    public void Schedule(TimeSpan delay, Action callback)
    {
        Cancel();

        IFileJumpOneShotTimerHandle? timer = null;
        timer = _timerFactory(delay, () => Complete(timer!, callback));
        _pending = timer;
        timer.Start();
    }

    public void Cancel()
    {
        var pending = _pending;
        _pending = null;
        pending?.Stop();
    }

    private void Complete(IFileJumpOneShotTimerHandle timer, Action callback)
    {
        if (!ReferenceEquals(_pending, timer)) return;

        _pending = null;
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
