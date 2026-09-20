using ClipboardManager;

namespace ClipboardX.Tests.ExplorerQuickFind;

public sealed class ExplorerQuickFindPanelKeyCommandResolverTests
{
    [Fact]
    public void Resolve_CtrlShiftCCopiesSelectedItemsInsteadOfSearchText()
    {
        var command = ExplorerQuickFindPanelKeyCommandResolver.Resolve(
            Win32.VK_C,
            ctrl: true,
            alt: false,
            win: false,
            shift: true);

        Assert.Equal(
            ExplorerQuickFindPanelKeyCommandResolver.CommandKind.CopySelectedItemsToClipboard,
            command);
    }

    [Theory]
    [InlineData(false, false, false, (int)ExplorerQuickFindPanelKeyCommandResolver.CommandKind.ToggleDetails)]
    [InlineData(true, false, false, (int)ExplorerQuickFindPanelKeyCommandResolver.CommandKind.None)]
    [InlineData(false, true, false, (int)ExplorerQuickFindPanelKeyCommandResolver.CommandKind.None)]
    [InlineData(false, false, true, (int)ExplorerQuickFindPanelKeyCommandResolver.CommandKind.None)]
    public void Resolve_F1OnlyTogglesDetailsWithoutModifiers(
        bool ctrl,
        bool alt,
        bool win,
        int expected)
    {
        var command = ExplorerQuickFindPanelKeyCommandResolver.Resolve(
            Win32.VK_F1,
            ctrl,
            alt,
            win);

        Assert.Equal((ExplorerQuickFindPanelKeyCommandResolver.CommandKind)expected, command);
    }

    [Fact]
    public void Resolve_F2EditsFileTagsWithoutModifiers()
    {
        var command = ExplorerQuickFindPanelKeyCommandResolver.Resolve(
            0x71,
            ctrl: false,
            alt: false,
            win: false);

        Assert.Equal(ExplorerQuickFindPanelKeyCommandResolver.CommandKind.EditFileTags, command);
    }
}
