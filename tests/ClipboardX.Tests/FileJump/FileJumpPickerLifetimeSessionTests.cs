using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class FileJumpPickerLifetimeSessionTests
{
    [Fact]
    public void CloseThrows_ForcedEndInvalidatesOldDeferredFinalWithoutEndingNewSameDialogPicker()
    {
        var hotkeyTimer = new FakeTimerFactory();
        var autoTimer = new FakeTimerFactory();
        var coordinator = CreateCoordinator(hotkeyTimer, autoTimer);
        var requestDialog = Hwnd(501);
        var requestRoot = Hwnd(500);
        var oldPicker = new object();
        var newPicker = new object();
        var session = new FileJumpPickerLifetimeSession();
        var pickerOpen = new FileJumpPickerOpenCoordinator(
            new FileJumpOneShotTimer(new FakeTimerFactory().Create),
            action => action());
        var oldFinalRefreshCount = 0;

        Assert.True(coordinator.TryStart(
            Request(FileJumpCandidateCollectionChannel.Hotkey, requestDialog, requestRoot),
            _ => { },
            out var oldCollectionTicket));
        Assert.True(coordinator.TryScheduleDeferredFull(
            oldCollectionTicket,
            _ => oldFinalRefreshCount++));
        Assert.True(pickerOpen.TrySchedule(
            TimeSpan.Zero,
            openTicket => session.TryBegin(
                oldPicker,
                openTicket,
                oldCollectionTicket),
            out var oldOpenTicket));
        Assert.True(pickerOpen.IsActive);

        var closeFailure = Record.Exception((Action)(
            () => throw new InvalidOperationException("Close failed")));
        Assert.Equal("Close failed", closeFailure?.Message);
        Assert.True(session.TryEnd(oldPicker, out var endedOld));
        Assert.Equal(oldOpenTicket, endedOld.OpenTicket);
        Assert.Equal(oldCollectionTicket, endedOld.CollectionTicket);
        pickerOpen.Close(endedOld.OpenTicket);
        coordinator.Invalidate(endedOld.CollectionTicket!.Value);
        Assert.False(pickerOpen.IsActive);

        Assert.True(coordinator.TryStart(
            Request(FileJumpCandidateCollectionChannel.AutoForeground, requestDialog, requestRoot),
            _ => { },
            out var newCollectionTicket));
        Assert.True(pickerOpen.TrySchedule(
            TimeSpan.Zero,
            openTicket => session.TryBegin(
                newPicker,
                openTicket,
                newCollectionTicket),
            out _));

        Assert.False(session.TryEnd(oldPicker, out _));
        Assert.True(session.IsCurrent(newPicker));
        Assert.True(pickerOpen.IsActive);
        Assert.True(coordinator.TryScheduleDeferredFull(newCollectionTicket, _ => { }));

        Assert.Single(hotkeyTimer.Created).Fire();

        Assert.Equal(0, oldFinalRefreshCount);
        Assert.True(session.IsCurrent(newPicker));
        Assert.True(pickerOpen.IsActive);
        Assert.Single(autoTimer.Created);
    }

    [Fact]
    public void TryEnd_IsIdempotentAndReturnsStandaloneNullCollectionTicket()
    {
        var picker = new object();
        var session = new FileJumpPickerLifetimeSession();
        var openTicket = new FileJumpPickerOpenTicket(21);
        Assert.True(session.TryBegin(picker, openTicket, collectionTicket: null));

        Assert.True(session.TryEnd(picker, out var ended));
        Assert.Equal(openTicket, ended.OpenTicket);
        Assert.Null(ended.CollectionTicket);
        Assert.False(session.TryEnd(picker, out _));
    }

    private static FileJumpCandidateCollectionCoordinator CreateCoordinator(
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
            action => action(),
            (_, action) => action(),
            new FileJumpOneShotTimer(hotkeyTimer.Create),
            new FileJumpOneShotTimer(autoTimer.Create));
    }

    private static FileJumpCandidateCollectionRequest Request(
        FileJumpCandidateCollectionChannel channel,
        IntPtr dialog,
        IntPtr root) => new(channel, dialog, root, null, []);

    private static List<FileJumpCandidate> Candidates(params string[] paths) =>
        paths.Select(path => new FileJumpCandidate("Explorer", path)).ToList();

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
