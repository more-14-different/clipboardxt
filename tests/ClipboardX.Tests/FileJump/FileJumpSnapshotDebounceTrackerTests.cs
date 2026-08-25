using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class FileJumpSnapshotDebounceTrackerTests
{
    [Fact]
    public void TryAccept_SameDialogWithinWindow_IsRejected()
    {
        var tracker = new FileJumpSnapshotDebounceTracker();
        var dialog = new IntPtr(42);

        Assert.True(tracker.TryAccept(dialog, 1_000, 450));
        Assert.False(tracker.TryAccept(dialog, 1_449, 450));
    }

    [Fact]
    public void TryAccept_SameDialogAtWindowBoundary_IsAccepted()
    {
        var tracker = new FileJumpSnapshotDebounceTracker();
        var dialog = new IntPtr(42);

        Assert.True(tracker.TryAccept(dialog, 1_000, 450));
        Assert.True(tracker.TryAccept(dialog, 1_450, 450));
    }

    [Fact]
    public void TryAccept_DifferentDialogWithinWindow_IsAccepted()
    {
        var tracker = new FileJumpSnapshotDebounceTracker();

        Assert.True(tracker.TryAccept(new IntPtr(42), 1_000, 450));
        Assert.True(tracker.TryAccept(new IntPtr(84), 1_001, 450));
    }
}
