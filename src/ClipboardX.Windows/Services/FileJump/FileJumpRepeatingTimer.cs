using System.Windows.Threading;

namespace ClipboardManager;

internal interface IFileJumpRepeatingTimer
{
    void Start(TimeSpan interval, Action callback);
    void Stop();
}

internal interface IFileJumpRepeatingTimerHandle
{
    void Start();
    void Stop();
}

internal sealed class FileJumpRepeatingTimer : IFileJumpRepeatingTimer
{
    private readonly Func<TimeSpan, Action, IFileJumpRepeatingTimerHandle> _timerFactory;
    private IFileJumpRepeatingTimerHandle? _active;

    public FileJumpRepeatingTimer()
        : this(static (interval, tick) => new DispatcherTimerHandle(interval, tick))
    {
    }

    internal FileJumpRepeatingTimer(
        Func<TimeSpan, Action, IFileJumpRepeatingTimerHandle> timerFactory)
    {
        _timerFactory = timerFactory;
    }

    public void Start(TimeSpan interval, Action callback)
    {
        Stop();

        IFileJumpRepeatingTimerHandle? timer = null;
        timer = _timerFactory(interval, () => Dispatch(timer!, callback));
        _active = timer;
        timer.Start();
    }

    public void Stop()
    {
        var active = _active;
        _active = null;
        active?.Stop();
    }

    private void Dispatch(IFileJumpRepeatingTimerHandle timer, Action callback)
    {
        if (!ReferenceEquals(_active, timer)) return;
        callback();
    }

    private sealed class DispatcherTimerHandle : IFileJumpRepeatingTimerHandle
    {
        private readonly DispatcherTimer _timer;

        public DispatcherTimerHandle(TimeSpan interval, Action tick)
        {
            _timer = new DispatcherTimer { Interval = interval };
            _timer.Tick += (_, _) => tick();
        }

        public void Start() => _timer.Start();

        public void Stop() => _timer.Stop();
    }
}
