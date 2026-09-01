using ClipboardManager.Services;

namespace ClipboardX.Tests.Keyboard;

public sealed class SequentialPanelInputLeaseTests
{
    [Fact]
    public void NestedLeases_RestoreParentsInLastInFirstOutOrder()
    {
        var transitions = new List<string>();
        using var parentLease = SequentialPanelInputLease.Begin(
            active => transitions.Add($"root:{active}"));
        using (SequentialPanelInputLease.Begin(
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
        var transitions = new List<bool>();
        var lease = SequentialPanelInputLease.Begin(transitions.Add);

        lease.Dispose();
        lease.Dispose();

        Assert.Equal([true, false], transitions);
    }
}
