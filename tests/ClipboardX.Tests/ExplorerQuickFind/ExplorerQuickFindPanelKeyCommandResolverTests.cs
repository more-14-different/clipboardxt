using ClipboardManager;

namespace ClipboardX.Tests.ExplorerQuickFind;

public sealed class ExplorerQuickFindPanelKeyCommandResolverTests
{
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
}
