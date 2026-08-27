using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class FileJumpOneShotTimerTests
{
    [Fact]
    public void Schedule_ReplacesPendingTimerAndIgnoresItsLateTick()
    {
        var factory = new FakeTimerFactory();
        var timer = new FileJumpOneShotTimer(factory.Create);
        var callbacks = new List<string>();

        timer.Schedule(TimeSpan.FromMilliseconds(80), () => callbacks.Add("first"));
        var first = factory.Created[0];
        timer.Schedule(TimeSpan.FromMilliseconds(120), () => callbacks.Add("second"));
        var second = factory.Created[1];

        first.Fire();
        second.Fire();
        second.Fire();

        Assert.Equal(1, first.StopCount);
        Assert.Equal(1, second.StopCount);
        Assert.Equal(["second"], callbacks);
    }

    [Fact]
    public void Cancel_StopsPendingTimerAndIgnoresItsLateTick()
    {
        var factory = new FakeTimerFactory();
        var timer = new FileJumpOneShotTimer(factory.Create);
        var callbackCount = 0;

        timer.Schedule(TimeSpan.FromMilliseconds(16), () => callbackCount++);
        var pending = factory.Created[0];
        timer.Cancel();
        pending.Fire();

        Assert.Equal(1, pending.StopCount);
        Assert.Equal(0, callbackCount);
    }

    [Fact]
    public void Schedule_PassesDelayToTimerFactoryAndStartsTimer()
    {
        var factory = new FakeTimerFactory();
        var timer = new FileJumpOneShotTimer(factory.Create);

        timer.Schedule(TimeSpan.FromMilliseconds(450), () => { });

        var pending = Assert.Single(factory.Created);
        Assert.Equal(TimeSpan.FromMilliseconds(450), pending.Delay);
        Assert.Equal(1, pending.StartCount);
    }

    [Fact]
    public async Task Schedule_OldCompletionInterleavingWithReplacementDoesNotDiscardReplacement()
    {
        var factory = new FakeTimerFactory();
        using var completionClaimed = new ManualResetEventSlim();
        using var resumeCompletion = new ManualResetEventSlim();
        var pauseNextCompletion = 0;
        var timer = new FileJumpOneShotTimer(
            factory.Create,
            () =>
            {
                if (Interlocked.Exchange(ref pauseNextCompletion, 0) != 1) return;

                completionClaimed.Set();
                resumeCompletion.Wait();
            });
        var callbacks = new List<string>();
        timer.Schedule(TimeSpan.FromMilliseconds(80), () => callbacks.Add("first"));
        var first = factory.Created[0];
        Volatile.Write(ref pauseNextCompletion, 1);

        var oldCompletion = Task.Run(first.Fire);
        Assert.True(completionClaimed.Wait(TimeSpan.FromSeconds(5)));

        try
        {
            timer.Schedule(TimeSpan.FromMilliseconds(120), () => callbacks.Add("second"));
        }
        finally
        {
            resumeCompletion.Set();
        }

        await oldCompletion.WaitAsync(TimeSpan.FromSeconds(5));
        factory.Created[1].Fire();

        Assert.Equal(["first", "second"], callbacks);
    }

    private sealed class FakeTimerFactory
    {
        public List<FakeTimerHandle> Created { get; } = [];

        public IFileJumpOneShotTimerHandle Create(TimeSpan delay, Action tick)
        {
            var timer = new FakeTimerHandle(delay, tick);
            Created.Add(timer);
            return timer;
        }
    }

    private sealed class FakeTimerHandle(TimeSpan delay, Action tick) : IFileJumpOneShotTimerHandle
    {
        public TimeSpan Delay { get; } = delay;
        public int StartCount { get; private set; }
        public int StopCount { get; private set; }

        public void Start() => StartCount++;

        public void Stop() => StopCount++;

        public void Fire() => tick();
    }
}
