using ClipboardManager;

namespace ClipboardX.Tests.ExplorerQuickFind;

public sealed class ExplorerQuickFindForegroundPolicyTests
{
    [Fact]
    public void SequentialParentForeground_MatchesExactOwnProcessRoot()
    {
        var parent = new IntPtr(42);
        var foreground = Context(root: parent, isOwnProcess: true);

        Assert.True(
            ExplorerQuickFindForegroundPolicy.IsSequentialParentForeground(
                foreground,
                parent));
    }

    [Theory]
    [InlineData(false, 42, 42)]
    [InlineData(true, 41, 42)]
    [InlineData(true, 42, 0)]
    public void SequentialParentForeground_RejectsExternalMismatchedOrMissingParent(
        bool isOwnProcess,
        long foregroundRoot,
        long parentWindow)
    {
        Assert.False(
            ExplorerQuickFindForegroundPolicy.IsSequentialParentForeground(
                Context(new IntPtr(foregroundRoot), isOwnProcess),
                new IntPtr(parentWindow)));
    }

    private static ExplorerQuickFindForegroundContext Context(
        IntPtr root,
        bool isOwnProcess) =>
        new(
            ForegroundHwnd: root,
            ForegroundRoot: root,
            ExplorerFrame: IntPtr.Zero,
            IsDesktop: false,
            IsOwnProcess: isOwnProcess,
            AcceptsTyping: false);
}
