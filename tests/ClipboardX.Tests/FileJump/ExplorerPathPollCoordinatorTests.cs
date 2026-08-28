using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class ExplorerPathPollCoordinatorTests
{
    [Fact]
    public void Start_UsesSixHundredMillisecondsAndSchedulesBaselineOffThread()
    {
        using var fixture = new CoordinatorFixture();

        fixture.Coordinator.Start(new IntPtr(42));

        Assert.Equal(TimeSpan.FromMilliseconds(600), fixture.Timer.Interval);
        Assert.Equal(1, fixture.Timer.StartCount);
        Assert.Single(fixture.Worker.Pending);
        Assert.Equal(0, fixture.ReadCount);
    }

    [Fact]
    public void TimerWhileReadInFlight_CoalescesWithoutSchedulingAnotherWorker()
    {
        using var fixture = new CoordinatorFixture();
        fixture.Coordinator.Start(new IntPtr(42));

        fixture.Timer.Fire();

        Assert.Single(fixture.Worker.Pending);
        Assert.Equal(0, fixture.ReadCount);
    }

    [Fact]
    public void NavigationHintWhileBusy_IsRetainedForTheCoalescedReadAndTelemetry()
    {
        using var fixture = new CoordinatorFixture();
        fixture.Paths.Enqueue(@"C:\Initial");
        fixture.Paths.Enqueue(@"D:\Next");
        fixture.Coordinator.Start(new IntPtr(42));

        fixture.Coordinator.RequestRead(ExplorerPathReadTrigger.NavigationHint);
        fixture.CompleteNextRead();
        fixture.CompleteNextRead();
        fixture.Coordinator.Stop();

        var snapshot = Assert.Single(fixture.Telemetry);
        Assert.Equal(1, snapshot.NavigationHintSignals);
        Assert.Equal(1, snapshot.CoalescedSignals);
        Assert.Equal(2, snapshot.ReadCount);
        Assert.Equal(1, snapshot.NavigationHintReads);
        Assert.Equal(1, snapshot.NavigationHintChangedObservations);
        Assert.Equal(1, snapshot.ChangedObservations);
    }

    [Fact]
    public void BaselineThenChangedPath_NotifiesOnceWithoutRestartingTimer()
    {
        using var fixture = new CoordinatorFixture();
        fixture.Paths.Enqueue(@"C:\Initial");
        fixture.Paths.Enqueue(@"D:\Next");
        fixture.Coordinator.Start(new IntPtr(42));

        fixture.CompleteNextRead();
        fixture.Timer.Fire();
        fixture.CompleteNextRead();

        Assert.Equal([(new IntPtr(42), @"D:\Next")], fixture.Changes);
        Assert.Equal(1, fixture.Timer.StartCount);
    }

    [Fact]
    public void Stop_InvalidatesCompletionAlreadyPostedToDispatcher()
    {
        using var fixture = new CoordinatorFixture();
        fixture.Paths.Enqueue(@"C:\Late");
        fixture.Coordinator.Start(new IntPtr(42));
        fixture.Worker.RunNext();

        fixture.Coordinator.Stop();
        fixture.Dispatcher.RunNext();

        Assert.Empty(fixture.Changes);
        Assert.Equal(1, fixture.Timer.StopCount);
    }

    [Fact]
    public void ReplacingTargetDuringRead_CoalescesLatestTargetAndRejectsOldResult()
    {
        using var fixture = new CoordinatorFixture();
        fixture.Paths.Enqueue(@"C:\Old");
        fixture.Paths.Enqueue(@"D:\New");
        fixture.Coordinator.Start(new IntPtr(42));

        fixture.Coordinator.Start(new IntPtr(84));

        Assert.Single(fixture.Worker.Pending);
        fixture.CompleteNextRead();
        Assert.Single(fixture.Worker.Pending);
        fixture.CompleteNextRead();

        Assert.Empty(fixture.Changes);
        Assert.Equal(2, fixture.ReadCount);
        Assert.Equal(2, fixture.Timer.StartCount);
    }

    [Fact]
    public void CompletionAfterEligibilityLoss_StopsWithoutNotification()
    {
        using var fixture = new CoordinatorFixture();
        fixture.Paths.Enqueue(@"C:\Initial");
        fixture.Coordinator.Start(new IntPtr(42));
        fixture.Worker.RunNext();

        fixture.CanMonitor = false;
        fixture.Dispatcher.RunNext();

        Assert.Empty(fixture.Changes);
        Assert.True(fixture.Timer.StopCount >= 1);
        fixture.Timer.Fire();
        Assert.Empty(fixture.Worker.Pending);
    }

    [Fact]
    public void StartWithIneligibleTarget_RemainsStopped()
    {
        using var fixture = new CoordinatorFixture { CanMonitor = false };

        fixture.Coordinator.Start(new IntPtr(42));

        Assert.Equal(0, fixture.Timer.StartCount);
        Assert.Empty(fixture.Worker.Pending);
    }

    private sealed class CoordinatorFixture : IDisposable
    {
        public CoordinatorFixture()
        {
            Coordinator = new ExplorerPathPollCoordinator(
                Timer,
                Worker,
                hwnd => CanMonitor && hwnd != IntPtr.Zero,
                _ =>
                {
                    ReadCount++;
                    return Paths.Count == 0 ? null : Paths.Dequeue();
                },
                Dispatcher.Post,
                (hwnd, path) => Changes.Add((hwnd, path)),
                snapshot => Telemetry.Add(snapshot));
        }

        public FakeRepeatingTimer Timer { get; } = new();
        public FakeReadWorker Worker { get; } = new();
        public FakeDispatcher Dispatcher { get; } = new();
        public Queue<string?> Paths { get; } = new();
        public List<(IntPtr Hwnd, string Path)> Changes { get; } = [];
        public List<ExplorerPathPollTelemetrySnapshot> Telemetry { get; } = [];
        public ExplorerPathPollCoordinator Coordinator { get; }
        public bool CanMonitor { get; set; } = true;
        public int ReadCount { get; private set; }

        public void CompleteNextRead()
        {
            Worker.RunNext();
            Dispatcher.RunNext();
        }

        public void Dispose() => Coordinator.Dispose();
    }

    private sealed class FakeRepeatingTimer : IFileJumpRepeatingTimer
    {
        private Action? _tick;

        public TimeSpan Interval { get; private set; }
        public int StartCount { get; private set; }
        public int StopCount { get; private set; }

        public void Start(TimeSpan interval, Action callback)
        {
            Interval = interval;
            _tick = callback;
            StartCount++;
        }

        public void Stop()
        {
            _tick = null;
            StopCount++;
        }

        public void Fire() => _tick?.Invoke();
    }

    private sealed class FakeReadWorker : IExplorerPathReadWorker
    {
        public List<Action> Pending { get; } = [];
        public bool IsDisposed { get; private set; }

        public bool Schedule(Action work)
        {
            if (IsDisposed) return false;
            Pending.Add(work);
            return true;
        }

        public void RunNext()
        {
            var work = Pending[0];
            Pending.RemoveAt(0);
            work();
        }

        public void Dispose() => IsDisposed = true;
    }

    private sealed class FakeDispatcher
    {
        private readonly Queue<Action> _pending = new();

        public void Post(Action action) => _pending.Enqueue(action);

        public void RunNext() => _pending.Dequeue()();
    }
}
