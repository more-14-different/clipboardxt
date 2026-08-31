using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class PendingPanelInputOwnerTests
{
    [Fact]
    public void CaptureThenComplete_ReplaysCharactersInOrder()
    {
        var owner = new PendingPanelInputOwner();
        var ticket = owner.BeginOrContinue(PendingPanelInputTarget.Clipboard, 100, 1000);

        Assert.True(owner.TryCapture('a', 110));
        Assert.True(owner.TryCapture('B', 120));
        Assert.False(owner.TryCapture(null, 130));

        var completion = owner.Complete(ticket);

        Assert.True(completion.Accepted);
        Assert.Equal("aB", completion.Text);
        Assert.False(owner.IsActive);
    }

    [Fact]
    public void UntranslatableKey_DoesNotBelongToPendingPanel()
    {
        var owner = new PendingPanelInputOwner();
        var ticket = owner.BeginOrContinue(PendingPanelInputTarget.Clipboard, 100, 1000);

        Assert.False(owner.TryCapture(null, 110));
        Assert.False(owner.TryCapture('\u001b', 120));
        Assert.True(owner.IsActive);
        Assert.Equal("", owner.Complete(ticket).Text);
    }

    [Fact]
    public void BeginSameTarget_ExtendsLeaseWithoutDiscardingCharacters()
    {
        var owner = new PendingPanelInputOwner();
        var first = owner.BeginOrContinue(PendingPanelInputTarget.FileJump, 100, 250);
        Assert.True(owner.TryCapture('x', 200));

        var continued = owner.BeginOrContinue(PendingPanelInputTarget.FileJump, 300, 1000);
        Assert.Equal(first, continued);
        Assert.True(owner.TryCapture('y', 900));

        Assert.Equal("xy", owner.Complete(continued).Text);
    }

    [Fact]
    public void BeginDifferentTarget_InvalidatesOldTicketAndBuffer()
    {
        var owner = new PendingPanelInputOwner();
        var clipboard = owner.BeginOrContinue(PendingPanelInputTarget.Clipboard, 100, 1000);
        Assert.True(owner.TryCapture('x', 110));

        var fileJump = owner.BeginOrContinue(PendingPanelInputTarget.FileJump, 120, 1000);

        Assert.False(owner.Complete(clipboard).Accepted);
        Assert.True(owner.TryCapture('y', 130));
        Assert.Equal("y", owner.Complete(fileJump).Text);
    }

    [Fact]
    public void ExpiredLease_StopsOwningInput()
    {
        var owner = new PendingPanelInputOwner();
        var ticket = owner.BeginOrContinue(PendingPanelInputTarget.Clipboard, 100, 250);

        Assert.False(owner.TryCapture('x', 350));
        Assert.False(owner.Complete(ticket).Accepted);
        Assert.False(owner.IsActive);
    }

    [Fact]
    public void TryExpire_ClearsOnlyAfterDeadline()
    {
        var owner = new PendingPanelInputOwner();
        owner.BeginOrContinue(PendingPanelInputTarget.FileJump, 100, 250);

        Assert.False(owner.TryExpire(349));
        Assert.True(owner.IsActive);
        Assert.True(owner.TryExpire(350));
        Assert.False(owner.IsActive);
    }

    [Fact]
    public void BufferLimit_StillOwnsAdditionalCharactersWithoutReplayingThem()
    {
        var owner = new PendingPanelInputOwner(maxBufferedCharacters: 2);
        var ticket = owner.BeginOrContinue(PendingPanelInputTarget.Clipboard, 100, 1000);

        Assert.True(owner.TryCapture('a', 110));
        Assert.True(owner.TryCapture('b', 120));
        Assert.True(owner.TryCapture('c', 130));

        Assert.Equal("ab", owner.Complete(ticket).Text);
    }
}
