using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class FileJumpAutoOpenRetryTrackerTests
{
    [Fact]
    public void TryGetNextDelay_StopsAfterTwoRetries()
    {
        var tracker = new FileJumpAutoOpenRetryTracker();

        Assert.True(tracker.TryGetNextDelay((IntPtr)11, out var firstDelay));
        Assert.True(tracker.TryGetNextDelay((IntPtr)11, out var secondDelay));
        Assert.False(tracker.TryGetNextDelay((IntPtr)11, out var exhaustedDelay));

        Assert.Equal(160, firstDelay);
        Assert.Equal(260, secondDelay);
        Assert.Equal(0, exhaustedDelay);
    }

    [Fact]
    public void NewDialogRoot_StartsIndependentRetrySequence()
    {
        var tracker = new FileJumpAutoOpenRetryTracker();
        tracker.TryGetNextDelay((IntPtr)11, out _);
        tracker.TryGetNextDelay((IntPtr)11, out _);

        Assert.True(tracker.TryGetNextDelay((IntPtr)12, out var delay));
        Assert.Equal(160, delay);
    }

    [Fact]
    public void Clear_RestartsCurrentRootSequence()
    {
        var tracker = new FileJumpAutoOpenRetryTracker();
        tracker.TryGetNextDelay((IntPtr)11, out _);

        tracker.Clear();

        Assert.True(tracker.TryGetNextDelay((IntPtr)11, out var delay));
        Assert.Equal(160, delay);
    }
}
