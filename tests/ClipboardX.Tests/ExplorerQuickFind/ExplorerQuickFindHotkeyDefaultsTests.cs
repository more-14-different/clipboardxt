using ClipboardManager;

namespace ClipboardX.Tests.ExplorerQuickFind;

public sealed class ExplorerQuickFindHotkeyDefaultsTests
{
    [Fact]
    public void Defaults_UseCtrlAltF()
    {
        var settings = new AppSettings();

        Assert.Equal(
            Win32.MOD_CONTROL | Win32.MOD_ALT,
            settings.ExplorerQuickFindHotkeyModifiers);
        Assert.Equal((uint)0x46, settings.ExplorerQuickFindHotkeyKey);
        Assert.Equal("Ctrl+Alt+F", settings.ExplorerQuickFindHotkeyDisplayName);
    }
}
