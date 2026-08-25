using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class RecentFileDialogTrackerTests
{
    [Fact]
    public void WasSeenWithin_UsesExclusiveWindowEnd()
    {
        var tracker = new RecentFileDialogTracker();
        tracker.MarkSeen(now: 1000);

        Assert.True(tracker.WasSeenWithin(now: 2999, windowMilliseconds: 2000));
        Assert.False(tracker.WasSeenWithin(now: 3000, windowMilliseconds: 2000));
        Assert.False(tracker.WasSeenWithin(now: 999, windowMilliseconds: 2000));
    }
}
