using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class BatchPasteCompletionControllerTests
{
    [Fact]
    public void ResolveGlobalPasteAction_AdvancesNonemptyActiveQueue()
    {
        var controller = new BatchPasteCompletionController();

        var action = controller.ResolveGlobalPasteAction(
            BatchPasteQueueMode.Fifo, 2, true, now: 1000, debounceMilliseconds: 120);

        Assert.Equal(BatchPasteGlobalPasteAction.AdvanceQueue, action);
    }

    [Fact]
    public void ResolveGlobalPasteAction_SwitchesOffOnlyWhenCompletionWasMarked()
    {
        var controller = new BatchPasteCompletionController();

        Assert.Equal(
            BatchPasteGlobalPasteAction.None,
            controller.ResolveGlobalPasteAction(
                BatchPasteQueueMode.Lifo, 0, true, now: 1000, debounceMilliseconds: 120));

        controller.MarkAwaitingSwitchOff();

        Assert.Equal(
            BatchPasteGlobalPasteAction.SwitchModeOff,
            controller.ResolveGlobalPasteAction(
                BatchPasteQueueMode.Lifo, 0, true, now: 1000, debounceMilliseconds: 120));
    }

    [Fact]
    public void ResolveGlobalPasteAction_DebouncesOnlyActionsThatActuallyRun()
    {
        var controller = new BatchPasteCompletionController();

        Assert.Equal(
            BatchPasteGlobalPasteAction.None,
            controller.ResolveGlobalPasteAction(
                BatchPasteQueueMode.Off, 0, true, now: 1000, debounceMilliseconds: 120));
        Assert.Equal(
            BatchPasteGlobalPasteAction.AdvanceQueue,
            controller.ResolveGlobalPasteAction(
                BatchPasteQueueMode.Fifo, 1, true, now: 1000, debounceMilliseconds: 120));
        Assert.Equal(
            BatchPasteGlobalPasteAction.None,
            controller.ResolveGlobalPasteAction(
                BatchPasteQueueMode.Fifo, 1, true, now: 1120, debounceMilliseconds: 120));
        Assert.Equal(
            BatchPasteGlobalPasteAction.AdvanceQueue,
            controller.ResolveGlobalPasteAction(
                BatchPasteQueueMode.Fifo, 1, true, now: 1121, debounceMilliseconds: 120));
    }

    [Fact]
    public void ClearAwaitingSwitchOff_ClearsCompletionState()
    {
        var controller = new BatchPasteCompletionController();
        controller.MarkAwaitingSwitchOff();

        controller.ClearAwaitingSwitchOff();

        Assert.False(controller.IsAwaitingNextPasteToSwitchOff);
    }
}
