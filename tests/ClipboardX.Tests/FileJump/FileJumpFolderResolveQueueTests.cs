using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class FileJumpFolderResolveQueueTests
{
    [Fact]
    public void EnqueueDialog_GrantsOneWorkerStartAndKeepsLatestDialog()
    {
        var queue = new FileJumpFolderResolveQueue();

        Assert.True(queue.EnqueueDialog(new IntPtr(10)));
        Assert.False(queue.EnqueueDialog(new IntPtr(20)));

        Assert.True(queue.TryTake(out var request));
        Assert.Equal(new IntPtr(20), request.DialogPreviousHwnd);
        Assert.Equal(IntPtr.Zero, request.ExternalPreviousHwnd);
        Assert.Equal(IntPtr.Zero, request.ExternalCurrentHwnd);
    }

    [Fact]
    public void EnqueueExternal_CoalescesExternalWindowsWithoutDroppingDialogRequest()
    {
        var queue = new FileJumpFolderResolveQueue();
        queue.EnqueueDialog(new IntPtr(10));

        Assert.False(queue.EnqueueExternal(new IntPtr(30), new IntPtr(40)));
        Assert.False(queue.EnqueueExternal(new IntPtr(50), new IntPtr(60)));

        Assert.True(queue.TryTake(out var request));
        Assert.Equal(new IntPtr(10), request.DialogPreviousHwnd);
        Assert.Equal(new IntPtr(50), request.ExternalPreviousHwnd);
        Assert.Equal(new IntPtr(60), request.ExternalCurrentHwnd);
    }

    [Fact]
    public void TryTake_WhenQueueDrains_ReleasesWorkerStartForNextRequest()
    {
        var queue = new FileJumpFolderResolveQueue();
        Assert.True(queue.EnqueueDialog(new IntPtr(10)));
        Assert.True(queue.TryTake(out _));

        Assert.False(queue.TryTake(out _));

        Assert.True(queue.EnqueueExternal(new IntPtr(30), new IntPtr(40)));
    }

    [Fact]
    public void Stop_ClearsPendingWorkAndRejectsNewRequests()
    {
        var queue = new FileJumpFolderResolveQueue();
        Assert.True(queue.EnqueueDialog(new IntPtr(10)));

        queue.Stop();

        Assert.True(queue.IsStopping);
        Assert.False(queue.TryTake(out _));
        Assert.False(queue.EnqueueDialog(new IntPtr(20)));
        Assert.False(queue.EnqueueExternal(new IntPtr(30), new IntPtr(40)));
    }
}
