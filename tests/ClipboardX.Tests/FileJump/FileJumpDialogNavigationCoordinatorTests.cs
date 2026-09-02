using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class FileJumpDialogNavigationCoordinatorTests
{
    [Fact]
    public void TryStart_SuppressesSameStickyPathInsideWindow()
    {
        var background = new Queue<Action>();
        var coordinator = CreateCoordinator(background, new Queue<Action>());

        Assert.True(coordinator.TryStart(
            Request("C:\\one"), "C:\\one", suppressDuplicate: true, nowTick: 1_000,
            _ => { }, () => { }));
        Assert.False(coordinator.TryStart(
            Request("C:\\one"), "c:\\ONE", suppressDuplicate: true, nowTick: 2_500,
            _ => { }, () => { }));
        Assert.True(coordinator.TryStart(
            Request("C:\\one"), "C:\\one", suppressDuplicate: true, nowTick: 2_501,
            _ => { }, () => { }));
    }

    [Fact]
    public void LatestNavigationIsTheOnlyResultAppliedAndCompleted()
    {
        var background = new Queue<Action>();
        var ui = new Queue<Action>();
        var coordinator = CreateCoordinator(background, ui);
        var applied = new List<string>();
        var completed = 0;

        coordinator.TryStart(Request("C:\\first"), "C:\\first", false, 0,
            result => applied.Add(result.FolderForSettings!), () => completed++);
        coordinator.TryStart(Request("C:\\second"), "C:\\second", false, 0,
            result => applied.Add(result.FolderForSettings!), () => completed++);

        background.Dequeue()();
        background.Dequeue()();
        while (ui.TryDequeue(out var apply)) apply();

        Assert.Equal(["C:\\second"], applied);
        Assert.Equal(1, completed);
    }

    [Fact]
    public void Invalidate_DiscardsPendingResultAndCompletion()
    {
        var background = new Queue<Action>();
        var ui = new Queue<Action>();
        var coordinator = CreateCoordinator(background, ui);
        var applied = false;
        var completed = false;
        coordinator.TryStart(Request("C:\\one"), "C:\\one", false, 0,
            _ => applied = true, () => completed = true);

        coordinator.Invalidate();
        background.Dequeue()();
        ui.Dequeue()();

        Assert.False(applied);
        Assert.False(completed);
    }

    [Fact]
    public void FailedNavigation_CompletesWithoutApplying()
    {
        var background = new Queue<Action>();
        var ui = new Queue<Action>();
        var worker = new FileJumpDialogNavigationWorker(
            (_, _, _, _) => false,
            _ => null,
            (_, _, _) => []);
        var coordinator = new FileJumpDialogNavigationCoordinator(
            worker,
            background.Enqueue,
            ui.Enqueue);
        var applied = false;
        var completed = false;

        coordinator.TryStart(Request("C:\\one"), "C:\\one", false, 0,
            _ => applied = true, () => completed = true);
        background.Dequeue()();
        ui.Dequeue()();

        Assert.False(applied);
        Assert.True(completed);
    }

    [Fact]
    public void ApplyFailure_StillCompletesCurrentNavigation()
    {
        var background = new Queue<Action>();
        var ui = new Queue<Action>();
        var coordinator = CreateCoordinator(background, ui);
        var completed = false;
        coordinator.TryStart(Request("C:\\one"), "C:\\one", false, 0,
            _ => throw new InvalidOperationException(), () => completed = true);
        background.Dequeue()();

        Assert.Throws<InvalidOperationException>(() => ui.Dequeue()());
        Assert.True(completed);
    }

    [Fact]
    public void DispatcherShutdown_DoesNotEscapeBackgroundWorker()
    {
        var background = new Queue<Action>();
        var worker = new FileJumpDialogNavigationWorker(
            (_, _, _, _) => true,
            _ => null,
            (_, _, _) => []);
        var coordinator = new FileJumpDialogNavigationCoordinator(
            worker,
            background.Enqueue,
            _ => throw new InvalidOperationException());
        coordinator.TryStart(Request("C:\\one"), "C:\\one", false, 0,
            _ => { }, () => { });

        var exception = Record.Exception(() => background.Dequeue()());

        Assert.Null(exception);
    }

    private static FileJumpDialogNavigationCoordinator CreateCoordinator(
        Queue<Action> background,
        Queue<Action> ui)
    {
        var worker = new FileJumpDialogNavigationWorker(
            (_, path, _, _) => true,
            _ => null,
            (_, _, _) => []);
        return new FileJumpDialogNavigationCoordinator(worker, background.Enqueue, ui.Enqueue);
    }

    private static FileJumpDialogNavigationRequest Request(string path) => new(
        new IntPtr(42), path, AllowInject: true, AllowKeyboardFallback: true,
        RememberedFolder: null, RecentFolders: []);
}
