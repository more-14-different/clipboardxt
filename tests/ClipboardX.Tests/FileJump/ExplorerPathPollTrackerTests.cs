using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class ExplorerPathPollTrackerTests
{
    [Fact]
    public void Start_OwnsTargetAndInitialPath()
    {
        var tracker = new ExplorerPathPollTracker();
        var target = new IntPtr(42);

        tracker.Start(target, "C:\\Initial");

        Assert.Equal(new ExplorerPathPollSnapshot(target, "C:\\Initial"), tracker.Current);
    }

    [Fact]
    public void TryObservePath_IgnoresCaseOnlyChange()
    {
        var tracker = new ExplorerPathPollTracker();
        var target = new IntPtr(42);
        tracker.Start(target, "C:\\Initial");

        var changed = tracker.TryObservePath("c:\\initial");

        Assert.False(changed);
        Assert.Equal(new ExplorerPathPollSnapshot(target, "C:\\Initial"), tracker.Current);
    }

    [Fact]
    public void TryObservePath_UpdatesCurrentSnapshotWhenPathChanges()
    {
        var tracker = new ExplorerPathPollTracker();
        var target = new IntPtr(42);
        tracker.Start(target, "C:\\Initial");

        var changed = tracker.TryObservePath("D:\\Next");

        Assert.True(changed);
        Assert.Equal(new ExplorerPathPollSnapshot(target, "D:\\Next"), tracker.Current);
    }

    [Fact]
    public void Stop_ClearsSnapshotAndRejectsFurtherObservations()
    {
        var tracker = new ExplorerPathPollTracker();
        tracker.Start(new IntPtr(42), "C:\\Initial");

        tracker.Stop();

        Assert.Null(tracker.Current);
        Assert.False(tracker.TryObservePath("D:\\Next"));
    }

    [Fact]
    public void Start_WithZeroTargetLeavesTrackerStopped()
    {
        var tracker = new ExplorerPathPollTracker();
        tracker.Start(new IntPtr(42), "C:\\Initial");

        tracker.Start(IntPtr.Zero, "D:\\Next");

        Assert.Null(tracker.Current);
    }
}
