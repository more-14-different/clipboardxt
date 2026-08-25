using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class FileJumpNavigationSuppressionTrackerTests
{
    [Fact]
    public void IsSuppressed_MatchesRootAndNormalizedPath()
    {
        var tracker = new FileJumpNavigationSuppressionTracker();
        tracker.Mark((IntPtr)11, @" C:\Work\ ", now: 1000, durationMilliseconds: 1500);

        Assert.True(tracker.IsSuppressed((IntPtr)11, @"c:\work", now: 1200));
        Assert.True(tracker.IsSuppressed((IntPtr)11, path: null, now: 1200));
        Assert.False(tracker.IsSuppressed((IntPtr)12, @"C:\Work", now: 1200));
        Assert.False(tracker.IsSuppressed((IntPtr)11, @"C:\Other", now: 1200));
    }

    [Fact]
    public void IsSuppressed_ExpiresAfterDeadline()
    {
        var tracker = new FileJumpNavigationSuppressionTracker();
        tracker.Mark((IntPtr)11, @"C:\Work", now: 1000, durationMilliseconds: 1500);

        Assert.True(tracker.IsSuppressed((IntPtr)11, @"C:\Work", now: 2500));
        Assert.False(tracker.IsSuppressed((IntPtr)11, @"C:\Work", now: 2501));
    }

    [Fact]
    public void EmptyMarkedPath_SuppressesAnyPathForSameRoot()
    {
        var tracker = new FileJumpNavigationSuppressionTracker();
        tracker.Mark((IntPtr)11, path: null, now: 1000, durationMilliseconds: 1500);

        Assert.True(tracker.IsSuppressed((IntPtr)11, @"C:\Any", now: 1200));
    }
}
