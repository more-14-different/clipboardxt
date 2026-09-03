using ClipboardManager;

namespace ClipboardX.Tests.ExplorerQuickFind;

public sealed class ExplorerQuickFindRenamePolicyTests
{
    [Theory]
    [InlineData(1000, 2499, 42, 42, true)]
    [InlineData(1000, 2500, 42, 42, false)]
    [InlineData(1000, 1200, 41, 42, false)]
    [InlineData(1000, 999, 42, 42, false)]
    public void ShouldSuppressStart_IsHostScopedAndExpiresAfter1500Ms(
        long f2Tick, long nowTick, long f2Host, long currentHost, bool expected)
    {
        Assert.Equal(
            expected,
            ExplorerQuickFindRenamePolicy.ShouldSuppressStart(
                new IntPtr(f2Host), f2Tick, new IntPtr(currentHost), nowTick));
    }
}
