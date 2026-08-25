using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class MenuAltGestureTrackerTests
{
    [Fact]
    public void CompleteOpenGesture_ReturnsTrueForAltOnly()
    {
        var tracker = new MenuAltGestureTracker();

        tracker.BeginOpenGesture();

        Assert.True(tracker.CompleteOpenGesture());
        Assert.False(tracker.IsAwaitingOpenRelease);
        Assert.True(tracker.IsSwallowedAltLatched);
    }

    [Fact]
    public void CompleteOpenGesture_ReturnsFalseAfterCombination()
    {
        var tracker = new MenuAltGestureTracker();
        tracker.BeginOpenGesture();

        tracker.MarkOpenGestureCombination();

        Assert.False(tracker.CompleteOpenGesture());
    }

    [Fact]
    public void CompleteCloseGesture_ReturnsTrueForAltOnly()
    {
        var tracker = new MenuAltGestureTracker();
        tracker.ArmCloseGesture();

        Assert.True(tracker.CompleteCloseGesture());
        Assert.False(tracker.IsCloseReleaseArmed);
    }

    [Fact]
    public void CompleteCloseGesture_ReturnsFalseAfterCombination()
    {
        var tracker = new MenuAltGestureTracker();
        tracker.ArmCloseGesture();

        tracker.MarkCloseGestureCombination();

        Assert.False(tracker.CompleteCloseGesture());
    }

    [Fact]
    public void Reset_ClearsAllGestureState()
    {
        var tracker = new MenuAltGestureTracker();
        tracker.BeginOpenGesture();
        tracker.ArmCloseGesture();

        tracker.Reset();

        Assert.False(tracker.IsAwaitingOpenRelease);
        Assert.False(tracker.IsCloseReleaseArmed);
        Assert.False(tracker.IsSwallowedAltLatched);
        Assert.False(tracker.CompleteOpenGesture());
        Assert.False(tracker.CompleteCloseGesture());
    }
}
