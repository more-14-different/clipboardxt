using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class LatestOperationTrackerTests
{
    [Fact]
    public void Advance_InvalidatesPreviousToken()
    {
        var tracker = new LatestOperationTracker();
        var first = tracker.Advance();

        var second = tracker.Advance();

        Assert.False(tracker.IsCurrent(first));
        Assert.True(tracker.IsCurrent(second));
        Assert.Equal(second, tracker.Current);
    }

    [Fact]
    public void Current_CanBeCapturedWithoutAdvancing()
    {
        var tracker = new LatestOperationTracker();
        tracker.Advance();

        var captured = tracker.Current;

        Assert.True(tracker.IsCurrent(captured));
    }
}
