using ClipboardManager;

namespace ClipboardX.Tests.ExplorerQuickFind;

public sealed class ExplorerQuickFindForegroundPolicyTests
{
    [Theory]
    [InlineData(0, "", 0, 0, 0, 0, 0, false)]
    [InlineData(0, "", 9, 0, 0, 0, 0, false)]
    [InlineData(0, "", 0, 1, 1, 2, 3, false)]
    [InlineData(0, "", 0, -5, -5, -4, -4, false)]
    [InlineData(5, "Edit", 0, 0, 0, 0, 0, false)]
    [InlineData(5, "RichEditD2DPT", 0, 0, 0, 0, 0, false)]
    [InlineData(5, "DirectUIHWND", 0, 0, 0, 0, 0, true)]
    [InlineData(5, "SysListView32", 0, 0, 0, 0, 0, true)]
    [InlineData(5, "ComboBoxEx32", 0, 0, 0, 0, 0, false)]
    [InlineData(5, "DirectUIHWND", 9, 0, 0, 0, 0, false)]
    [InlineData(5, "DirectUIHWND", 0, 1, 1, 2, 3, false)]
    [InlineData(5, "SysListView32", 9, 0, 0, 0, 0, false)]
    [InlineData(5, "Microsoft.UI.Content.DesktopChildSiteBridge", 9, 0, 0, 0, 0, false)]
    [InlineData(5, "Microsoft.UI.Content.DesktopChildSiteBridge", 0, 0, 0, 0, 0, false)]
    [InlineData(5, "InputSiteWindowClass", 0, 0, 0, 0, 0, false)]
    [InlineData(5, "Windows.UI.Core.CoreWindow", 0, 0, 0, 0, 0, false)]
    [InlineData(5, "UnknownShellInputHost", 0, 0, 0, 0, 0, false)]
    [InlineData(5, "", 0, 0, 0, 0, 0, false)]
    [InlineData(5, "SysTreeView32", 0, 0, 0, 0, 0, true)]
    [InlineData(5, "SHELLDLL_DefView", 0, 0, 0, 0, 0, true)]
    public void FocusAcceptsTyping_RequiresShellBrowsingControlWithoutCaret(
        long focus, string className, long caret,
        int left, int top, int right, int bottom, bool expected)
    {
        Assert.Equal(expected, ExplorerQuickFindForegroundPolicy.FocusAcceptsTyping(
            new IntPtr(focus), className, new IntPtr(caret),
            left, top, right, bottom));
    }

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

    [Fact]
    public void ExplicitlyScopedSession_KeepsInputWhenHostIsNotExplorerTypingSurface()
    {
        var foreground = Context(
            root: new IntPtr(42),
            isOwnProcess: false,
            acceptsTyping: false);

        Assert.False(
            ExplorerQuickFindForegroundPolicy.ShouldReleaseActiveSessionForTypingContext(
                foreground,
                isExplicitlyScoped: true,
                sequentialInputOwnerConfirmed: false));
    }

    [Theory]
    [InlineData(false, false, false, true)]
    [InlineData(false, false, true, false)]
    [InlineData(false, true, false, false)]
    [InlineData(true, false, false, false)]
    public void ActiveSessionTypingContext_OnlyReleasesUnscopedExternalRejectedFocus(
        bool isExplicitlyScoped,
        bool sequentialInputOwnerConfirmed,
        bool acceptsTyping,
        bool expected)
    {
        var foreground = Context(
            root: new IntPtr(42),
            isOwnProcess: false,
            acceptsTyping: acceptsTyping);

        Assert.Equal(
            expected,
            ExplorerQuickFindForegroundPolicy.ShouldReleaseActiveSessionForTypingContext(
                foreground,
                isExplicitlyScoped,
                sequentialInputOwnerConfirmed));
    }

    [Theory]
    [InlineData(true, true, false, true)]
    [InlineData(true, false, true, true)]
    [InlineData(true, false, false, false)]
    [InlineData(false, true, true, false)]
    public void OwnProcessRouting_OnlyRoutesActiveScopedOrSequentialSessions(
        bool sessionActive,
        bool isExplicitlyScoped,
        bool isSequentialParentForeground,
        bool expected)
    {
        Assert.Equal(
            expected,
            ExplorerQuickFindForegroundPolicy.ShouldRouteOwnProcessSessionToActiveHandler(
                sessionActive,
                isExplicitlyScoped,
                isSequentialParentForeground));
    }

    private static ExplorerQuickFindForegroundContext Context(
        IntPtr root,
        bool isOwnProcess,
        bool acceptsTyping = false) =>
        new(
            ForegroundHwnd: root,
            ForegroundRoot: root,
            ExplorerFrame: IntPtr.Zero,
            IsDesktop: false,
            IsOwnProcess: isOwnProcess,
            AcceptsTyping: acceptsTyping);
}
