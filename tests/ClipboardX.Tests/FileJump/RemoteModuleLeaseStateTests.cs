using ClipboardManager;

namespace ClipboardX.Tests.FileJump;

public sealed class RemoteModuleLeaseStateTests
{
    [Fact]
    public void CompletedLease_WithReleaseExport_IsReleasable()
    {
        var state = new RemoteModuleLeaseState();

        state.Acquire((IntPtr)0x1000, (IntPtr)0x2000);

        Assert.True(state.ShouldRelease);
    }

    [Fact]
    public void IncompleteRemoteWork_SuppressesRelease()
    {
        var state = new RemoteModuleLeaseState();
        state.Acquire((IntPtr)0x1000, (IntPtr)0x2000);

        state.MarkRemoteWorkIncomplete();

        Assert.False(state.ShouldRelease);
        Assert.False(state.RemoteWorkCompleted);
    }

    [Fact]
    public void MissingReleaseExport_SuppressesRelease()
    {
        var state = new RemoteModuleLeaseState();

        state.Acquire((IntPtr)0x1000, IntPtr.Zero);

        Assert.False(state.ShouldRelease);
    }

    [Fact]
    public void ReleasedLease_ClearsOwnedAddresses()
    {
        var state = new RemoteModuleLeaseState();
        state.Acquire((IntPtr)0x1000, (IntPtr)0x2000);

        state.MarkReleased();

        Assert.Equal(IntPtr.Zero, state.Module);
        Assert.Equal(IntPtr.Zero, state.ReleaseFunction);
        Assert.False(state.ShouldRelease);
    }
}
