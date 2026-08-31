using ClipboardManager;
using System.Text.Json;

namespace ClipboardX.Tests.ExplorerQuickFind;

public sealed class ExplorerQuickFindHotkeyDefaultsTests
{
    [Fact]
    public void Defaults_UseCtrlAltL()
    {
        var settings = new AppSettings();

        Assert.Equal(
            Win32.MOD_CONTROL | Win32.MOD_ALT,
            settings.ExplorerQuickFindHotkeyModifiers);
        Assert.Equal((uint)0x4C, settings.ExplorerQuickFindHotkeyKey);
        Assert.Equal("Ctrl+Alt+L", settings.ExplorerQuickFindHotkeyDisplayName);
        Assert.Equal(2, settings.ExplorerQuickFindHotkeyDefaultsVersion);
    }

    [Fact]
    public void Migration_ReplacesThePreviousCtrlAltFDefault()
    {
        var settings = new AppSettings
        {
            ExplorerQuickFindHotkeyModifiers = Win32.MOD_CONTROL | Win32.MOD_ALT,
            ExplorerQuickFindHotkeyKey = 0x46,
        };
        using var document = JsonDocument.Parse("{}");

        AppSettings.MigrateExplorerQuickFindHotkeyDefaults(settings, document.RootElement);

        Assert.Equal((uint)0x4C, settings.ExplorerQuickFindHotkeyKey);
        Assert.Equal(2, settings.ExplorerQuickFindHotkeyDefaultsVersion);
    }

    [Fact]
    public void Migration_PreservesCustomizedOrVersionedBindings()
    {
        var customized = new AppSettings { ExplorerQuickFindHotkeyKey = 0x50 };
        using var legacyDocument = JsonDocument.Parse("{}");
        AppSettings.MigrateExplorerQuickFindHotkeyDefaults(customized, legacyDocument.RootElement);
        Assert.Equal((uint)0x50, customized.ExplorerQuickFindHotkeyKey);

        var versioned = new AppSettings { ExplorerQuickFindHotkeyKey = 0x46 };
        using var currentDocument = JsonDocument.Parse(
            "{\"ExplorerQuickFindHotkeyDefaultsVersion\":2}");
        AppSettings.MigrateExplorerQuickFindHotkeyDefaults(versioned, currentDocument.RootElement);
        Assert.Equal((uint)0x46, versioned.ExplorerQuickFindHotkeyKey);
    }
}
