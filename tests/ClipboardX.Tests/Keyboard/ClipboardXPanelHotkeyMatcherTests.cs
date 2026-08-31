using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class ClipboardXPanelHotkeyMatcherTests
{
    private readonly AppSettings _settings = new()
    {
        HotkeyModifiers = Win32.MOD_CONTROL | Win32.MOD_ALT,
        HotkeyKey = Win32.VK_V,
        FileJumpHotkeyModifiers = Win32.MOD_CONTROL,
        FileJumpHotkeyKey = Win32.VK_G,
        ExplorerQuickFindHotkeyModifiers = Win32.MOD_CONTROL | Win32.MOD_ALT,
        ExplorerQuickFindHotkeyKey = 0x4C,
        ExplorerCopyToHotkeyModifiers = Win32.MOD_CONTROL | Win32.MOD_ALT,
        ExplorerCopyToHotkeyKey = 0x44,
        ExplorerMoveToHotkeyModifiers = Win32.MOD_CONTROL | Win32.MOD_ALT,
        ExplorerMoveToHotkeyKey = 0x4D,
    };

    [Fact]
    public void Match_DistinguishesClipboardFromLowerPriorityPanels()
    {
        Assert.Equal(
            ClipboardXPanelHotkeyKind.Clipboard,
            ClipboardXPanelHotkeyMatcher.Match(_settings, Win32.VK_V, true, true, false, false));
        Assert.Equal(
            ClipboardXPanelHotkeyKind.FileJump,
            ClipboardXPanelHotkeyMatcher.Match(_settings, Win32.VK_G, true, false, false, false));
        Assert.Equal(
            ClipboardXPanelHotkeyKind.ExplorerQuickFind,
            ClipboardXPanelHotkeyMatcher.Match(_settings, 0x4C, true, true, false, false));
        Assert.Equal(
            ClipboardXPanelHotkeyKind.ExplorerMoveTo,
            ClipboardXPanelHotkeyMatcher.Match(_settings, 0x4D, true, true, false, false));
    }

    [Fact]
    public void Match_RequiresAnExactModifierSet()
    {
        Assert.Equal(
            ClipboardXPanelHotkeyKind.None,
            ClipboardXPanelHotkeyMatcher.Match(_settings, Win32.VK_G, true, true, false, false));
        Assert.Equal(
            ClipboardXPanelHotkeyKind.None,
            ClipboardXPanelHotkeyMatcher.Match(_settings, Win32.VK_V, true, false, false, false));
    }
}
