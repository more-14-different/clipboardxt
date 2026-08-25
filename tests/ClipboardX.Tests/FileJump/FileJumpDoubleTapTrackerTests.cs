using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class FileJumpDoubleTapTrackerTests
{
    [Fact]
    public void IsSecondTap_RequiresSameDialogWithinWindow()
    {
        var tracker = new FileJumpDoubleTapTracker();
        tracker.Arm((IntPtr)11, now: 1000);

        Assert.True(tracker.IsSecondTap((IntPtr)11, now: 2999, windowMilliseconds: 2000));
        Assert.False(tracker.IsSecondTap((IntPtr)12, now: 1500, windowMilliseconds: 2000));
        Assert.False(tracker.IsSecondTap((IntPtr)11, now: 3001, windowMilliseconds: 2000));
        Assert.False(tracker.IsSecondTap((IntPtr)11, now: 999, windowMilliseconds: 2000));
    }

    [Fact]
    public void CancelWindow_PreservesDialogFallbackButDisarmsSecondTap()
    {
        var tracker = new FileJumpDoubleTapTracker();
        tracker.Arm((IntPtr)11, now: 1000);

        tracker.CancelWindow();

        Assert.Equal((IntPtr)11, tracker.DialogHwnd);
        Assert.False(tracker.IsSecondTap((IntPtr)11, now: 1200, windowMilliseconds: 2000));
    }

    [Fact]
    public void Clear_RemovesDialogAndSecondTapWindow()
    {
        var tracker = new FileJumpDoubleTapTracker();
        tracker.Arm((IntPtr)11, now: 1000);

        tracker.Clear();

        Assert.Equal(IntPtr.Zero, tracker.DialogHwnd);
        Assert.False(tracker.IsSecondTap((IntPtr)11, now: 1200, windowMilliseconds: 2000));
    }
}
