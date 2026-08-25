using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class PopupDragPositionTrackerTests
{
    [Fact]
    public void TryScheduleMove_ThrottlesAndKeepsLatestPendingPosition()
    {
        var tracker = new PopupDragPositionTracker();
        tracker.Begin(new PopupPhysicalPosition(10, 20));

        Assert.True(tracker.TryScheduleMove(
            new PopupPhysicalPosition(11, 21), now: 100, minimumIntervalMilliseconds: 8, out var first));
        Assert.Equal(new PopupPhysicalPosition(11, 21), first);

        Assert.False(tracker.TryScheduleMove(
            new PopupPhysicalPosition(12, 22), now: 104, minimumIntervalMilliseconds: 8, out _));
        Assert.False(tracker.TryScheduleMove(
            new PopupPhysicalPosition(13, 23), now: 107, minimumIntervalMilliseconds: 8, out _));

        Assert.True(tracker.TryTakePending(out var pending));
        Assert.Equal(new PopupPhysicalPosition(13, 23), pending);
        Assert.False(tracker.TryTakePending(out _));
    }

    [Fact]
    public void TryScheduleMove_AppliesAgainAfterMinimumInterval()
    {
        var tracker = new PopupDragPositionTracker();
        tracker.Begin(new PopupPhysicalPosition(10, 20));
        tracker.TryScheduleMove(
            new PopupPhysicalPosition(11, 21), now: 100, minimumIntervalMilliseconds: 8, out _);

        Assert.True(tracker.TryScheduleMove(
            new PopupPhysicalPosition(12, 22), now: 108, minimumIntervalMilliseconds: 8, out var next));
        Assert.Equal(new PopupPhysicalPosition(12, 22), next);
        Assert.False(tracker.TryTakePending(out _));
    }

    [Fact]
    public void HasDrifted_UsesAuthoritativePositionAndTolerance()
    {
        var tracker = new PopupDragPositionTracker();
        tracker.Begin(new PopupPhysicalPosition(100, 200));

        Assert.False(tracker.HasDrifted(new PopupPhysicalPosition(108, 192), tolerancePixels: 8));
        Assert.True(tracker.HasDrifted(new PopupPhysicalPosition(109, 200), tolerancePixels: 8));
    }

    [Fact]
    public void PostDragAuthoritative_IsConsumedOnce()
    {
        var tracker = new PopupDragPositionTracker();
        tracker.Begin(new PopupPhysicalPosition(100, 200));
        tracker.SetAuthoritative(new PopupPhysicalPosition(120, 220));
        tracker.RememberPostDragAuthoritative();

        Assert.True(tracker.TryTakePostDragAuthoritative(out var position));
        Assert.Equal(new PopupPhysicalPosition(120, 220), position);
        Assert.False(tracker.TryTakePostDragAuthoritative(out _));
    }
}
