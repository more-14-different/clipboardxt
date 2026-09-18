using ClipboardManager;

namespace ClipboardX.Tests.ExplorerQuickFind;

public sealed class ExplorerQuickFindPasteStartupPolicyTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void DesktopUsesCtrlAltLExplicitPanel(bool isDesktop, bool expected)
    {
        Assert.Equal(
            expected,
            ExplorerQuickFindPasteStartupPolicy.ShouldOpenExplicitPanel(isDesktop));
    }

    [Theory]
    [InlineData(Win32.VK_V, true, false, false, false, 1)]
    [InlineData(Win32.VK_INSERT, false, false, true, false, 2)]
    [InlineData(Win32.VK_V, true, false, true, false, 0)]
    [InlineData(Win32.VK_V, false, false, false, false, 0)]
    [InlineData(Win32.VK_INSERT, false, true, true, false, 0)]
    public void MatchChord_OnlyClaimsStandardTextPasteGestures(
        uint key,
        bool control,
        bool alt,
        bool shift,
        bool windows,
        int expected)
    {
        Assert.Equal(
            (ExplorerQuickFindPasteChord)expected,
            ExplorerQuickFindPasteStartupPolicy.MatchChord(
                key,
                control,
                alt,
                shift,
                windows));
    }

    [Theory]
    [InlineData("DirectUIHWND", true)]
    [InlineData("SysListView32", true)]
    [InlineData("SHELLDLL_DefView", true)]
    [InlineData("SysTreeView32", false)]
    [InlineData("Edit", false)]
    [InlineData("InputSiteWindowClass", false)]
    [InlineData("Microsoft.UI.Content.DesktopChildSiteBridge", false)]
    public void FocusAcceptsPasteToSearch_OnlyClaimsFolderItemSurfaces(
        string className,
        bool expected)
    {
        Assert.Equal(
            expected,
            ExplorerQuickFindPasteStartupPolicy.FocusAcceptsPasteToSearch(
                new IntPtr(5),
                className,
                IntPtr.Zero,
                0,
                0,
                0,
                0));
    }

    [Fact]
    public void FocusAcceptsPasteToSearch_RejectsCaretEvenOnItemSurface()
    {
        Assert.False(
            ExplorerQuickFindPasteStartupPolicy.FocusAcceptsPasteToSearch(
                new IntPtr(5),
                "DirectUIHWND",
                new IntPtr(9),
                0,
                0,
                0,
                0));
    }

    [Fact]
    public void HtmlClipboardText_UsesFragmentAndDecodesMarkup()
    {
        var html = "Version:1.0<!--StartFragment--><p>A &amp; B<br>中文</p><!--EndFragment-->";

        Assert.Equal("A & B 中文 ", ClipboardSearchTextReader.HtmlToText(html));
    }
}
