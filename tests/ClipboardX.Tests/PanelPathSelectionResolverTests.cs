using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class PanelPathSelectionResolverTests
{
    [Fact]
    public void Resolve_OrdersSelectedPathsByVisibleRowsAndRemovesDuplicates()
    {
        var visible = new[] { @"C:\one", @"C:\two", @"C:\THREE", @"C:\two" };
        var selected = new[] { @"c:\three", @"C:\two" };

        var result = PanelPathSelectionResolver.Resolve(visible, selected, @"C:\one");

        Assert.Equal(new[] { @"C:\two", @"C:\THREE" }, result);
    }

    [Fact]
    public void Resolve_FallsBackToCurrentPathWhenSelectedCollectionIsEmpty()
    {
        var result = PanelPathSelectionResolver.Resolve(
            new[] { @"C:\one", @"C:\two" },
            Array.Empty<string>(),
            @"C:\two");

        Assert.Equal(new[] { @"C:\two" }, result);
    }

    [Fact]
    public void Resolve_DoesNotSubmitStaleSelectionsOutsideVisibleRows()
    {
        var result = PanelPathSelectionResolver.Resolve(
            new[] { @"C:\visible" },
            new[] { @"C:\stale" },
            @"C:\visible");

        Assert.Equal(new[] { @"C:\visible" }, result);
    }
}
