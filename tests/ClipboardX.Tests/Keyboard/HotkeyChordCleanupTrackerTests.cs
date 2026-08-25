using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class HotkeyChordCleanupTrackerTests
{
    [Fact]
    public void Arm_TracksPendingDeadline()
    {
        var tracker = new HotkeyChordCleanupTracker();

        tracker.Arm(1_000, 750);

        Assert.True(tracker.IsPending);
        Assert.Equal(1_750, tracker.DeadlineTick);
    }

    [Fact]
    public void TryExpire_ExpiresOnlyAfterDeadline()
    {
        var tracker = new HotkeyChordCleanupTracker();
        tracker.Arm(1_000, 750);

        Assert.False(tracker.TryExpire(1_750));
        Assert.True(tracker.IsPending);
        Assert.True(tracker.TryExpire(1_751));
        Assert.False(tracker.IsPending);
        Assert.Equal(0, tracker.DeadlineTick);
    }

    [Fact]
    public void SetPendingFalse_ClearsExistingDeadline()
    {
        var tracker = new HotkeyChordCleanupTracker();
        tracker.Arm(1_000, 750);

        tracker.SetPending(false, 2_000, 750);

        Assert.False(tracker.IsPending);
        Assert.Equal(0, tracker.DeadlineTick);
    }
}
