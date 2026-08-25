using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class ForegroundEventCoalescerTests
{
    [Fact]
    public void Begin_UsesInitializedAndThenLatestWindowAsPrevious()
    {
        var coalescer = new ForegroundEventCoalescer();
        coalescer.Initialize((IntPtr)10);

        var first = coalescer.Begin((IntPtr)11);
        var second = coalescer.Begin((IntPtr)12);

        Assert.Equal((IntPtr)10, first.PreviousHwnd);
        Assert.Equal((IntPtr)11, first.CurrentHwnd);
        Assert.Equal((IntPtr)11, second.PreviousHwnd);
        Assert.Equal((IntPtr)12, second.CurrentHwnd);
    }

    [Fact]
    public void TryComplete_DiscardsOlderDispatchAndReportsBurstStatsOnLatest()
    {
        var coalescer = new ForegroundEventCoalescer();
        var first = coalescer.Begin((IntPtr)11);
        var second = coalescer.Begin((IntPtr)12);

        Assert.False(coalescer.TryComplete(first, out _));
        Assert.True(coalescer.TryComplete(second, out var stats));
        Assert.Equal(2, stats.NativeBurst);
        Assert.Equal(1, stats.SupersededDispatches);
    }

    [Fact]
    public void TryComplete_ResetsStatsAfterLatestDispatch()
    {
        var coalescer = new ForegroundEventCoalescer();
        var first = coalescer.Begin((IntPtr)11);
        Assert.True(coalescer.TryComplete(first, out _));

        var second = coalescer.Begin((IntPtr)12);

        Assert.True(coalescer.TryComplete(second, out var stats));
        Assert.Equal(1, stats.NativeBurst);
        Assert.Equal(0, stats.SupersededDispatches);
    }
}
