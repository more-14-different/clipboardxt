using ClipboardManager;

namespace ClipboardX.Tests.ExplorerQuickFind;

public sealed class ExplorerQuickFindLaunchPolicyTests
{
    [Fact]
    public void ResolveFolder_UsesSingleCtrlGSelection()
    {
        Assert.Equal(
            @"C:\selected",
            ExplorerQuickFindLaunchPolicy.ResolveFolder(true, @"C:\selected", @"C:\desktop"));
    }

    [Fact]
    public void ResolveFolder_BlocksCtrlGMultiSelection()
    {
        Assert.Null(ExplorerQuickFindLaunchPolicy.ResolveFolder(true, null, @"C:\desktop"));
    }

    [Fact]
    public void ResolveFolder_UsesDesktopWithoutCtrlG()
    {
        Assert.Equal(
            @"C:\desktop",
            ExplorerQuickFindLaunchPolicy.ResolveFolder(false, null, @"C:\desktop"));
    }
}
