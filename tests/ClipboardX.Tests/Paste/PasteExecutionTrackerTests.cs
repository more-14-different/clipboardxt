using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class PasteExecutionTrackerTests
{
    [Fact]
    public void EndPasteUnlessSequentialHold_KeepsPasteActiveDuringSequence()
    {
        var tracker = new PasteExecutionTracker();
        tracker.BeginSequentialHold();
        tracker.BeginPaste();

        tracker.EndPasteUnlessSequentialHold();

        Assert.True(tracker.IsPasteInProgress);
        Assert.True(tracker.IsSequentialHold);
    }

    [Fact]
    public void EndSequentialHoldAndPaste_ClearsBothStates()
    {
        var tracker = new PasteExecutionTracker();
        tracker.BeginSequentialHold();
        tracker.BeginPaste();

        tracker.EndSequentialHoldAndPaste();

        Assert.False(tracker.IsPasteInProgress);
        Assert.False(tracker.IsSequentialHold);
    }

    [Fact]
    public void CaptureAndRestore_PreserveNestedCallerState()
    {
        var tracker = new PasteExecutionTracker();
        tracker.BeginSequentialHold();
        var snapshot = tracker.Capture();
        tracker.BeginPaste();

        tracker.Restore(snapshot);

        Assert.False(tracker.IsPasteInProgress);
        Assert.True(tracker.IsSequentialHold);
    }

    [Fact]
    public void EndPasteUnlessSequentialHold_ClearsOrdinaryPaste()
    {
        var tracker = new PasteExecutionTracker();
        tracker.BeginPaste();

        tracker.EndPasteUnlessSequentialHold();

        Assert.False(tracker.IsPasteInProgress);
    }
}
