using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class FileJumpRepeatingTimerTests
{
    [Fact]
    public void Start_PassesIntervalAndKeepsDispatchingCurrentTimer()
    {
        var factory = new FakeTimerFactory();
        var timer = new FileJumpRepeatingTimer(factory.Create);
        var callbackCount = 0;

        timer.Start(TimeSpan.FromMilliseconds(600), () => callbackCount++);
        var active = Assert.Single(factory.Created);
        active.Fire();
        active.Fire();

        Assert.Equal(TimeSpan.FromMilliseconds(600), active.Interval);
        Assert.Equal(1, active.StartCount);
        Assert.Equal(2, callbackCount);
    }

    [Fact]
    public void Start_ReplacesActiveTimerAndIgnoresItsLateTick()
    {
        var factory = new FakeTimerFactory();
        var timer = new FileJumpRepeatingTimer(factory.Create);
        var callbacks = new List<string>();

        timer.Start(TimeSpan.FromMilliseconds(600), () => callbacks.Add("first"));
        var first = factory.Created[0];
        timer.Start(TimeSpan.FromMilliseconds(900), () => callbacks.Add("second"));
        var second = factory.Created[1];

        first.Fire();
        second.Fire();

        Assert.Equal(1, first.StopCount);
        Assert.Equal(["second"], callbacks);
    }

    [Fact]
    public void Stop_StopsActiveTimerAndIgnoresItsLateTick()
    {
        var factory = new FakeTimerFactory();
        var timer = new FileJumpRepeatingTimer(factory.Create);
        var callbackCount = 0;
        timer.Start(TimeSpan.FromMilliseconds(600), () => callbackCount++);
        var active = factory.Created[0];

        timer.Stop();
        timer.Stop();
        active.Fire();

        Assert.Equal(1, active.StopCount);
        Assert.Equal(0, callbackCount);
    }

    private sealed class FakeTimerFactory
    {
        public List<FakeTimerHandle> Created { get; } = [];

        public IFileJumpRepeatingTimerHandle Create(TimeSpan interval, Action tick)
        {
            var timer = new FakeTimerHandle(interval, tick);
            Created.Add(timer);
            return timer;
        }
    }

    private sealed class FakeTimerHandle(TimeSpan interval, Action tick)
        : IFileJumpRepeatingTimerHandle
    {
        public TimeSpan Interval { get; } = interval;
        public int StartCount { get; private set; }
        public int StopCount { get; private set; }

        public void Start() => StartCount++;

        public void Stop() => StopCount++;

        public void Fire() => tick();
    }
}
