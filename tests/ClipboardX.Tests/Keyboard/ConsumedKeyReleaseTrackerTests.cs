using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class ConsumedKeyReleaseTrackerTests
{
    [Fact]
    public void TryConsumeKeyUp_ConsumesOnlyMatchingOwnedKey()
    {
        var tracker = new ConsumedKeyReleaseTracker();
        tracker.NoteKeyDown(Win32.VK_UP);

        Assert.False(tracker.TryConsumeKeyUp(Win32.VK_DOWN));
        Assert.True(tracker.TryConsumeKeyUp(Win32.VK_UP));
        Assert.False(tracker.TryConsumeKeyUp(Win32.VK_UP));
    }

    [Fact]
    public void RepeatedKeyDowns_RequireOnlyOnePhysicalKeyUp()
    {
        var tracker = new ConsumedKeyReleaseTracker();
        tracker.NoteKeyDown(Win32.VK_DOWN);
        tracker.NoteKeyDown(Win32.VK_DOWN);

        Assert.True(tracker.TryConsumeKeyUp(Win32.VK_DOWN));
        Assert.False(tracker.TryConsumeKeyUp(Win32.VK_DOWN));
    }

    [Fact]
    public void ForwardedKeyDown_RequestsForwardingForMatchingKeyUp()
    {
        var tracker = new ConsumedKeyReleaseTracker();
        tracker.NoteKeyDown(Win32.VK_BACK, forwardKeyUpToNextHook: true);

        Assert.True(tracker.TryConsumeKeyUp(Win32.VK_BACK, out var forward));
        Assert.True(forward);
    }

    [Fact]
    public void RepeatedKeyDown_PreservesForwardingRequirement()
    {
        var tracker = new ConsumedKeyReleaseTracker();
        tracker.NoteKeyDown(Win32.VK_RETURN, forwardKeyUpToNextHook: true);
        tracker.NoteKeyDown(Win32.VK_RETURN);

        Assert.True(tracker.TryConsumeKeyUp(Win32.VK_RETURN, out var forward));
        Assert.True(forward);
    }

    [Fact]
    public void Clear_DropsAllPendingOwnership()
    {
        var tracker = new ConsumedKeyReleaseTracker();
        tracker.NoteKeyDown(Win32.VK_UP);
        tracker.NoteKeyDown(Win32.VK_DOWN);

        tracker.Clear();

        Assert.False(tracker.TryConsumeKeyUp(Win32.VK_UP));
        Assert.False(tracker.TryConsumeKeyUp(Win32.VK_DOWN));
    }
}
