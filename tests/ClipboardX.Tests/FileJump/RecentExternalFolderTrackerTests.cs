using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class RecentExternalFolderTrackerTests
{
    [Fact]
    public void TryRemember_NormalizesFolderAndExposesCurrentSnapshot()
    {
        var tracker = new RecentExternalFolderTracker();
        var root = new IntPtr(42);

        var changed = tracker.TryRemember(root, "  C:\\Work  ");

        Assert.True(changed);
        Assert.Equal(new RecentExternalFolderSnapshot(root, "C:\\Work"), tracker.Current);
    }

    [Fact]
    public void TryRemember_IgnoresSameRootAndCaseInsensitivePath()
    {
        var tracker = new RecentExternalFolderTracker();
        var root = new IntPtr(42);
        tracker.TryRemember(root, "C:\\Work");

        var changed = tracker.TryRemember(root, " c:\\work ");

        Assert.False(changed);
        Assert.Equal(new RecentExternalFolderSnapshot(root, "C:\\Work"), tracker.Current);
    }

    [Fact]
    public void TryRemember_UpdatesSnapshotWhenRootChanges()
    {
        var tracker = new RecentExternalFolderTracker();
        tracker.TryRemember(new IntPtr(42), "C:\\Work");

        var changed = tracker.TryRemember(new IntPtr(84), "c:\\work");

        Assert.True(changed);
        Assert.Equal(
            new RecentExternalFolderSnapshot(new IntPtr(84), "c:\\work"),
            tracker.Current);
    }

    [Theory]
    [InlineData(0, "C:\\Work")]
    [InlineData(42, "")]
    [InlineData(42, "   ")]
    public void TryRemember_IgnoresInvalidSnapshot(long rootValue, string folder)
    {
        var tracker = new RecentExternalFolderTracker();

        var changed = tracker.TryRemember(new IntPtr(rootValue), folder);

        Assert.False(changed);
        Assert.Null(tracker.Current);
    }
}
