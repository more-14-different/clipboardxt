using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class ExplorerPathPollSessionTests
{
    [Fact]
    public void TryBeginRead_AllowsOnlyOneLeaseUntilCompletion()
    {
        var session = new ExplorerPathPollSession();
        session.Start(new IntPtr(42));

        Assert.True(session.TryBeginRead(out var lease));
        Assert.False(session.TryBeginRead(out _));
        Assert.Equal(new IntPtr(42), lease.TargetHwnd);

        Assert.Equal(
            ExplorerPathObservationKind.Baseline,
            session.Complete(lease, @"C:\First").Kind);
        Assert.True(session.TryBeginRead(out _));
    }

    [Fact]
    public void Complete_FirstPathIsBaselineAndSecondDifferentPathIsChanged()
    {
        var session = new ExplorerPathPollSession();
        session.Start(new IntPtr(42));
        Assert.True(session.TryBeginRead(out var first));

        Assert.Equal(
            ExplorerPathObservationKind.Baseline,
            session.Complete(first, @"C:\First").Kind);

        Assert.True(session.TryBeginRead(out var second));
        var changed = session.Complete(second, @"D:\Second");

        Assert.Equal(ExplorerPathObservationKind.Changed, changed.Kind);
        Assert.Equal(@"D:\Second", changed.Path);
    }

    [Fact]
    public void Complete_UnavailableObservationReleasesLeaseAndRetainsLastPath()
    {
        var session = new ExplorerPathPollSession();
        session.Start(new IntPtr(42));
        Assert.True(session.TryBeginRead(out var first));
        session.Complete(first, @"C:\Known");
        Assert.True(session.TryBeginRead(out var unavailable));

        var result = session.Complete(unavailable, null);

        Assert.Equal(ExplorerPathObservationKind.Unavailable, result.Kind);
        Assert.Equal(@"C:\Known", session.CurrentPath);
        Assert.True(session.TryBeginRead(out _));
    }

    [Fact]
    public void Complete_CaseOnlyPathDifferenceIsUnchanged()
    {
        var session = new ExplorerPathPollSession();
        session.Start(new IntPtr(42));
        Assert.True(session.TryBeginRead(out var first));
        session.Complete(first, @"C:\Known");
        Assert.True(session.TryBeginRead(out var second));

        var result = session.Complete(second, @"c:\known");

        Assert.Equal(ExplorerPathObservationKind.Unchanged, result.Kind);
        Assert.Equal(@"C:\Known", session.CurrentPath);
    }

    [Fact]
    public void Stop_InvalidatesOutstandingLease()
    {
        var session = new ExplorerPathPollSession();
        session.Start(new IntPtr(42));
        Assert.True(session.TryBeginRead(out var lease));

        session.Stop();

        Assert.Equal(
            ExplorerPathObservationKind.Rejected,
            session.Complete(lease, @"C:\Late").Kind);
        Assert.False(session.TryBeginRead(out _));
        Assert.Equal(IntPtr.Zero, session.TargetHwnd);
    }

    [Fact]
    public void StartNewTarget_RejectsOldCompletionWithoutUnlockingNewRead()
    {
        var session = new ExplorerPathPollSession();
        session.Start(new IntPtr(42));
        Assert.True(session.TryBeginRead(out var oldLease));
        session.Start(new IntPtr(84));
        Assert.True(session.TryBeginRead(out var newLease));

        var oldResult = session.Complete(oldLease, @"C:\Old");

        Assert.Equal(ExplorerPathObservationKind.Rejected, oldResult.Kind);
        Assert.False(session.TryBeginRead(out _));
        Assert.Equal(
            ExplorerPathObservationKind.Baseline,
            session.Complete(newLease, @"D:\New").Kind);
    }

    [Fact]
    public void StartWithZeroTarget_LeavesSessionStopped()
    {
        var session = new ExplorerPathPollSession();
        session.Start(new IntPtr(42));

        session.Start(IntPtr.Zero);

        Assert.Equal(IntPtr.Zero, session.TargetHwnd);
        Assert.False(session.TryBeginRead(out _));
    }
}
