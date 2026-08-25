using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class BatchPasteModeControllerTests
{
    [Theory]
    [InlineData(null, BatchPasteQueueMode.Off)]
    [InlineData("invalid", BatchPasteQueueMode.Off)]
    [InlineData("fifo", BatchPasteQueueMode.Fifo)]
    [InlineData("Lifo", BatchPasteQueueMode.Lifo)]
    public void Load_ParsesPersistedMode(string? value, BatchPasteQueueMode expected)
    {
        var controller = new BatchPasteModeController();

        controller.Load(value);

        Assert.Equal(expected, controller.Mode);
    }

    [Fact]
    public void Set_ReturnsTransitionAndUpdatesMode()
    {
        var controller = new BatchPasteModeController();

        var transition = controller.Set(BatchPasteQueueMode.Fifo);

        Assert.Equal(BatchPasteQueueMode.Off, transition.Previous);
        Assert.Equal(BatchPasteQueueMode.Fifo, transition.Current);
        Assert.True(transition.Changed);
        Assert.Equal(BatchPasteQueueMode.Fifo, controller.Mode);
    }

    [Fact]
    public void TryGetNextCycleMode_FollowsOffLifoFifoOrder()
    {
        var controller = new BatchPasteModeController();

        Assert.True(controller.TryGetNextCycleMode(100, out var first));
        Assert.Equal(BatchPasteQueueMode.Lifo, first);
        controller.Set(first);

        Assert.True(controller.TryGetNextCycleMode(200, out var second));
        Assert.Equal(BatchPasteQueueMode.Fifo, second);
        controller.Set(second);

        Assert.True(controller.TryGetNextCycleMode(300, out var third));
        Assert.Equal(BatchPasteQueueMode.Off, third);
    }

    [Fact]
    public void TryGetNextCycleMode_RejectsRapidDuplicateSignal()
    {
        var controller = new BatchPasteModeController();

        Assert.True(controller.TryGetNextCycleMode(100, out var first));
        controller.Set(first);

        Assert.False(controller.TryGetNextCycleMode(120, out var ignored));
        Assert.Equal(BatchPasteQueueMode.Lifo, ignored);
        Assert.True(controller.TryGetNextCycleMode(145, out var next));
        Assert.Equal(BatchPasteQueueMode.Fifo, next);
    }

    [Theory]
    [InlineData(0, BatchPasteQueueMode.Off)]
    [InlineData(1, BatchPasteQueueMode.Fifo)]
    [InlineData(2, BatchPasteQueueMode.Lifo)]
    [InlineData(99, BatchPasteQueueMode.Off)]
    public void TabIndexMapping_IsStable(int tabIndex, BatchPasteQueueMode mode)
    {
        Assert.Equal(mode, BatchPasteModeController.FromTabIndex(tabIndex));
        Assert.Equal(tabIndex is 1 or 2 ? tabIndex : 0, BatchPasteModeController.ToTabIndex(mode));
    }
}
