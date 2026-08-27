using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class FileJumpCandidateCollectionCoordinatorTests
{
    [Fact]
    public void TryStart_NewHotkeyRequestSupersedesOnlyHotkeyChannel()
    {
        var ui = new Queue<Action>();
        var results = new List<FileJumpCandidateCollectionResult>();
        var coordinator = CreateCoordinator(postUi: (_, action) => ui.Enqueue(action));

        coordinator.TryStart(Request(FileJumpCandidateCollectionChannel.Hotkey), results.Add, out var oldHotkey);
        coordinator.TryStart(Request(FileJumpCandidateCollectionChannel.AutoForeground), results.Add, out var auto);
        coordinator.TryStart(Request(FileJumpCandidateCollectionChannel.Hotkey), results.Add, out var newHotkey);

        Drain(ui);

        Assert.DoesNotContain(results, result => result.Ticket == oldHotkey);
        Assert.Contains(results, result => result.Ticket == auto);
        Assert.Contains(results, result => result.Ticket == newHotkey);
    }

    [Fact]
    public void QueuedUiResult_IsRejectedAfterTicketInvalidation()
    {
        var ui = new Queue<Action>();
        var results = new List<FileJumpCandidateCollectionResult>();
        var coordinator = CreateCoordinator(postUi: (_, action) => ui.Enqueue(action));
        coordinator.TryStart(Request(FileJumpCandidateCollectionChannel.Hotkey), results.Add, out var ticket);

        coordinator.Invalidate(ticket);
        Drain(ui);

        Assert.Empty(results);
    }

    [Fact]
    public void InitialResult_DoesNotScheduleFullUntilAcknowledged()
    {
        var ui = new Queue<Action>();
        var hotkeyTimer = new FakeTimerFactory();
        var coordinator = CreateCoordinator(
            postUi: (_, action) => ui.Enqueue(action),
            hotkeyTimer: hotkeyTimer);

        coordinator.TryStart(
            Request(FileJumpCandidateCollectionChannel.Hotkey),
            _ => { },
            out _);
        Drain(ui);

        Assert.Empty(hotkeyTimer.Created);
    }

    [Fact]
    public void TryScheduleDeferredFull_CurrentInitialTicketStartsNineHundredMillisecondTimer()
    {
        var ui = new Queue<Action>();
        var calls = new List<bool>();
        var hotkeyTimer = new FakeTimerFactory();
        var coordinator = CreateCoordinator(
            collect: (_, quick, _) =>
            {
                calls.Add(quick);
                return quick ? Candidates("C:\\one", "C:\\two") : Candidates("C:\\full");
            },
            postUi: (_, action) => ui.Enqueue(action),
            hotkeyTimer: hotkeyTimer);
        coordinator.TryStart(
            Request(FileJumpCandidateCollectionChannel.Hotkey),
            _ => { },
            out var ticket);
        Drain(ui);

        var scheduled = coordinator.TryScheduleDeferredFull(ticket, _ => { });

        var timer = Assert.Single(hotkeyTimer.Created);
        Assert.True(scheduled);
        Assert.Equal(TimeSpan.FromMilliseconds(900), timer.Delay);
        Assert.Equal(1, timer.StartCount);

        timer.Fire();

        Assert.Equal([true, false], calls);
    }

    [Fact]
    public void TryScheduleDeferredFull_FinalTicketReturnsFalse()
    {
        var ui = new Queue<Action>();
        var hotkeyTimer = new FakeTimerFactory();
        var coordinator = CreateCoordinator(
            collect: (_, quick, _) => quick ? Candidates("C:\\one") : Candidates("C:\\full"),
            postUi: (_, action) => ui.Enqueue(action),
            hotkeyTimer: hotkeyTimer);
        coordinator.TryStart(
            Request(FileJumpCandidateCollectionChannel.Hotkey),
            _ => { },
            out var ticket);
        Drain(ui);

        var scheduled = coordinator.TryScheduleDeferredFull(ticket, _ => { });

        Assert.False(scheduled);
        Assert.Empty(hotkeyTimer.Created);
    }

    [Fact]
    public void SupersededWorkerResult_IsRejectedBeforeUiPosting()
    {
        var sta = new Queue<Action>();
        var postedTickets = new List<FileJumpCandidateCollectionPhase>();
        var coordinator = CreateCoordinator(
            startSta: sta.Enqueue,
            postUi: (phase, _) => postedTickets.Add(phase));
        coordinator.TryStart(
            Request(FileJumpCandidateCollectionChannel.Hotkey),
            _ => { },
            out _);
        coordinator.TryStart(
            Request(FileJumpCandidateCollectionChannel.Hotkey),
            _ => { },
            out _);

        sta.Dequeue()();

        Assert.Empty(postedTickets);
    }

    [Fact]
    public void Invalidate_StaleTicketDoesNotCancelCurrentRequest()
    {
        var sta = new Queue<Action>();
        var ui = new Queue<Action>();
        var results = new List<FileJumpCandidateCollectionResult>();
        var coordinator = CreateCoordinator(
            startSta: sta.Enqueue,
            postUi: (_, action) => ui.Enqueue(action));
        coordinator.TryStart(
            Request(FileJumpCandidateCollectionChannel.Hotkey),
            results.Add,
            out var stale);
        coordinator.TryStart(
            Request(FileJumpCandidateCollectionChannel.Hotkey),
            results.Add,
            out var current);

        coordinator.Invalidate(stale);
        Drain(sta);
        Drain(ui);

        var result = Assert.Single(results);
        Assert.Equal(current, result.Ticket);
    }

    [Fact]
    public void Stop_CancelsBothTimersAndRejectsQueuedResults()
    {
        var ui = new Queue<Action>();
        var results = new List<FileJumpCandidateCollectionResult>();
        var hotkeyTimer = new FakeTimerFactory();
        var autoTimer = new FakeTimerFactory();
        var coordinator = CreateCoordinator(
            postUi: (_, action) => ui.Enqueue(action),
            hotkeyTimer: hotkeyTimer,
            autoForegroundTimer: autoTimer);
        coordinator.TryStart(Request(FileJumpCandidateCollectionChannel.Hotkey), results.Add, out var hotkey);
        coordinator.TryStart(Request(FileJumpCandidateCollectionChannel.AutoForeground), results.Add, out var auto);

        foreach (var callback in ui)
            callback();
        Assert.True(coordinator.TryScheduleDeferredFull(hotkey, results.Add));
        Assert.True(coordinator.TryScheduleDeferredFull(auto, results.Add));
        results.Clear();

        coordinator.Stop();
        foreach (var timer in hotkeyTimer.Created.Concat(autoTimer.Created))
            timer.Fire();
        Drain(ui);

        Assert.Empty(results);
        Assert.Equal(1, Assert.Single(hotkeyTimer.Created).StopCount);
        Assert.Equal(1, Assert.Single(autoTimer.Created).StopCount);
    }

    [Fact]
    public void PostUi_WhenDispatcherIsShuttingDown_DoesNotEscape()
    {
        var coordinator = CreateCoordinator(
            postUi: (_, _) => throw new InvalidOperationException("Dispatcher is shutting down."));

        var exception = Record.Exception(() => coordinator.TryStart(
            Request(FileJumpCandidateCollectionChannel.Hotkey),
            _ => { },
            out _));

        Assert.Null(exception);
    }

    private static FileJumpCandidateCollectionCoordinator CreateCoordinator(
        FileJumpCandidateCollector? collect = null,
        Action<Action>? startSta = null,
        Action<FileJumpCandidateCollectionPhase, Action>? postUi = null,
        FakeTimerFactory? hotkeyTimer = null,
        FakeTimerFactory? autoForegroundTimer = null)
    {
        var worker = new FileJumpCandidateCollectionWorker(
            collect ?? ((_, quick, _) => quick
                ? Candidates("C:\\one", "C:\\two")
                : Candidates("C:\\full")),
            () => false,
            _ => false,
            _ => { },
            _ => { });
        return new FileJumpCandidateCollectionCoordinator(
            worker,
            startSta ?? (action => action()),
            postUi ?? ((_, action) => action()),
            new FileJumpOneShotTimer((hotkeyTimer ?? new FakeTimerFactory()).Create),
            new FileJumpOneShotTimer((autoForegroundTimer ?? new FakeTimerFactory()).Create));
    }

    private static FileJumpCandidateCollectionRequest Request(
        FileJumpCandidateCollectionChannel channel) => new(
        channel,
        new IntPtr(42),
        new IntPtr(41),
        "C:\\remembered",
        ["C:\\recent"]);

    private static List<FileJumpCandidate> Candidates(params string[] paths) =>
        paths.Select(path => new FileJumpCandidate("Explorer", path)).ToList();

    private static void Drain(Queue<Action> actions)
    {
        while (actions.TryDequeue(out var action))
            action();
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
