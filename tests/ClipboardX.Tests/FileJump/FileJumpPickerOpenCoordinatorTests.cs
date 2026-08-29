using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class FileJumpPickerOpenCoordinatorTests
{
    [Fact]
    public void TrySchedule_DelayedRequestIsReplacedByNewRequest()
    {
        var timerFactory = new FakeTimerFactory();
        var ui = new Queue<Action>();
        var coordinator = CreateCoordinator(timerFactory, ui);
        var opened = new List<string>();

        Assert.True(coordinator.TrySchedule(
            TimeSpan.FromMilliseconds(80),
            _ =>
            {
                opened.Add("first");
                return true;
            },
            out _));
        var first = Assert.Single(timerFactory.Created);

        Assert.True(coordinator.TrySchedule(
            TimeSpan.FromMilliseconds(120),
            _ =>
            {
                opened.Add("second");
                return true;
            },
            out _));
        var second = timerFactory.Created[1];

        first.Fire();
        second.Fire();
        Drain(ui);

        Assert.Equal(1, first.StopCount);
        Assert.Equal(["second"], opened);
    }

    [Fact]
    public void TrySchedule_ZeroDelayPostsWithoutStartingTimer()
    {
        var timerFactory = new FakeTimerFactory();
        var ui = new Queue<Action>();
        var coordinator = CreateCoordinator(timerFactory, ui);
        var openCount = 0;

        Assert.True(coordinator.TrySchedule(
            TimeSpan.Zero,
            _ =>
            {
                openCount++;
                return true;
            },
            out _));

        Assert.Empty(timerFactory.Created);
        Assert.Single(ui);

        Drain(ui);

        Assert.Equal(1, openCount);
    }

    [Fact]
    public void IsPending_CoversDelayedOpeningAndActiveUntilClosed()
    {
        var timerFactory = new FakeTimerFactory();
        var ui = new Queue<Action>();
        var coordinator = CreateCoordinator(timerFactory, ui);

        Assert.True(coordinator.TrySchedule(
            TimeSpan.FromMilliseconds(80),
            ticket =>
            {
                Assert.True(coordinator.IsPending);
                Assert.True(coordinator.IsOpening);
                return true;
            },
            out var ticket));

        Assert.True(coordinator.IsPending);
        timerFactory.Created[0].Fire();
        Drain(ui);
        Assert.True(coordinator.IsPending);
        Assert.True(coordinator.IsActive);

        coordinator.Close(ticket);

        Assert.False(coordinator.IsPending);
    }

    [Fact]
    public void TrySchedule_WhileOpeningOrActiveReturnsFalse()
    {
        var timerFactory = new FakeTimerFactory();
        var ui = new Queue<Action>();
        var coordinator = CreateCoordinator(timerFactory, ui);
        var rejectedWhileOpening = false;

        Assert.True(coordinator.TrySchedule(
            TimeSpan.Zero,
            _ =>
            {
                Assert.True(coordinator.IsOpening);
                rejectedWhileOpening = !coordinator.TrySchedule(
                    TimeSpan.Zero,
                    _ => false,
                    out _);
                return true;
            },
            out _));

        Drain(ui);

        Assert.True(rejectedWhileOpening);
        Assert.True(coordinator.IsActive);
        Assert.False(coordinator.TrySchedule(TimeSpan.Zero, _ => false, out _));
    }

    [Fact]
    public void TryOpen_ReturningFalseRestoresIdle()
    {
        var timerFactory = new FakeTimerFactory();
        var ui = new Queue<Action>();
        var coordinator = CreateCoordinator(timerFactory, ui);
        Assert.True(coordinator.TrySchedule(TimeSpan.Zero, _ => false, out _));

        Drain(ui);

        Assert.False(coordinator.IsOpening);
        Assert.False(coordinator.IsActive);
        Assert.True(coordinator.TrySchedule(TimeSpan.Zero, _ => true, out _));
    }

    [Fact]
    public void TryOpen_ThrowingRestoresIdleAndRethrowsToUiAdapter()
    {
        var timerFactory = new FakeTimerFactory();
        var ui = new Queue<Action>();
        var coordinator = CreateCoordinator(timerFactory, ui);
        Assert.True(coordinator.TrySchedule(
            TimeSpan.Zero,
            _ => throw new InvalidOperationException("open failed"),
            out _));

        var exception = Record.Exception(ui.Dequeue());

        Assert.Equal("open failed", Assert.IsType<InvalidOperationException>(exception).Message);
        Assert.False(coordinator.IsOpening);
        Assert.False(coordinator.IsActive);
        Assert.True(coordinator.TrySchedule(TimeSpan.Zero, _ => true, out _));
    }

    [Fact]
    public void TrySchedule_PostUiThrowRestoresIdleAndInvalidatesPostedCallback()
    {
        var timerFactory = new FakeTimerFactory();
        var ui = new Queue<Action>();
        Action? failedPost = null;
        var throwOnPost = true;
        var coordinator = new FileJumpPickerOpenCoordinator(
            new FileJumpOneShotTimer(timerFactory.Create),
            action =>
            {
                if (throwOnPost)
                {
                    failedPost = action;
                    throw new InvalidOperationException("post failed");
                }

                ui.Enqueue(action);
            });
        var openCount = 0;

        var exception = Record.Exception(() => coordinator.TrySchedule(
            TimeSpan.Zero,
            _ =>
            {
                openCount++;
                return true;
            },
            out _));

        Assert.Equal("post failed", Assert.IsType<InvalidOperationException>(exception).Message);
        Assert.NotNull(failedPost);
        failedPost();
        Assert.Equal(0, openCount);
        Assert.False(coordinator.IsOpening);
        Assert.False(coordinator.IsActive);

        throwOnPost = false;
        Assert.True(coordinator.TrySchedule(
            TimeSpan.Zero,
            _ =>
            {
                openCount++;
                return true;
            },
            out _));
        Drain(ui);

        Assert.Equal(1, openCount);
        Assert.True(coordinator.IsActive);
    }

    [Fact]
    public async Task TryOpen_SynchronousTimerInvokesCallbackOutsideCoordinatorLock()
    {
        var timerFactory = new FakeTimerFactory(fireSynchronouslyOnStart: true);
        using var callbackEntered = new ManualResetEventSlim();
        using var allowCallbackReturn = new ManualResetEventSlim();
        var coordinator = new FileJumpPickerOpenCoordinator(
            new FileJumpOneShotTimer(timerFactory.Create),
            action => action());

        var schedule = Task.Run(() => coordinator.TrySchedule(
            TimeSpan.FromMilliseconds(80),
            _ =>
            {
                callbackEntered.Set();
                allowCallbackReturn.Wait();
                return false;
            },
            out _));

        Assert.True(callbackEntered.Wait(TimeSpan.FromSeconds(5)));
        var lockProbe = Task.Run(() => coordinator.IsOpening);
        try
        {
            Assert.True(await lockProbe.WaitAsync(TimeSpan.FromSeconds(5)));
        }
        finally
        {
            allowCallbackReturn.Set();
        }

        Assert.True(await schedule.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.False(coordinator.IsOpening);
        Assert.False(coordinator.IsActive);
    }

    [Fact]
    public void Close_OnlyMatchingActiveTicketReturnsIdle()
    {
        var timerFactory = new FakeTimerFactory();
        var ui = new Queue<Action>();
        var coordinator = CreateCoordinator(timerFactory, ui);
        Assert.True(coordinator.TrySchedule(
            TimeSpan.FromMilliseconds(80),
            _ => false,
            out var staleTicket));
        Assert.True(coordinator.TrySchedule(
            TimeSpan.Zero,
            _ => true,
            out var activeTicket));
        Drain(ui);

        coordinator.Close(staleTicket);

        Assert.True(coordinator.IsActive);

        coordinator.Close(activeTicket);

        Assert.False(coordinator.IsActive);
        Assert.True(coordinator.TrySchedule(TimeSpan.Zero, _ => true, out _));
    }

    [Fact]
    public void CancelPending_InvalidatesAlreadyQueuedCallback()
    {
        var timerFactory = new FakeTimerFactory();
        var ui = new Queue<Action>();
        var coordinator = CreateCoordinator(timerFactory, ui);
        var openCount = 0;
        Assert.True(coordinator.TrySchedule(
            TimeSpan.FromMilliseconds(80),
            _ =>
            {
                openCount++;
                return true;
            },
            out _));
        timerFactory.Created[0].Fire();
        Assert.Single(ui);

        coordinator.CancelPending();
        Drain(ui);

        Assert.Equal(0, openCount);
        Assert.False(coordinator.IsOpening);
        Assert.False(coordinator.IsActive);
    }

    [Fact]
    public void Stop_IsIdempotentAndRejectsLaterSchedule()
    {
        var timerFactory = new FakeTimerFactory();
        var ui = new Queue<Action>();
        var coordinator = CreateCoordinator(timerFactory, ui);
        Assert.True(coordinator.TrySchedule(
            TimeSpan.FromMilliseconds(80),
            _ => true,
            out _));
        var pending = Assert.Single(timerFactory.Created);

        coordinator.Stop();
        coordinator.Stop();
        pending.Fire();
        Drain(ui);

        Assert.Equal(1, pending.StopCount);
        Assert.False(coordinator.IsOpening);
        Assert.False(coordinator.IsActive);
        Assert.False(coordinator.TrySchedule(TimeSpan.Zero, _ => true, out _));
    }

    private static FileJumpPickerOpenCoordinator CreateCoordinator(
        FakeTimerFactory timerFactory,
        Queue<Action> ui) => new(
        new FileJumpOneShotTimer(timerFactory.Create),
        ui.Enqueue);

    private static void Drain(Queue<Action> actions)
    {
        while (actions.TryDequeue(out var action))
            action();
    }

    private sealed class FakeTimerFactory(bool fireSynchronouslyOnStart = false)
    {
        public List<FakeTimerHandle> Created { get; } = [];

        public IFileJumpOneShotTimerHandle Create(TimeSpan delay, Action tick)
        {
            var timer = new FakeTimerHandle(delay, tick, fireSynchronouslyOnStart);
            Created.Add(timer);
            return timer;
        }
    }

    private sealed class FakeTimerHandle(
        TimeSpan delay,
        Action tick,
        bool fireSynchronouslyOnStart) : IFileJumpOneShotTimerHandle
    {
        public TimeSpan Delay { get; } = delay;
        public int StartCount { get; private set; }
        public int StopCount { get; private set; }

        public void Start()
        {
            StartCount++;
            if (fireSynchronouslyOnStart)
                tick();
        }

        public void Stop() => StopCount++;

        public void Fire() => tick();
    }
}
