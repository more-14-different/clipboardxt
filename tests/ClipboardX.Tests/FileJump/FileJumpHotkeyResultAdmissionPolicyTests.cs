using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class FileJumpHotkeyResultAdmissionPolicyTests
{
    [Fact]
    public void LateDialogAResult_WhenCrossChannelPickerBIsActive_RejectsOnlyDialogATicket()
    {
        var sta = new List<Action>();
        var ui = new Queue<Action>();
        var hotkeyTimer = new FakeTimerFactory();
        var autoTimer = new FakeTimerFactory();
        var coordinator = CreateCoordinator(sta.Add, ui.Enqueue, hotkeyTimer, autoTimer);
        var dialogA = Hwnd(101);
        var rootA = Hwnd(100);
        var dialogB = Hwnd(201);
        var rootB = Hwnd(200);
        var pickerBActive = false;
        var navigationCount = 0;
        var closeCount = 0;
        var scheduleCount = 0;

        Assert.True(coordinator.TryStart(
            Request(FileJumpCandidateCollectionChannel.Hotkey, dialogA, rootA),
            result =>
            {
                var admitted = FileJumpHotkeyResultAdmissionPolicy.CanApply(new(
                    CapturedDialogHwnd: dialogA,
                    CapturedRootHwnd: rootA,
                    CapturedDialogStillClassified: true,
                    CurrentDialogRootHwnd: rootA,
                    HasActivePicker: pickerBActive,
                    ActivePickerDialogStillClassified: true,
                    ActivePickerRootHwnd: rootB,
                    ForegroundFocusOnCapturedRoot: false));
                if (!admitted)
                {
                    coordinator.Invalidate(result.Ticket);
                    return;
                }

                navigationCount++;
                closeCount++;
                scheduleCount++;
            },
            out var dialogATicket));
        Assert.True(coordinator.TryStart(
            Request(FileJumpCandidateCollectionChannel.AutoForeground, dialogB, rootB),
            _ => pickerBActive = true,
            out var dialogBTicket));

        sta[1]();
        Drain(ui);
        sta[0]();
        Drain(ui);

        Assert.True(pickerBActive);
        Assert.Equal(0, navigationCount);
        Assert.Equal(0, closeCount);
        Assert.Equal(0, scheduleCount);
        Assert.False(coordinator.TryScheduleDeferredFull(dialogATicket, _ => { }));
        Assert.True(coordinator.TryScheduleDeferredFull(dialogBTicket, _ => { }));
        Assert.Empty(hotkeyTimer.Created);
        Assert.Single(autoTimer.Created);
    }

    [Theory]
    [InlineData(false, false, true, true)]
    [InlineData(false, true, false, false)]
    [InlineData(true, false, false, true)]
    [InlineData(true, false, true, false)]
    [InlineData(true, false, true, true)]
    public void CanApply_RequiresForegroundWithoutPicker_AndMatchingClassifiedPickerWhenActive(
        bool hasActivePicker,
        bool foregroundMatches,
        bool pickerClassified,
        bool pickerRootMatches)
    {
        var root = Hwnd(100);

        var admitted = FileJumpHotkeyResultAdmissionPolicy.CanApply(new(
            CapturedDialogHwnd: Hwnd(101),
            CapturedRootHwnd: root,
            CapturedDialogStillClassified: true,
            CurrentDialogRootHwnd: root,
            HasActivePicker: hasActivePicker,
            ActivePickerDialogStillClassified: pickerClassified,
            ActivePickerRootHwnd: pickerRootMatches ? root : Hwnd(200),
            ForegroundFocusOnCapturedRoot: foregroundMatches));

        Assert.Equal(
            hasActivePicker ? pickerClassified && pickerRootMatches : foregroundMatches,
            admitted);
    }

    [Theory]
    [InlineData(false, 100)]
    [InlineData(true, 200)]
    public void CanApply_RejectsReclassifiedOrReparentedCapturedDialog(
        bool stillClassified,
        int currentRoot)
    {
        var admitted = FileJumpHotkeyResultAdmissionPolicy.CanApply(new(
            CapturedDialogHwnd: Hwnd(101),
            CapturedRootHwnd: Hwnd(100),
            CapturedDialogStillClassified: stillClassified,
            CurrentDialogRootHwnd: Hwnd(currentRoot),
            HasActivePicker: false,
            ActivePickerDialogStillClassified: false,
            ActivePickerRootHwnd: IntPtr.Zero,
            ForegroundFocusOnCapturedRoot: true));

        Assert.False(admitted);
    }

    private static FileJumpCandidateCollectionCoordinator CreateCoordinator(
        Action<Action> startSta,
        Action<Action> postUi,
        FakeTimerFactory hotkeyTimer,
        FakeTimerFactory autoTimer)
    {
        var worker = new FileJumpCandidateCollectionWorker(
            (_, quick, _) => quick
                ? Candidates("C:\\one", "C:\\two")
                : Candidates("C:\\full"),
            () => false,
            _ => false,
            _ => { },
            _ => { });
        return new FileJumpCandidateCollectionCoordinator(
            worker,
            startSta,
            (_, action) => postUi(action),
            new FileJumpOneShotTimer(hotkeyTimer.Create),
            new FileJumpOneShotTimer(autoTimer.Create));
    }

    private static FileJumpCandidateCollectionRequest Request(
        FileJumpCandidateCollectionChannel channel,
        IntPtr dialog,
        IntPtr root) => new(channel, dialog, root, null, []);

    private static List<FileJumpCandidate> Candidates(params string[] paths) =>
        paths.Select(path => new FileJumpCandidate("Explorer", path)).ToList();

    private static void Drain(Queue<Action> actions)
    {
        while (actions.TryDequeue(out var action))
            action();
    }

    private static IntPtr Hwnd(int value) => new(value);

    private sealed class FakeTimerFactory
    {
        public List<FakeTimerHandle> Created { get; } = [];

        public IFileJumpOneShotTimerHandle Create(TimeSpan delay, Action tick)
        {
            var timer = new FakeTimerHandle(tick);
            Created.Add(timer);
            return timer;
        }
    }

    private sealed class FakeTimerHandle(Action tick) : IFileJumpOneShotTimerHandle
    {
        public void Start() { }
        public void Stop() { }
        public void Fire() => tick();
    }
}
