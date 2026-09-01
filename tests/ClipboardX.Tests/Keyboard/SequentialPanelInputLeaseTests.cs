using ClipboardManager.Services;
using ClipboardManager;

namespace ClipboardX.Tests.Keyboard;

public sealed class SequentialPanelInputLeaseTests
{
    [Fact]
    public void NestedLeases_RestoreParentsInLastInFirstOutOrder()
    {
        var stack = new SequentialPanelInputStack();
        var transitions = new List<string>();
        using var parentLease = stack.Begin(
            active => transitions.Add($"root:{active}"));
        using (stack.Begin(
                   active => transitions.Add($"child:{active}")))
        {
            Assert.Equal(["root:True", "child:True"], transitions);
        }

        Assert.Equal(["root:True", "child:True", "child:False"], transitions);
        parentLease.Dispose();

        Assert.Equal(
            ["root:True", "child:True", "child:False", "root:False"],
            transitions);
    }

    [Fact]
    public void Dispose_IsIdempotent()
    {
        var stack = new SequentialPanelInputStack();
        var transitions = new List<bool>();
        var lease = stack.Begin(transitions.Add);

        lease.Dispose();
        lease.Dispose();

        Assert.Equal([true, false], transitions);
    }

    [Fact]
    public void DisposingCoveredParent_DefersRestoreUntilChildrenPop()
    {
        var stack = new SequentialPanelInputStack();
        var transitions = new List<string>();
        var parent = stack.Begin(active => transitions.Add($"root:{active}"));
        var child = stack.Begin(active => transitions.Add($"child:{active}"));

        parent.Dispose();
        Assert.Equal(["root:True", "child:True"], transitions);

        child.Dispose();
        Assert.Equal(
            ["root:True", "child:True", "child:False", "root:False"],
            transitions);
    }

    [Fact]
    public void OwnsInput_RequiresTopLeaseAndCurrentParentContext()
    {
        var stack = new SequentialPanelInputStack();
        var parentContextCurrent = true;
        using var parent = stack.Begin(_ => { }, () => parentContextCurrent);

        Assert.True(parent.OwnsInput);
        using (var child = stack.Begin(_ => { }))
        {
            Assert.False(parent.OwnsInput);
            Assert.True(child.OwnsInput);
        }

        parentContextCurrent = false;
        Assert.False(parent.OwnsInput);
    }

    [Fact]
    public void NamedOwners_ExposeCoveredParentAndCurrentTopChild()
    {
        var stack = new SequentialPanelInputStack();

        Assert.False(stack.IsCovered(PanelInputOwner.FileJump));
        Assert.Equal(PanelInputOwner.None, stack.TopOwner);

        using (stack.Begin(
                   _ => { },
                   parentOwner: PanelInputOwner.FileJump,
                   childOwner: PanelInputOwner.ExplorerQuickFind))
        {
            Assert.True(stack.IsCovered(PanelInputOwner.FileJump));
            Assert.Equal(PanelInputOwner.ExplorerQuickFind, stack.TopOwner);
        }

        Assert.False(stack.IsCovered(PanelInputOwner.FileJump));
        Assert.Equal(PanelInputOwner.None, stack.TopOwner);
    }
}
