using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class FileJumpExternalRefreshCoordinatorTests
{
    [Fact]
    public void Submit_UsesStableDelayAndAppliesAtIdle()
    {
        var timerFactory = new FakeTimerFactory();
        var idle = new Queue<Action>();
        var applied = new List<string>();
        var coordinator = Create(timerFactory, () => true, () => false, idle, applied);

        coordinator.Submit(Candidates("C:\\one"), "C:\\one");

        var timer = Assert.Single(timerFactory.Created);
        Assert.Equal(TimeSpan.FromMilliseconds(90), timer.Delay);
        timer.Fire();
        Assert.Empty(applied);
        idle.Dequeue()();
        Assert.Equal(["C:\\one"], applied);
    }

    [Fact]
    public void NewSubmit_SupersedesAnOlderIdleCallback()
    {
        var timerFactory = new FakeTimerFactory();
        var idle = new Queue<Action>();
        var applied = new List<string>();
        var coordinator = Create(timerFactory, () => true, () => false, idle, applied);

        coordinator.Submit(Candidates("C:\\first"), null);
        timerFactory.Created[0].Fire();
        coordinator.Submit(Candidates("C:\\second"), null);
        idle.Dequeue()();
        timerFactory.Created[1].Fire();
        idle.Dequeue()();

        Assert.Equal(["C:\\second"], applied);
    }

    [Fact]
    public void MovingOwner_DefersUntilMovementStops()
    {
        var moving = true;
        var timerFactory = new FakeTimerFactory();
        var idle = new Queue<Action>();
        var applied = new List<string>();
        var coordinator = Create(timerFactory, () => true, () => moving, idle, applied);

        coordinator.Submit(Candidates("C:\\one"), null);
        Assert.Equal(TimeSpan.FromMilliseconds(220), timerFactory.Created[0].Delay);
        timerFactory.Created[0].Fire();
        Assert.Equal(TimeSpan.FromMilliseconds(220), timerFactory.Created[1].Delay);

        moving = false;
        timerFactory.Created[1].Fire();
        idle.Dequeue()();
        Assert.Equal(["C:\\one"], applied);
    }

    [Fact]
    public void MovementBeginningBeforeIdle_RequeuesLatestRequest()
    {
        var moving = false;
        var timerFactory = new FakeTimerFactory();
        var idle = new Queue<Action>();
        var applied = new List<string>();
        var coordinator = Create(timerFactory, () => true, () => moving, idle, applied);
        coordinator.Submit(Candidates("C:\\one"), null);
        timerFactory.Created[0].Fire();

        moving = true;
        idle.Dequeue()();
        Assert.Equal(TimeSpan.FromMilliseconds(220), timerFactory.Created[1].Delay);
        moving = false;
        timerFactory.Created[1].Fire();
        idle.Dequeue()();

        Assert.Equal(["C:\\one"], applied);
    }

    [Fact]
    public void Cancel_DiscardsPendingTimerAndIdleCallback()
    {
        var timerFactory = new FakeTimerFactory();
        var idle = new Queue<Action>();
        var applied = new List<string>();
        var coordinator = Create(timerFactory, () => true, () => false, idle, applied);
        coordinator.Submit(Candidates("C:\\one"), null);
        timerFactory.Created[0].Fire();

        coordinator.Cancel();
        idle.Dequeue()();

        Assert.Empty(applied);
    }

    [Fact]
    public void Flush_ReschedulesPendingRequestWithMovementDelay()
    {
        var timerFactory = new FakeTimerFactory();
        var idle = new Queue<Action>();
        var applied = new List<string>();
        var coordinator = Create(timerFactory, () => true, () => false, idle, applied);
        coordinator.Submit(Candidates("C:\\one"), null);
        timerFactory.Created[0].Fire();

        coordinator.Flush();
        idle.Dequeue()();

        Assert.Equal(TimeSpan.FromMilliseconds(220), timerFactory.Created[1].Delay);
        Assert.Empty(applied);
        timerFactory.Created[1].Fire();
        idle.Dequeue()();
        Assert.Equal(["C:\\one"], applied);
    }

    private static FileJumpExternalRefreshCoordinator Create(
        FakeTimerFactory timerFactory,
        Func<bool> isLoaded,
        Func<bool> isMoving,
        Queue<Action> idle,
        List<string> applied)
    {
        return new FileJumpExternalRefreshCoordinator(
            new FileJumpOneShotTimer(timerFactory.Create),
            isLoaded,
            isMoving,
            idle.Enqueue,
            request => applied.Add(request.Candidates[0].Path));
    }

    private static List<FileJumpCandidate> Candidates(string path) =>
        [new FileJumpCandidate("Explorer", path)];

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
        public void Start() { }
        public void Stop() { }
        public void Fire() => tick();
    }
}
