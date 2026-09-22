using ClipboardManager;
using System.Text.Json;

namespace ClipboardX.Tests;

public sealed class ExplorerTransferHotkeyDefaultsTests
{
    [Fact]
    public void NewSettings_UseAvailableCopyAndMoveDefaults()
    {
        var settings = new AppSettings();

        Assert.Equal(Win32.MOD_CONTROL | Win32.MOD_ALT, settings.ExplorerCopyToHotkeyModifiers);
        Assert.Equal((uint)0x44, settings.ExplorerCopyToHotkeyKey);
        Assert.Equal(Win32.MOD_CONTROL | Win32.MOD_ALT, settings.ExplorerMoveToHotkeyModifiers);
        Assert.Equal((uint)0x4D, settings.ExplorerMoveToHotkeyKey);
        Assert.Equal(Win32.MOD_CONTROL | Win32.MOD_SHIFT, settings.ExplorerQuickFavoriteHotkeyModifiers);
        Assert.Equal((uint)0x44, settings.ExplorerQuickFavoriteHotkeyKey);
        Assert.Equal(2, settings.ExplorerTransferHotkeyDefaultsVersion);
    }

    [Fact]
    public void Migration_ReplacesOnlyTheOriginalCopyMoveDefaultPair()
    {
        var settings = new AppSettings
        {
            ExplorerCopyToHotkeyModifiers = Win32.MOD_CONTROL | Win32.MOD_ALT,
            ExplorerCopyToHotkeyKey = 0x43,
            ExplorerMoveToHotkeyModifiers = Win32.MOD_CONTROL | Win32.MOD_ALT,
            ExplorerMoveToHotkeyKey = 0x4D,
        };
        using var document = JsonDocument.Parse("{}");

        AppSettings.MigrateExplorerTransferHotkeyDefaults(settings, document.RootElement);

        Assert.Equal((uint)0x44, settings.ExplorerCopyToHotkeyKey);
        Assert.Equal((uint)0x4D, settings.ExplorerMoveToHotkeyKey);
        Assert.Equal(2, settings.ExplorerTransferHotkeyDefaultsVersion);
    }

    [Fact]
    public void Migration_PreservesCustomizedOrVersionedBindings()
    {
        var customized = new AppSettings
        {
            ExplorerCopyToHotkeyKey = 0x45,
            ExplorerMoveToHotkeyKey = 0x58,
        };
        using var legacyDocument = JsonDocument.Parse("{}");
        AppSettings.MigrateExplorerTransferHotkeyDefaults(customized, legacyDocument.RootElement);
        Assert.Equal((uint)0x45, customized.ExplorerCopyToHotkeyKey);
        Assert.Equal((uint)0x58, customized.ExplorerMoveToHotkeyKey);

        var versioned = new AppSettings
        {
            ExplorerCopyToHotkeyKey = 0x43,
            ExplorerMoveToHotkeyKey = 0x4D,
        };
        using var currentDocument = JsonDocument.Parse("{\"ExplorerTransferHotkeyDefaultsVersion\":2}");
        AppSettings.MigrateExplorerTransferHotkeyDefaults(versioned, currentDocument.RootElement);
        Assert.Equal((uint)0x43, versioned.ExplorerCopyToHotkeyKey);
        Assert.Equal((uint)0x4D, versioned.ExplorerMoveToHotkeyKey);
    }
}
