using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class ClipboardWriteEchoTrackerTests
{
    [Fact]
    public void BeginAndEndWrite_ExposeActiveState()
    {
        var tracker = new ClipboardWriteEchoTracker();

        tracker.BeginWrite();
        Assert.True(tracker.IsWriteActive);

        tracker.EndWrite();
        Assert.False(tracker.IsWriteActive);
    }

    [Fact]
    public void IsRecentEcho_RequiresSameNonzeroSequenceWithinInclusiveWindow()
    {
        var tracker = new ClipboardWriteEchoTracker();
        Assert.False(tracker.HasRecordedWrite);
        tracker.MarkWriteCompleted(clipboardSequence: 42, now: 1000);
        Assert.True(tracker.HasRecordedWrite);

        Assert.True(tracker.IsRecentEcho(42, now: 1500, echoWindowMilliseconds: 500, out var age));
        Assert.Equal(500, age);
        Assert.False(tracker.IsRecentEcho(43, now: 1200, echoWindowMilliseconds: 500, out _));
        Assert.False(tracker.IsRecentEcho(42, now: 1501, echoWindowMilliseconds: 500, out _));
        Assert.False(tracker.IsRecentEcho(42, now: 999, echoWindowMilliseconds: 500, out _));
    }

    [Fact]
    public void RestoreWriteState_RestoresNestedCallerState()
    {
        var tracker = new ClipboardWriteEchoTracker();
        tracker.BeginWrite();
        var previous = tracker.IsWriteActive;
        tracker.EndWrite();

        tracker.RestoreWriteState(previous);

        Assert.True(tracker.IsWriteActive);
    }
}
